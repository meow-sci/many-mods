using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using KSA.Kfs;
using MeowSci.DancePartyLib;
using MeowSci.ModData;
using MeowSci.RadialMenu;
using RenderCore.Input;
using RenderCore.Systems;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.DanceParty;

[StarMapMod]
public sealed class Mod(IModMenuService mods)
{
    private static readonly Harmony Hooks = new("meow-sci.dance-party");
    internal static Wheel? OpenWheel { get; private set; }
    private static readonly Dictionary<KittenEva, Dance> Dances = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<KittenEva, PackMotion> Packs = new(ReferenceEqualityComparer.Instance);
    internal static string PackStage => Controlled is { } owner && Packs.TryGetValue(owner, out var pack)
        ? pack.Stage : "Attached";
    internal static int DanceCount => Dances.Count;
    internal static Dance? Active => Controlled is { } owner ? Dances.GetValueOrDefault(owner) : null;
    internal static Party Party { get; private set; } = null!;
    internal static SettingsWindow Settings { get; private set; } = null!;
    private IDisposable? _entry;
    private static bool _eatE, _eatEscape;
    public bool ImmediateUnload => false;

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            Party = new Party(ModDataDirectory.Open(KSA.Constants.DocumentsFolderPath, "dance-party"));
            Settings = new SettingsWindow(Party);
            _entry = mods.AddModMenuItem("Dance Party", ToggleSettings);
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Shutdown)));
            Hooks.Patch(AccessTools.Method(typeof(GameSettings), nameof(GameSettings.OnKeyAll)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(OnKey)));
            Hooks.Patch(AccessTools.Method(typeof(Program), nameof(Program.OnMouseButton)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(BeforeButton)));
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(PhysicsBubble), "KittenWantsWake"),
                postfix: new HarmonyMethod(typeof(Moonwalk), nameof(Moonwalk.Wake)));
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(PhysicsBubble), "AdvanceKittenLocomotion"),
                postfix: new HarmonyMethod(typeof(Moonwalk), nameof(Moonwalk.Glide)));
            Hooks.Patch(AccessTools.Method(typeof(Universe), nameof(Universe.ApplyClothSolvers)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(ReleaseShots)));
            Hooks.Patch(AccessTools.Method(typeof(Program), "OnFrameViewports"),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Frame)));
            Hooks.Patch(AccessTools.Method(typeof(Program), nameof(Program.UpdateRenderingResources)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(AdvanceDances)));
            Hooks.Patch(AccessTools.Method(typeof(AnimatedRenderable), nameof(AnimatedRenderable.Draw)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Draw)));
        }
        catch
        {
            _entry?.Dispose();
            Hooks.UnpatchAll(Hooks.Id);
            throw;
        }
    }

    internal static KittenEva? Controlled => !Program.EditorFlag &&
        Program.ControlledVehicle is KittenEva { IsDisposed: false } kitten ? kitten : null;

    // KSA routes Cancel on release. Consume both edges only when we owned the press.
    private static void OnKey(GlfwKeyEvent keyEvent, ref bool __result)
    {
        if (keyEvent.Key is not (GlfwKey.E or GlfwKey.Escape)) return;
        bool escape = keyEvent.Key == GlfwKey.Escape;
        ref bool captured = ref (escape ? ref _eatEscape : ref _eatE);
        if (keyEvent.Action != GlfwKeyAction.Press)
        {
            if (captured) __result = true;
            if (keyEvent.Action == GlfwKeyAction.Release) captured = false;
            return;
        }
        captured = false;
        if (__result || Program.ConsoleWindow.IsOpen || KfsTextBoxWidget.IsTyping || ImGui.GetIO().WantTextInput ||
            Program.IsModalOpen()) return;
        if (escape)
        {
            if (OpenWheel == null && Active == null && Party.Track == null) return;
            OpenWheel = null;
            if (Controlled is { } owner) EndDance(owner);
            Party.StopAudio();
        }
        else
        {
            const GlfwModifier mask = GlfwModifier.Shift | GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super;
            if ((keyEvent.Mods & mask) != GlfwModifier.Shift ||
                Program.MainViewport.Mode == CameraMode.Map || Controlled is not { } kitten ||
                (OpenWheel == null && ImGui.GetIO().WantCaptureKeyboard)) return;
            if (Settings.Browsing) return;
            Settings.Close();
            OpenWheel = OpenWheel == null ? new Wheel(kitten, Party) : null;
        }
        captured = __result = true;
    }

    private static bool BeforeButton(GlfwMouseButton button, GlfwButtonAction action) =>
        OpenWheel == null || action != GlfwButtonAction.Press || button is not (GlfwMouseButton.Left or GlfwMouseButton.Right);

    // Program.PrepareFrame has applied the vehicle and cloth jobs. Vehicle
    // enumeration and the next physics dispatch have not started yet.
    private static void ReleaseShots()
    {
        GolfBalls.Collect();
        foreach (var dance in Dances.Values)
        {
            try { dance.ReleaseBall(); }
            catch (Exception e) { Console.WriteLine($"dance-party: shot failed: {e}"); }
        }
    }

    private static void AdvanceDances()
    {
        if (Dances.Count == 0 && Packs.Count == 0) return;
        var delta = (float)(Program.GetPlayerDeltaTime() * Universe.GetSimulationSpeed() * Universe.GetAchivedSpeedFraction());
        foreach (var dance in Dances.Values) dance.Advance(delta);
        foreach (var (owner, pack) in Packs)
            if (owner.IsDisposed || !pack.Advance(delta)) Packs.Remove(owner);
    }

    private static void Draw(AnimatedRenderable __instance, ViewHandle view)
    {
        foreach (var pack in Packs.Values)
            if (__instance == pack.Mesh) pack.Draw();
        foreach (var dance in Dances.Values) dance.DrawProp(__instance, view);
    }

    // Runs even with the HUD hidden. Check player input, never inertial velocity or SAS.
    private static void Frame()
    {
        var kitten = Controlled;
        foreach (var (owner, dance) in Dances)
            if (!dance.CanContinue()) EndDance(owner);
        Party.Update();
        if (OpenWheel != null && (OpenWheel.Owner != kitten || Program.ConsoleWindow.IsOpen ||
            Program.MainViewport.Mode == CameraMode.Map || Program.IsModalOpen())) OpenWheel = null;

        // F2 skips StarMapAfterGui, but ImGui already has an active frame here.
        if (!Program.DrawUI) DrawOverlay();
    }

    internal static void ToggleSettings()
    {
        OpenWheel = null;
        if (Settings.Visible) Settings.Close();
        else Settings.Open();
    }

    private static void Shutdown()
    {
        OpenWheel = null;
        foreach (var dance in Dances.Values) dance.Dispose();
        Moonwalk.Clear();
        Dances.Clear();
        Packs.Clear();
        GolfBalls.Forget();
        Party?.StopAllAudio();
        Party?.Flush();
    }

    private static void EndDance(KittenEva owner, bool keepPackDown = false)
    {
        if (!Dances.Remove(owner, out var dance)) return;
        if (dance.Name == Routine.Moonwalk) Moonwalk.Stop(owner);
        if (owner.IsDisposed) Packs.Remove(owner);
        else if (!keepPackDown && Packs.TryGetValue(owner, out var pack)) pack.Return();
        dance.Dispose();
        Party.EndDance(owner);
    }

    internal static void Choose(int slot)
    {
        if (OpenWheel is { } wheel && wheel.Owner == Controlled)
            HandleMenuResult(wheel.Menu.Select(slot, Activate));
    }

    private static void HandleMenuResult(RadialResult result)
    {
        if (result == RadialResult.RootHub) ToggleSettings();
        else if (result == RadialResult.Close) OpenWheel = null;
    }

    private static RadialResult Activate(int slot, Assignment button)
    {
        if (OpenWheel is not { } wheel || wheel.Owner != Controlled) return RadialResult.Close;
        var menu = wheel.Menu;
        try
        {
            if (button.Kind == ActionKind.Audio)
            {
                Party.Play(button.File, button.Audio, wheel.Owner);
                return RadialResult.Close;
            }
            if (button.Kind == ActionKind.Empty)
            {
                Settings.Edit(menu.Path, slot);
                return RadialResult.Close;
            }
            if (Dance.Moving(wheel.Owner)) { menu.Message = "Stand still"; return RadialResult.KeepOpen; }
            var routine = Routine.BuiltIns.First(r => r.Name == button.Dance);
            var next = new Dance(wheel.Owner, routine, button.Loop, button.PlayCount);
            EndDance(wheel.Owner, keepPackDown: next.Pack != null);
            if (next.Pack != null)
            {
                if (Packs.TryGetValue(wheel.Owner, out var pack) && pack.Mesh == next.Pack) pack.Drop();
                else Packs[wheel.Owner] = next.StartPack();
            }
            Dances.Add(wheel.Owner, next);
            if (next.Name == Routine.Moonwalk) Moonwalk.Start(wheel.Owner, next.Duration);
            if (button.WithAudio)
            {
                // The dance still runs if its optional soundtrack has been moved or removed.
                try { Party.Play(button.File, button.Audio, wheel.Owner, paired: true); }
                catch (Exception e)
                {
                    Party.Error = e.Message;
                    Console.WriteLine($"dance-party: {e.Message}");
                }
            }
            return RadialResult.Close;
        }
        catch (Exception e)
        {
            Console.WriteLine($"dance-party: {e.Message}");
            menu.Message = button.Kind == ActionKind.Audio ? "Check file" : "Invalid clip";
            return RadialResult.KeepOpen;
        }
    }

    [StarMapAfterGui]
    public void AfterGui(double dt) => DrawOverlay();

    private static void DrawOverlay()
    {
        Settings.Render();
        if (OpenWheel is { } wheel) HandleMenuResult(wheel.Menu.Draw(wheel.Describe, Activate));
    }

    [StarMapUnload]
    public void Unload()
    {
        _entry?.Dispose();
        Shutdown();
        Hooks.UnpatchAll(Hooks.Id);
        _eatEscape = _eatE = false;
    }
}
