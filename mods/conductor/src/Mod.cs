using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using KSA.Kfs;
using MeowSci.ConductorLib;
using RenderCore.Input;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.Conductor;

[StarMapMod]
public sealed class Mod(IModMenuService menu)
{
    private static readonly Harmony Hooks = new("meow-sci.conductor");
    private static bool _capturedWheel, _capturedEscape;
    private IDisposable? _entry;
    internal static Wheel? Ring;
    internal static EngineHud? Hud;
    internal static LightHud? Lamps;
    internal static bool Ready;
    public bool ImmediateUnload => false;

    internal static Vehicle? Craft => !Program.EditorFlag &&
        Program.ControlledVehicle is { IsDisposed: false } v && v is not KittenEva ? v : null;

    private static bool CanDraw => Program.DrawUI && Program.MainViewport.Mode != CameraMode.Map &&
        !Program.ConsoleWindow.IsOpen && !Program.IsModalOpen();

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            // Like the rover HUD, hook the game's draw site directly. StarMapAfterGui dispatches
            // through reflection and creates argument arrays before even an idle callback can return.
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), "OnDrawUiViewports"),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Draw)));
            // KSA skips OnDrawUiViewports while hidden. Release the wheel's mouse capture
            // on the visibility change itself, without polling on hidden frames.
            Hooks.Patch(AccessTools.PropertySetter(typeof(Program), nameof(Program.DrawUI)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(VisibilityChanged)));
            Hooks.Patch(AccessTools.Method(typeof(FlightComputer), "CommandEngineThrottles"),
                postfix: new HarmonyMethod(typeof(EngineControls), nameof(EngineControls.ApplyLimits)));
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(PartTree), nameof(PartTree.Dispose)),
                prefix: new HarmonyMethod(typeof(EngineControls), nameof(EngineControls.ForgetTree)));
            Hooks.Patch(AccessTools.Method(typeof(GameSettings), nameof(GameSettings.OnKeyAll)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Key)));
            Hooks.Patch(AccessTools.Method(typeof(Program), nameof(Program.OnMouseButton)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Button)));
            _entry = menu.AddModMenuItem("Conductor", ToggleWheel);
            Ready = true;
        }
        catch
        {
            Unload();
            throw;
        }
    }

    private static void VisibilityChanged()
    {
        if (!Program.DrawUI) Ring = null;
    }

    internal static void ToggleWheel()
    {
        Ring = Ring == null && CanDraw && Craft is { } v ? new Wheel(v) : null;
    }

    internal static void Engines()
    {
        Ring = null;
        if (CanDraw && Craft != null) Hud ??= new EngineHud();
    }

    internal static void Lights()
    {
        Ring = null;
        if (CanDraw && Craft != null) Lamps ??= new LightHud();
    }

    private static bool Button(GlfwMouseButton button, GlfwButtonAction action) =>
        Ring == null || action != GlfwButtonAction.Press || button is not (GlfwMouseButton.Left or GlfwMouseButton.Right);

    private static void Key(GlfwKeyEvent keyEvent, ref bool __result)
    {
        if (keyEvent.Key is not (GlfwKey.T or GlfwKey.Escape)) return;
        bool cancel = keyEvent.Key == GlfwKey.Escape;
        ref bool captured = ref (cancel ? ref _capturedEscape : ref _capturedWheel);
        if (keyEvent.Action != GlfwKeyAction.Press)
        {
            if (captured) __result = true;
            if (keyEvent.Action == GlfwKeyAction.Release) captured = false;
            return;
        }
        captured = false;
        const GlfwModifier mask = GlfwModifier.Shift | GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super;
        if (!cancel && (keyEvent.Mods & mask) != GlfwModifier.Shift) return;
        if (__result || !CanDraw || Craft == null || KfsTextBoxWidget.IsTyping || ImGui.GetIO().WantTextInput) return;
        if (cancel)
        {
            if (Ring == null) return;
            Ring = null;
        }
        else
        {
            if (Ring == null && ImGui.GetIO().WantCaptureKeyboard) return;
            ToggleWheel();
        }
        captured = __result = true;
    }

    private static void Draw()
    {
        if (!DrawProbe.Sampling)
        {
            if (Hud != null || Lamps != null || Ring != null) DrawOpen();
            return;
        }
        using var sample = new DrawProbe.Sample();
        if (Hud != null || Lamps != null || Ring != null) DrawOpen();
    }

    private static void DrawOpen()
    {
        var v = Craft;
        if (v == null || !CanDraw)
        {
            Ring = null;
            if (v == null) { Hud = null; Lamps = null; }
            return;
        }
        if (Ring != null && Ring.Owner != v) Ring = null;
        if (Hud != null && !Hud.Draw(v, Ring == null)) Hud = null;
        if (Lamps != null && !Lamps.Draw(v, Ring == null)) Lamps = null;
        Ring?.Draw();
    }

    [StarMapUnload]
    public void Unload()
    {
        _entry?.Dispose();
        Hooks.UnpatchAll(Hooks.Id);
        Ready = _capturedWheel = _capturedEscape = false;
        Ring = null;
        Hud = null;
        Lamps = null;
        EngineControls.Clear();
    }
}
