using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The rovers system's patches (docs/rovers/integration.md, "Hooks"; docs/upgrade-ksa/mods/pre-game.md). All go in
/// together or none do: a missing target throws before anything is patched, a failed patch rolls the others back.
/// </summary>
internal static class RoverPatches
{
    private static readonly List<(MethodBase Target, MethodInfo Patch)> Applied = [];
    private static RoverRegistry? _registry;
    private static Action<string>? _log;

    /// <summary>Refresh failures, for rover.state (main thread).</summary>
    public static int RefreshFaults { get; private set; }
    public static string? LastRefreshFault { get; private set; }

    public static bool IsApplied => Applied.Count > 0;

    public static void Apply(Harmony harmony, RoverRegistry registry, Action<string> log)
    {
        MethodBase simulate = AccessTools.Method(typeof(ConstraintSim), nameof(ConstraintSim.Simulate))
            ?? throw new MissingMethodException(typeof(ConstraintSim).FullName, nameof(ConstraintSim.Simulate));
        MethodBase applySolvers = AccessTools.Method(typeof(Universe), nameof(Universe.ApplyVehicleSolvers))
            ?? throw new MissingMethodException(typeof(Universe).FullName, nameof(Universe.ApplyVehicleSolvers));
        // After the game's gizmos are reset for the frame and before it draws: where the probe's markers go.
        MethodBase prepareImGui = AccessTools.Method(typeof(Program), "PrepareImGui")
            ?? throw new MissingMethodException(typeof(Program).FullName, "PrepareImGui");
        _registry = registry;
        _log = log;
        RefreshFaults = 0;
        LastRefreshFault = null;
        try
        {
            Patch(harmony, simulate, nameof(SimulateHook.Prefix), typeof(SimulateHook), prefix: true);
            // First, so the registry is fresh before another postfix on the same point (the clock pace) reads it.
            Patch(harmony, applySolvers, nameof(AfterVehicleSolvers), typeof(RoverPatches), prefix: false, Priority.First);
            Patch(harmony, prepareImGui, nameof(ProbeMarkers.Draw), typeof(ProbeMarkers), prefix: false);
        }
        catch
        {
            Remove(harmony);
            throw;
        }
    }

    public static void Remove(Harmony harmony)
    {
        foreach (var (target, patch) in Applied) harmony.Unpatch(target, patch);
        Applied.Clear();
        _registry = null;
        ProbeMarkers.Clear();
    }

    private static void Patch(Harmony harmony, MethodBase target, string name, Type owner, bool prefix, int priority = Priority.Normal)
    {
        MethodInfo method = AccessTools.Method(owner, name) ?? throw new MissingMethodException(owner.FullName, name);
        var patch = new HarmonyMethod(method) { priority = priority };
        if (prefix) harmony.Patch(target, prefix: patch);
        else harmony.Patch(target, postfix: patch);
        Applied.Add((target, method));
    }

    private static void AfterVehicleSolvers()
    {
        try
        {
            _registry?.Refresh();
        }
        catch (Exception ex)
        {
            if (RefreshFaults++ == 0) _log?.Invoke($"rovers: refresh failed: {ex}");
            LastRefreshFault = ex.Message;
        }
    }
}
