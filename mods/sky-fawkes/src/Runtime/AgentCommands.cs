namespace SkyFawkes.Runtime;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>What a test run can ask this mod: what it is drawing and why, and its settings.</summary>
internal static class AgentCommands
{
    [AgentCommand(
        "skyfawkes.state",
        Summary = "What the re-entry effect is doing: whether the mod is running, the entry it computed for the controlled vehicle (air, shock, wall temperature, whether it drew, trail and streamer length, sparks), every vehicle that has effect state with its box of gas, the renderer and the cost of the hooks.")]
    internal static string State() => Runtime().AgentState();

    [AgentCommand(
        "skyfawkes.settings",
        Summary = "Reads the mod's settings, after applying any that are given. Changes are saved like changes made in the settings window, except 'previewEnabled', which lasts for the session.",
        Params =
        [
            "enabled:bool - the whole effect",
            "intensity:number - shock layer and trail brightness, 0 to 10",
            "trailLength:number - trail length, 0 to 10",
            "hullGlow:number - hull incandescence, 0 to 10",
            "debris:number - sparks breaking off the hot hull, 0 to 10",
            "saturation:number - colour, 0 white to 3",
            "shockBrightness:number - the hot layer on the hull's front, 0 to 10",
            "trailBrightness:number - the gas behind the vehicle, 0 to 10",
            "streakiness:number - streak contrast, 0 to 2",
            "flowSpeed:number - pace of every motion, 0 to 4",
            "streamerLength:number - how far back the streamers run, 0 to 10",
            "streamerBrightness:number - 0 to 10",
            "streamerCount:number - how many there are, 0.25 to 4; fewer are wider",
            "streamerWidth:number - their width at the root, 0.25 to 4",
            "streamerTaper:number - how much they narrow on their way back, 0 not at all to 4",
            "streamerVariation:number - how unlike one another and how restless they are, 0 even to 3",
            "plumeGlow:number - brightness of the soft glow between the streamers, 0 off to 4",
            "sparkBrightness:number, sparkLength:number, sparkSize:number - 0 to 10",
            "lightStrength:number - light cast on the surroundings, 0 to 10",
            "quality:string - Low, Medium or High",
            "detail:number - cells for a vehicle's size on the screen, 0.25 to 4",
            "solverSpeed:number - how fast the gas follows a turn, 0.25 to 2",
            "alwaysSolve:bool - solve the gas in every frame, settled or not (session only)",
            "sliceView:string - Off, Temperature or Afterglow: a slice through the gas in place of the plasma (session only)",
            "castLight:bool - point lights for every glowing vehicle",
            "debugTimings:bool - measure the hooks (reported by skyfawkes.state)",
            "previewEnabled:bool - force an entry on the controlled vehicle wherever it is",
            "previewSpeedKms:number - preview air speed, 0.5 to 50 km/s",
            "previewDensity:number - preview air density, 1e-7 to 1 kg/m3",
            "previewFlow:string - Velocity, TailFirst, NoseFirst or BellyFirst",
            "reset:bool - restore every setting to its default first",
            "window:bool - show or hide the settings window (not a setting, so not saved; skyfawkes.state reports it)",
            "tab:string - open a tab of the settings window: effect, look, gas, preview or diagnostics (skyfawkes.state settingsUi reports it)",
        ])]
    internal static string Settings(string parameters) => Runtime().AgentSettings(parameters);

    [AgentCommand(
        "skyfawkes.animate",
        Summary = "Advances the effect's animation by a number of seconds on the next frame, also while the simulation is paused. Paused, a picture after each step gives frames a known time apart with nothing else changing, which is how the speed of the motion is looked at.",
        Params =
        [
            "seconds:number - how far to advance, 0 to 60 (e.g. 0.0333 for one frame at 30 fps)",
            "phase:number - first puts every vehicle's motion at this place of its cycle, 0 to under 32768: with flowSpeed 0 it stays there, so pictures of two builds show the same moment",
        ])]
    internal static string Animate(string parameters) => Runtime().AgentAnimate(parameters);

    [AgentCommand(
        "skyfawkes.gas",
        Summary = "The gas round every glowing vehicle: the size of its box, solver steps made and left, where its first gas came from, its voxels, and the GPU time of each stage. Applies what is given first.",
        Params =
        [
            "restart:bool - start every vehicle's gas over from undisturbed air",
            "count:bool - count the controlled vehicle's solid, repaired and quiet cells and its surface points; they are in the answer about ten frames later",
            "crew:bool - give the kittens on the seats a shape for the gas (session only, normally on); false shows what they change, within about a second",
            "profile:bool - record the game's profiler without its window, for the GPU times",
        ])]
    internal static string Gas(string parameters) => Runtime().AgentGas(parameters);

    private static ReentryRuntime Runtime() =>
        GameHooks.Runtime ?? throw new InvalidOperationException(
            "sky-fawkes is not running: its initialization failed or it has been unloaded. The game log has the reason: " +
            (RuntimeLog.LastError ?? "none recorded"));
}
