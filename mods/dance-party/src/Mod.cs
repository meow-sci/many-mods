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
    internal static Dance? Active { get; private set; }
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
            Hooks.Patch(AccessTools.Method(typeof(Program), "OnFrameViewports"),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Frame)));
            Hooks.Patch(AccessTools.Method(typeof(Program), nameof(Program.UpdateRenderingResources)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(PrepareProp)));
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

    private static KittenEva? Controlled => !Program.EditorFlag &&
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
            Stop();
        }
        else
        {
            const GlfwModifier mask = GlfwModifier.Shift | GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super;
            if ((keyEvent.Mods & mask) != GlfwModifier.Shift || !Program.DrawUI ||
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

    private static void PrepareProp() => Active?.PrepareProp();

    private static bool Draw(AnimatedRenderable __instance, ViewHandle view)
    {
        if (Active is not { } dance) return true;
        if (__instance == dance.HiddenPack) return false;
        dance.DrawProp(__instance, view);
        return true;
    }

    // Runs even with the HUD hidden. Check player input, never inertial velocity or SAS.
    private static void Frame()
    {
        var kitten = Controlled;
        if (Active != null && !Active.CanContinue(kitten))
        {
            Active.Dispose();
            Active = null;
            Party.EndDance();
        }
        Party.Update(kitten);
        if (Menu != null && (Menu.Owner != kitten || !Program.DrawUI || Program.ConsoleWindow.IsOpen ||
            Program.MainViewport.Mode == CameraMode.Map || Program.IsModalOpen())) Menu = null;
    }

    internal static void ToggleSettings()
    {
        Menu = null;
        if (Settings.Visible) Settings.Close();
        else Settings.Open();
    }

    private static void Shutdown()
    {
        Stop();
        Party?.Flush();
    }

    internal static void Stop()
    {
        Menu = null;
        Active?.Dispose();
        Active = null;
        Party?.StopAudio();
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
            Active?.Dispose();
            Menu = null;
            Active = next;
            Party.EndDance();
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
    public void AfterGui(double dt)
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
