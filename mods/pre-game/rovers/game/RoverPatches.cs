using System.Reflection;
using HarmonyLib;
using KSA;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The rovers system's patches (docs/rovers/integration.md, "Hooks"; docs/upgrade-ksa/mods/pre-game.md). The physics
/// hooks and the refresh go in together or not at all: a missing target throws before anything is patched, a failed
/// patch rolls the other back. The probe's markers, a test aid, go in apart and may fail alone.
/// </summary>
internal static class RoverPatches
{
    private static readonly List<(MethodBase Target, MethodInfo Patch)> Applied = [];
    private static RoverRegistry? _registry;
    private static Action<string>? _log;
    private static RoverControl? _control;

    /// <summary>Refresh failures, for rover.state (main thread).</summary>
    public static int RefreshFaults { get; private set; }
    public static string? LastRefreshFault { get; private set; }

    public static bool IsApplied => Applied.Count > 0;

    public static void Apply(Harmony harmony, RoverRegistry registry, IClockPace clock, Action<string> log)
    {
        MethodBase onKey = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.OnKey))
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.OnKey));
        MethodBase processInput = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.ProcessInput))
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.ProcessInput));
        MethodBase prepareWorker = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.PrepareWorker))
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.PrepareWorker));
        MethodBase prepareImGuiLooks = AccessTools.Method(typeof(Program), "PrepareImGui")
            ?? throw new MissingMethodException(typeof(Program).FullName, "PrepareImGui");
        MethodBase drawUi = AccessTools.Method(typeof(Program), "OnDrawUiViewports")
            ?? throw new MissingMethodException(typeof(Program).FullName, "OnDrawUiViewports");
        MethodBase simulate = AccessTools.Method(typeof(ConstraintSim), nameof(ConstraintSim.Simulate))
            ?? throw new MissingMethodException(typeof(ConstraintSim).FullName, nameof(ConstraintSim.Simulate));
        MethodBase constrained = AccessTools.Method(typeof(ConstraintSim), nameof(ConstraintSim.UpdateIsAnyConstrained))
            ?? throw new MissingMethodException(typeof(ConstraintSim).FullName, nameof(ConstraintSim.UpdateIsAnyConstrained));
        MethodBase applySolvers = AccessTools.Method(typeof(Universe), nameof(Universe.ApplyVehicleSolvers))
            ?? throw new MissingMethodException(typeof(Universe).FullName, nameof(Universe.ApplyVehicleSolvers));
        _registry = registry;
        _log = log;
        RefreshFaults = 0;
        LastRefreshFault = null;
        try
        {
            Patch(harmony, simulate, nameof(SimulateHook.Prefix), typeof(SimulateHook), prefix: true);
            Patch(harmony, simulate, nameof(SimulateHook.Postfix), typeof(SimulateHook), prefix: false);
            Patch(harmony, constrained, nameof(SimulateHook.ConstrainedPostfix), typeof(SimulateHook), prefix: false);
            // First, so the registry is fresh before another postfix on the same point (the clock pace) reads it.
            Patch(harmony, applySolvers, nameof(AfterVehicleSolvers), typeof(RoverPatches), prefix: false, Priority.First);
            // Driving (docs/rovers/integration.md, "Keys"), the looks and the HUD.
            Patch(harmony, onKey, nameof(KeyHooks.BeforeOnKey), typeof(KeyHooks), prefix: true);
            Patch(harmony, processInput, nameof(KeyHooks.BeforeProcessInput), typeof(KeyHooks), prefix: true);
            Patch(harmony, prepareWorker, nameof(KeyHooks.BeforePrepareWorker), typeof(KeyHooks), prefix: true);
            Patch(harmony, prepareImGuiLooks, nameof(PoseFrame), typeof(RoverPatches), prefix: false);
            Patch(harmony, drawUi, nameof(RoverHud.Draw), typeof(RoverHud), prefix: false);
            Patch(harmony, drawUi, nameof(RoverWindow.DrawSafe), typeof(RoverWindow), prefix: false);
            _control = new RoverControl(clock, log);
            _control.Start();
        }
        catch
        {
            Remove(harmony);
            throw;
        }
        ApplyMarkers(harmony);
        SoftWheelLooks.Apply(harmony, registry, (target, patch) => Applied.Add((target, patch)));
        if (SoftWheelLooks.Problem != null) _log?.Invoke("rovers: " + SoftWheelLooks.Problem);
    }

    /// <summary>Why the probe's markers cannot be drawn, or null. A test aid: its failure never stops the rovers.</summary>
    public static string? MarkersProblem { get; private set; }

    private static void ApplyMarkers(Harmony harmony)
    {
        MarkersProblem = null;
        try
        {
            // After the game's gizmos are reset for the frame and before it draws.
            MethodBase prepareImGui = AccessTools.Method(typeof(Program), "PrepareImGui")
                ?? throw new MissingMethodException(typeof(Program).FullName, "PrepareImGui");
            Patch(harmony, prepareImGui, nameof(ProbeMarkers.Draw), typeof(ProbeMarkers), prefix: false);
        }
        catch (Exception ex)
        {
            MarkersProblem = "probe markers unavailable: " + ex.Message;
            _log?.Invoke("rovers: " + MarkersProblem);
        }
    }

    public static void Remove(Harmony harmony)
    {
        foreach (var (target, patch) in Applied) harmony.Unpatch(target, patch);
        Applied.Clear();
        _control?.Stop();
        _control = null;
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

    private static void PoseFrame()
    {
        if (_registry == null) return;
        Poser.Frame(_registry, _registry.Catalogue);
    }

    /// <summary>Managed bytes allocated by the main-thread frame work (registry, control, debug views), for P4.</summary>
    public static long FrameAllocatedBytes;

    private static void AfterVehicleSolvers()
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            _registry?.Refresh();
            if (_registry != null)
            {
                // The snapshots the main thread reads this frame, copied while the workers are idle (review 5).
                foreach (RoverInstance rover in _registry.Rovers) rover.ShowLatest();
                _control?.Frame(_registry);
                try { DebugViews.Frame(_registry); }
                catch (Exception ex) { RoverControl.Fault(ex); }
            }
        }
        catch (Exception ex)
        {
            try { _control?.ReleaseClock(); } catch { }

            if (RefreshFaults++ == 0) _log?.Invoke($"rovers: refresh failed: {ex}");
            LastRefreshFault = ex.Message;
        }
        FrameAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
    }
}
