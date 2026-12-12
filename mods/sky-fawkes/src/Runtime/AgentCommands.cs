namespace SkyFawkes.Runtime;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>What a test run can ask this mod: what it is drawing and why, and its settings.</summary>
internal static class AgentCommands
{
    [AgentCommand(
        "skyfawkes.state",
        Summary = "What the re-entry effect is doing: whether the mod is running, the entry it computed for the controlled vehicle (air, shock, wall temperature, whether it drew, the wake column's size and slant, debris streak rate and sparks submitted), every vehicle that has effect state (with its spark emitters), the renderer and the mesh bakes.")]
    internal static string State() => Runtime().AgentState();

    [AgentCommand(
        "skyfawkes.settings",
        Summary = "Reads the mod's settings, after applying any that are given. Changes are saved like changes made in the settings window, except 'previewEnabled', which lasts for the session.",
        Params =
        [
            "enabled:bool - the whole effect",
            "intensity:number - shock layer and wake brightness, 0 to 3",
            "trailLength:number - wake length, 0 to 3",
            "hullGlow:number - hull incandescence, 0 to 2",
            "debris:number - debris streaks breaking off the hot hull, 0 to 2",
            "quality:string - Low, Medium or High",
            "castLight:bool - one point light per glowing vehicle",
            "debugTimings:bool - measure the frame hook (reported by skyfawkes.state)",
            "previewEnabled:bool - force an entry on the controlled vehicle wherever it is",
            "previewSpeedKms:number - preview air speed, 0.5 to 50 km/s",
            "previewDensity:number - preview air density, 1e-7 to 1 kg/m3",
            "previewFlow:string - Velocity, TailFirst, NoseFirst or BellyFirst",
            "reset:bool - restore every setting to its default first",
            "window:bool - show or hide the settings window (not a setting, so not saved; skyfawkes.state reports it)",
            "tab:string - open a tab of the settings window: effect, look, preview or diagnostics (skyfawkes.state settingsUi reports it)",
        ])]
    internal static string Settings(string parameters) => Runtime().AgentSettings(parameters);

    [AgentCommand(
        "skyfawkes.animate",
        Summary = "Advances the effect's animation by a number of seconds on the next frame, also while the simulation is paused. Paused, a picture after each step gives frames a known time apart with nothing else changing, which is how the speed of the motion is looked at.",
        Params = ["seconds:number - how far to advance, 0 to 60 (e.g. 0.0333 for one frame at 30 fps)"])]
    internal static string Animate(string parameters) => Runtime().AgentAnimate(parameters);

    [AgentCommand(
        "skyfawkes.gpu",
        Summary = "The GPU-only plasma experiment (docs/experiments/gpu-volumetric.md): applies what is given and returns its state with the GPU time of each pass. Off at start; nothing is saved.",
        Params =
        [
            "enabled:bool - run the experiment on the controlled vehicle",
            "classic:bool - draw the mod's own plasma as well",
            "plasma:bool - draw the raymarch (off: the passes still run)",
            "view:string - Plasma, Temperature or Density (the last two: a slice through the middle of the box)",
            "voxels:bool - draw the voxels the craft is made of, with the game's voxel view",
            "source:string - PartMeshes or Colliders",
            "voxelCells:int - voxels on the craft's longest axis, 8 to 128",
            "everyFrame:bool - voxelize in every frame",
            "flowCells:int - the flow box is this many cells square and twice as long, 32 to 192",
            "steps:int - solver steps a frame, 0 to 64",
            "cfl:number - time step, in cells of free-stream travel, 0.02 to 0.5",
            "gamma:number - the solver's ratio of specific heats, 1.05 to 1.67",
            "maxMach:number - the solver's highest Mach number, 1.5 to 40",
            "order:number - 0 first order, 1 second order",
            "threshold:number - a cell less open than this is solid, 0.05 to 0.99",
            "afterglow:number - share of the afterglow lost per cell of travel, 0 to 1",
            "brightness:number - times the mod's shock and wake radiance, 0 to 100",
            "stride:number - ray step, cells, 0.25 to 8",
            "raySteps:number - most steps of a ray, 8 to 1024",
            "streaks:number - streak contrast, 0 to 1",
            "profile:bool - record the game's GPU profiler without its window",
            "restart:bool - start the flow over",
            "rebuild:bool - rebuild the pipelines from the shaders' current modules (after shader.reload)",
            "statistics:bool - gather solver and voxel statistics; they are in the state some frames later",
        ])]
    internal static string Gpu(string parameters) => Runtime().AgentGpu(parameters);

    private static ReentryRuntime Runtime() =>
        GameHooks.Runtime ?? throw new InvalidOperationException(
            "sky-fawkes is not running: its initialization failed or it has been unloaded. The game log has the reason: " +
            (RuntimeLog.LastError ?? "none recorded"));
}
