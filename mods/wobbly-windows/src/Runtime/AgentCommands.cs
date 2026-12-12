using System.Text.Json.Nodes;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using KSA;
using RenderCore.Input;

namespace WobblyWindows.Runtime;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread at its
// simulation point (before the frame's ImGui.NewFrame), passing the call's parameters as JSON text and taking JSON
// text back. Without a harness they are never called. Scenarios: tests/game/scenarios/, docs/game-tests.md.

/// <summary>What a test run can ask Wobbly Windows: whether it is attached and patched, what it did last frame, and
/// each window's spring; and the settings a player changes in the menu and the settings window.</summary>
internal static class AgentCommands
{
    [AgentCommand(
        "wobble.state",
        Summary = "Whether the mod is attached to the main ImGui context, its Harmony patches (asked of Harmony now), fault, mode (waiting, ready, disabled, idle, wobbling, identity, fallback), settings, what the last frame did (active windows, substituted lists, output vertices, peak offset), counters since the last reset, Mods > Wobbly Windows (the Mods header, while Mods is open its Wobbly Windows entry, while that is open the item centres, in ui.pointer coordinates), settingsUi (while the console-style settings window is shown: frames drawn, open tab, matching preset, and the centres of the controls on the open tab: tab0..2, preset0..2, enabled, reset, identity, close) and the game's UI coverage mask.",
        Params = ["resetCounters:bool - after reading, zero the counters and every window's peak"])]
    internal static string State(string parameters)
    {
        WobbleRuntime? runtime = Mod.Runtime;
        var patches = new JsonObject();
        int installed = 0, total = 0;
        foreach (var (name, on) in Mod.PatchStatus()) { patches[name] = on; ++total; if (on) ++installed; }
        JsonObject state = runtime == null
            ? new JsonObject { ["loaded"] = false }
            : JsonNode.Parse(runtime.AgentState(parameters))!.AsObject();
        state["loaded"] = runtime != null;
        state["patches"] = patches;
        state["patchesInstalled"] = installed;
        state["patchesExpected"] = 4;
        state["allPatched"] = installed == 4 && total == 4;
        return state.ToJsonString();
    }

    [AgentCommand(
        "wobble.windows",
        Summary = "Every root window the mod saw last frame: id, name, eligible, blocked, excluded, dragging, active, offset (current largest displacement, px), peak, pos, size, and a title-bar grab point and the centre in ui.pointer coordinates.")]
    internal static string Windows() => Runtime().AgentWindows();

    [AgentCommand(
        "wobble.window",
        Summary = "One window, found by part of its ImGui name (KSA windows are named after their type, e.g. VehicleMissionPlannerWindow, KfsEditorWindow; this mod's is ##WobblyWindows.Settings, found by WobblyWindows.Settings): as in wobble.windows plus step1..step4, the points of a drag from the grab point by (dx, dy) in four steps for ui.pointer, and 'moved' since 'mark'. Can also move the window (applied next frame) or exclude it as the settings window's exclusion list does.",
        Params =
        [
            "name:string! - part of the window's ImGui name, case ignored",
            "dx:number - drag distance to the right for step1..step4 (default 160)",
            "dy:number - drag distance down (default 80)",
            "mark:bool - remember the window's position; later calls report 'moved' from it",
            "resetPeak:bool - clear the window's peak displacement first",
            "placeX:number - move the window's left edge here on the next frame (ui.pointer coordinates)",
            "placeY:number - with placeX: its top edge (default: where it is)",
            "exclude:bool - add the window to (true) or remove it from (false) the saved exclusions",
        ])]
    internal static string Window(string parameters) => Runtime().AgentWindow(parameters);

    [AgentCommand(
        "wobble.settings",
        Summary = "Changes settings as the menu and the settings window do (saved like them half a second later), then returns wobble.state. 'identityOutput' is the Diagnostics check box and, like it, is not saved.",
        Params =
        [
            "enabled:bool - the effect",
            "strength:number - 0 to 2",
            "frequency:number - responsiveness, 2 to 6 Hz",
            "damping:number - settling, 0.25 to 1",
            "identityOutput:bool - substitute identical copies of supported windows (Settings > Diagnostics)",
            "window:bool - show or hide the settings window",
            "tab:string - the settings window's open tab: wobble, windows or diagnostics",
            "reset:bool - Reset preferences first (also turns the identity check off)",
            "save:bool - write settings.json now",
        ])]
    internal static string Settings(string parameters) => Runtime().AgentSettings(parameters);

    [AgentCommand(
        "wobble.keyguard",
        Summary = "Sends a release of the unbound key F25 to GameSettings.OnKeyAll, the first step of the game's key dispatch and the method this mod patches, and reports whether it was consumed and why: the text-input guard consumes keys while an ImGui text field other than the console is being typed in.")]
    internal static string KeyGuard()
    {
        WobbleRuntime runtime = Runtime();
        bool wantTextInput = ImGui.GetIO().WantTextInput;
        bool consoleOpen = Program.ConsoleWindow?.IsOpen ?? false;
        bool expected = Mod.ShouldConsumeKeys(runtime);
        long before = runtime.GuardConsumed, calls = runtime.GuardCalls;
        bool consumed = GameSettings.OnKeyAll(new GlfwKeyEvent(Program.GetWindow(), GlfwKeyAction.Release, GlfwKey.F25, default));
        return new JsonObject
        {
            ["wantTextInput"] = wantTextInput,
            ["consoleOpen"] = consoleOpen,
            ["guardExpected"] = expected,
            ["guardRan"] = runtime.GuardCalls > calls,
            ["guardConsumed"] = runtime.GuardConsumed > before,
            ["consumed"] = consumed,
        }.ToJsonString();
    }

    private static WobbleRuntime Runtime() => Mod.Runtime ?? throw new InvalidOperationException(
        "wobbly-windows is not running: its initialization failed or it has been unloaded. The game log has the reason ([wobbly-windows] Initialization failed:).");
}
