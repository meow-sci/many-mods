namespace Blasto.Harness;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.
// Each command calls the method the window's own control uses (src/Mod.Agent.cs, src/Mod.Ui.cs).

/// <summary>What a test run can ask and tell Blasto (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    [AgentCommand("blasto.state",
        Summary = "Blasto's state: whether it initialized, its message, the settings, the saved-site store and up to 32 marks (body, radius, exposure, strength, CCF centre, distance to the controlled vehicle), the terrain renderer (status, pipelines, builds, failures, render calls, swapped renders, private binds, swaps that missed the bind, the main view and every view that drew, with its viewport type, reflection-probe view counts), the exhaust simulation (counters, last surface result, test placement, dust emitters), the save status, game switches Blasto depends on (reflection probes, tessellation, particles, wireframe) and the window controls' points.")]
    internal static string State() => Mod.AgentState();

    [AgentCommand("blasto.settings",
        Summary = "Applies the settings given, as the window's controls do (invalid values are refused and the old settings kept), and returns blasto.state. Settings are stored with KSA saves, like the window's.",
        Params =
        [
            "reset:bool - first restore the tuning defaults, keeping both switches (the window's Reset tuning defaults)",
            "enabled:bool - landing effects", "dustEnabled:bool - landing dust",
            "intensity:number - buildup rate", "sizeMultiplier:number", "visibility:number", "darkness:number",
            "streakStrength:number", "centerStrength:number", "edgeSoftness:number",
            "erosionThreshold:number - Pa", "dustOpacity:number", "dustSize:number", "dustSpeed:number",
            "highlight:bool - the diagnostic magenta highlight (not saved)",
            "window:bool - show or hide the window (not saved)",
        ])]
    internal static string Settings(string parameters) => Mod.AgentSettings(parameters);

    [AgentCommand("blasto.testMark",
        Summary = "Presses Place test mark below vehicle: queues a 20 m diagnostic mark under the controlled vehicle (within 350 m of dry terrain) for the next simulation apply, enables the effects and turns the highlight on. Returns whether it was queued; read blasto.state after a short wait.",
        Params = ["highlight:bool - false turns the highlight back off at once (default: on, as the button leaves it)"])]
    internal static string TestMark(string parameters) => Mod.AgentTestMark(parameters);

    [AgentCommand("blasto.inspect", Summary = "Frame the newest local blast mark with the free camera.",
        Params = ["height:number - metres above the site", "behind:number - metres back along U",
            "along:number - aim offset along U in metres", "side:number - aim offset along V in metres",
            "fov:number - vertical degrees"])]
    internal static string Inspect(string parameters) => Mod.AgentInspect(parameters);

    [AgentCommand("blasto.clear",
        Summary = "Confirms Clear this scene's marks: every mark and pending sample goes at the next simulation apply. Saves on disk change only when saved again.")]
    internal static string Clear() => Mod.AgentClear();

    [AgentCommand("blasto.rebuild",
        Summary = "Schedules the game's renderer rebuild, the one a graphics-settings change triggers (Program.ScheduleRendererRebuild), which rebuilds the terrain pipelines and so Blasto's. Returns the build count before and the count to expect after (blasto.state renderer.builds).")]
    internal static string Rebuild() => Mod.AgentRebuild();

    [AgentCommand("blasto.window",
        Summary = "Shows or hides the window and prepares it for pointing: open the Diagnostics header, fit the window inside the game window, scroll one control into view. Takes effect the next time the window draws; blasto.state's ui then gives each control's centre in window pixels and whether it is visible.",
        Params =
        [
            "visible:bool - show or hide the window",
            "diagnostics:bool - true opens the Diagnostics header",
            "fit:bool - true places the window at the top left and sizes it to the game window's height",
            "scrollTo:string - a control to scroll into view: Enable, Dust, ResetTuning, Diagnostics, Highlight, PlaceTestMark, CopyDiagnostics, ClearMarks, ClearConfirm or ClearCancel",
        ])]
    internal static string Window(string parameters) => Mod.AgentWindow(parameters);

    [AgentCommand("blasto.diagnostics",
        Summary = "The report Copy diagnostics produces, as text. With log, it is also written to the game log as the button does; the clipboard is not touched.",
        Params = ["log:bool - also write the report to the game log"])]
    internal static string Diagnostics(string parameters) => Mod.AgentDiagnostics(parameters);
}
