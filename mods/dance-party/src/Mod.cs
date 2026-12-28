using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using KSA.Kfs;
using MeowSci.DancePartyLib;
using RenderCore.Input;
using StarMap.API;

namespace MeowSci.DanceParty;

[StarMapMod]
public sealed class Mod
{
    private static readonly Harmony Hooks = new("meow-sci.dance-party");
    internal static Wheel? Menu { get; private set; }
    internal static Dance? Active { get; private set; }
    private static bool _eatE, _eatEscape;
    public bool ImmediateUnload => false;

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            Hooks.Patch(AccessTools.Method(typeof(GameSettings), nameof(GameSettings.OnKeyAll)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(OnKey)));
            Hooks.Patch(AccessTools.Method(typeof(Program), nameof(Program.OnMouseButton)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(BeforeButton)));
            Hooks.Patch(AccessTools.Method(typeof(Program), "OnFrameViewports"),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Frame)));
            Hooks.Patch(AccessTools.Method(typeof(AnimatedRenderable), nameof(AnimatedRenderable.Draw)),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Draw)));
        }
        catch
        {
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
            if (Menu == null && Active == null) return;
            Stop();
        }
        else
        {
            const GlfwModifier mask = GlfwModifier.Shift | GlfwModifier.Control | GlfwModifier.Alt | GlfwModifier.Super;
            if ((keyEvent.Mods & mask) != GlfwModifier.Shift || !Program.DrawUI ||
                Program.MainViewport.Mode == CameraMode.Map || Controlled is not { } kitten ||
                (Menu == null && ImGui.GetIO().WantCaptureKeyboard)) return;
            Menu = Menu == null ? new Wheel(kitten) : null;
        }
        captured = __result = true;
    }

    private static bool BeforeButton(GlfwMouseButton button, GlfwButtonAction action) =>
        Menu == null || action != GlfwButtonAction.Press || button is not (GlfwMouseButton.Left or GlfwMouseButton.Right);

    private static bool Draw(AnimatedRenderable __instance) => !ReferenceEquals(__instance, Active?.HiddenPack);

    // Runs even with the HUD hidden. Check player input, never inertial velocity or SAS.
    private static void Frame()
    {
        if (Active == null && Menu == null) return;
        var kitten = Controlled;
        if (Active != null && !Active.CanContinue(kitten)) Stop();
        if (Menu != null && (Menu.Owner != kitten || !Program.DrawUI || Program.ConsoleWindow.IsOpen ||
            Program.MainViewport.Mode == CameraMode.Map || Program.IsModalOpen())) Menu = null;
    }

    internal static void Stop()
    {
        Menu = null;
        Active?.Dispose();
        Active = null;
    }

    internal static void Choose(int slot)
    {
        var menu = Menu;
        if (menu == null || menu.Owner != Controlled || menu.At(slot) is not { } routine) return;
        if (Dance.Moving(menu.Owner)) { menu.Message = "Stand still"; return; }
        try
        {
            var next = new Dance(menu.Owner, routine);
            Active?.Dispose();
            Menu = null;
            Active = next;
        }
        catch (Exception e)
        {
            Console.WriteLine($"dance-party: cannot play {routine.Name}: {e.Message}");
            menu.Message = "Invalid clip";
        }
    }

    [StarMapAfterGui]
    public void AfterGui(double dt)
    {
        if (Menu is not { } menu) return;
        var (center, scale, slot) = menu.UpdatePointer();
        if (scale <= 0) return;
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right)) Menu = null;
        else if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (slot < 0) Menu = null;
            else Choose(slot);
        }
        // Resolve the click before submitting the overlay for this frame.
        Menu?.Render(center, scale, slot);
    }

    [StarMapUnload]
    public void Unload()
    {
        Stop();
        Hooks.UnpatchAll(Hooks.Id);
        _eatEscape = _eatE = false;
    }
}
