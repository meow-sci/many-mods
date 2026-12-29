using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using KSA.Kfs;
using MeowSci.DancePartyLib;
using MeowSci.ModData;
using RenderCore.Input;
using RenderCore.Systems;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.DanceParty;

[StarMapMod]
public sealed class Mod(IModMenuService mods)
{
    private static readonly Harmony Hooks = new("meow-sci.dance-party");
    internal static Wheel? Menu { get; private set; }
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
            if (Menu == null && Active == null && Party.Track == null) return;
            Menu = null;
            if (Controlled is { } owner) EndDance(owner);
            Party.StopAudio();
        }
        else
        {
            const GlfwModifier mask = GlfwModifier.Shift | GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super;
            if ((keyEvent.Mods & mask) != GlfwModifier.Shift ||
                Program.MainViewport.Mode == CameraMode.Map || Controlled is not { } kitten ||
                (Menu == null && ImGui.GetIO().WantCaptureKeyboard)) return;
            if (Settings.Browsing) return;
            Settings.Close();
            Menu = Menu == null ? new Wheel(kitten, Party) : null;
        }
        captured = __result = true;
    }

    private static bool BeforeButton(GlfwMouseButton button, GlfwButtonAction action) =>
        Menu == null || action != GlfwButtonAction.Press || button is not (GlfwMouseButton.Left or GlfwMouseButton.Right);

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
        if (Menu != null && (Menu.Owner != kitten || Program.ConsoleWindow.IsOpen ||
            Program.MainViewport.Mode == CameraMode.Map || Program.IsModalOpen())) Menu = null;

        // F2 skips StarMapAfterGui, but ImGui already has an active frame here.
        if (!Program.DrawUI) DrawOverlay();
    }

    internal static void ToggleSettings()
    {
        Menu = null;
        if (Settings.Visible) Settings.Close();
        else Settings.Open();
    }

    private static void Shutdown()
    {
        Menu = null;
        foreach (var dance in Dances.Values) dance.Dispose();
        Dances.Clear();
        Packs.Clear();
        GolfBalls.Forget();
        Party?.StopAllAudio();
        Party?.Flush();
    }

    private static void EndDance(KittenEva owner, bool keepPackDown = false)
    {
        if (!Dances.Remove(owner, out var dance)) return;
        if (owner.IsDisposed) Packs.Remove(owner);
        else if (!keepPackDown && Packs.TryGetValue(owner, out var pack)) pack.Return();
        dance.Dispose();
        Party.EndDance(owner);
    }

    internal static void Choose(int slot)
    {
        var menu = Menu;
        if (menu == null || menu.Owner != Controlled) return;
        if (slot == Wheel.Hub)
        {
            if (!menu.Back()) ToggleSettings();
            return;
        }
        if (menu.At(slot) is not { } button) return;
        menu.Message = null;
        try
        {
            switch (button.Kind)
            {
                case ActionKind.Folder:
                    menu.Enter(button);
                    return;
                case ActionKind.Audio:
                    Party.Play(button.File, button.Audio, menu.Owner);
                    Menu = null;
                    return;
                case ActionKind.Dance:
                    break;
                default:
                    Settings.Edit(menu.Folders, slot);
                    Menu = null;
                    return;
            }
            if (Dance.Moving(menu.Owner)) { menu.Message = "Stand still"; return; }
            var routine = Routine.BuiltIns.First(r => r.Name == button.Dance);
            var next = new Dance(menu.Owner, routine, button.Loop);
            EndDance(menu.Owner, keepPackDown: next.Pack != null);
            if (next.Pack != null)
            {
                if (Packs.TryGetValue(menu.Owner, out var pack) && pack.Mesh == next.Pack) pack.Drop();
                else Packs[menu.Owner] = next.StartPack();
            }
            Dances.Add(menu.Owner, next);
            Menu = null;
            if (button.WithAudio)
            {
                // The dance still runs if its optional soundtrack has been moved or removed.
                try { Party.Play(button.File, button.Audio, menu.Owner, paired: true); }
                catch (Exception e)
                {
                    Party.Error = e.Message;
                    Console.WriteLine($"dance-party: {e.Message}");
                }
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"dance-party: {e.Message}");
            menu.Message = button.Kind == ActionKind.Audio ? "Check file" : "Invalid clip";
        }
    }

    [StarMapAfterGui]
    public void AfterGui(double dt) => DrawOverlay();

    private static void DrawOverlay()
    {
        Settings.Render();
        if (Menu is not { } menu) return;
        var (center, scale, slot) = menu.UpdatePointer();
        if (scale <= 0) return;
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            if (!menu.Back()) Menu = null;
        }
        else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (slot == -1) Menu = null;
            else Choose(slot);
        }
        // Resolve the click before submitting the overlay for this frame.
        Menu?.Render(center, scale, slot);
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
