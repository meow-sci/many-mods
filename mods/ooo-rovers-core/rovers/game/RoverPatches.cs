using System.Reflection;
using BepuPhysics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The rovers system's patches (docs/rovers/integration.md, "Hooks"; docs/upgrade-ksa/mods/ooo-rovers-core.md). The physics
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
        MethodBase windowKey = AccessTools.Method(typeof(Program), nameof(Program.OnKey))
            ?? throw new MissingMethodException(typeof(Program).FullName, nameof(Program.OnKey));
        MethodBase focus = AccessTools.Method(typeof(Program), nameof(Program.OnFocus))
            ?? throw new MissingMethodException(typeof(Program).FullName, nameof(Program.OnFocus));
        MethodBase onKey = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.OnKey))
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.OnKey));
        MethodBase processInput = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.ProcessInput))
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.ProcessInput));
        MethodBase prepareWorker = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.PrepareWorker))
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.PrepareWorker));
        MethodBase drawUi = AccessTools.Method(typeof(Program), "OnDrawUiViewports")
            ?? throw new MissingMethodException(typeof(Program).FullName, "OnDrawUiViewports");
        MethodBase partMenu = AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)])
            ?? throw new MissingMethodException(typeof(Part).FullName, nameof(Part.ShowContextMenu));
        MethodBase partInfo = AccessTools.Method(typeof(Part), nameof(Part.DrawPartInfo), [])
            ?? throw new MissingMethodException(typeof(Part).FullName, nameof(Part.DrawPartInfo));
        MethodBase spawnBounds = AccessTools.Method(typeof(PartTree), nameof(PartTree.ComputeSpawnBoundingBoxAsmb))
            ?? throw new MissingMethodException(typeof(PartTree).FullName, nameof(PartTree.ComputeSpawnBoundingBoxAsmb));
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
            Patch(harmony, windowKey, nameof(KeyHooks.BeforeWindowKey), typeof(KeyHooks), prefix: true);
            Patch(harmony, focus, nameof(KeyHooks.BeforeFocus), typeof(KeyHooks), prefix: true);
            Patch(harmony, onKey, nameof(KeyHooks.BeforeOnKey), typeof(KeyHooks), prefix: true);
            Patch(harmony, processInput, nameof(KeyHooks.BeforeProcessInput), typeof(KeyHooks), prefix: true);
            Patch(harmony, prepareWorker, nameof(KeyHooks.BeforePrepareWorker), typeof(KeyHooks), prefix: true);
            Patch(harmony, drawUi, nameof(RoverHud.Draw), typeof(RoverHud), prefix: false);
            Patch(harmony, drawUi, nameof(RoverWindow.DrawSafe), typeof(RoverWindow), prefix: false);
            Patch(harmony, partMenu, nameof(WheelPartMenu.AfterMenu), typeof(WheelPartMenu), prefix: false);
            Patch(harmony, partInfo, nameof(WheelPartMenu.BeforeInfo), typeof(WheelPartMenu), prefix: true);
            Patch(harmony, spawnBounds, nameof(RoverLaunchBounds.AfterSpawnBounds), typeof(RoverLaunchBounds), prefix: false);
            _control = new RoverControl(clock, log);
            _control.Start();
        }
        catch
        {
            Remove(harmony);
            throw;
        }
        // Optional stock menu compatibility. A change to KSA's menu must not disable rover physics.
        try
        {
            var sites = AccessTools.Method(typeof(VehicleLaunchMenu), "SetLocations", Type.EmptyTypes)
                ?? throw new MissingMethodException(typeof(VehicleLaunchMenu).FullName, "SetLocations");
            Patch(harmony, sites, nameof(AfterSetLocations), typeof(RoverPatches), prefix: false);
        }
        catch (Exception ex)
        {
            log("rovers: launch site selection fix unavailable: " + ex.Message);
        }
        ApplyMarkers(harmony);
        ApplyViews(harmony);
        ApplyRecovery(harmony);
        try
        {
            NativeContactTrace.Install(harmony, (target, patch) => Applied.Add((target, patch)));
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: native contact trace unavailable: " + ex.Message);
        }
        try
        {
            NativeManifoldGuard.Install(harmony, (target, patch) => Applied.Add((target, patch)));
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: native manifold guard unavailable: " + ex.Message);
        }
        try
        {
            var readImpulse = AccessTools.Method(typeof(Solver), nameof(Solver.GetAccumulatedImpulseMagnitudeSquared),
                [typeof(ConstraintHandle)]) ?? throw new MissingMethodException(typeof(Solver).FullName,
                    nameof(Solver.GetAccumulatedImpulseMagnitudeSquared));
            Patch(harmony, readImpulse, nameof(ContactImpulseGuard.BeforeRead), typeof(ContactImpulseGuard), prefix: true);
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: cached contact impulse guard unavailable: " + ex.Message);
        }
        try
        {
            var addVehicle = AccessTools.Method(typeof(ConstraintSim), nameof(ConstraintSim.AddVehicle), [typeof(VehicleUpdateState)])
                ?? throw new MissingMethodException(typeof(ConstraintSim).FullName, nameof(ConstraintSim.AddVehicle));
            Patch(harmony, addVehicle, nameof(ContactImpulseGuard.BeforeAddVehicle), typeof(ContactImpulseGuard), prefix: true);
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: native terrain capacity reservation unavailable: " + ex.Message);
        }
        SoftWheelLooks.Apply(harmony, registry, (target, patch) => Applied.Add((target, patch)));
        if (SoftWheelLooks.Problem != null) _log?.Invoke("rovers: " + SoftWheelLooks.Problem);
        try
        {
            var dispose = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose))
                ?? throw new MissingMethodException(typeof(Program).FullName, nameof(Program.Dispose));
            // StarMap unload follows native renderer destruction. Register the early teardown before enabling tracks.
            Patch(harmony, dispose, nameof(TireTracks.BeforeGameDispose), typeof(TireTracks), prefix: true);
            TireTracks.Start(harmony, log);
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: tire tracks unavailable: " + ex.Message);
        }
        try
        {
            var dispose = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose))
                ?? throw new MissingMethodException(typeof(Program).FullName, nameof(Program.Dispose));
            Patch(harmony, dispose, nameof(RoverDust.BeforeGameDispose), typeof(RoverDust), prefix: true);
            RoverDust.Start(log);
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: wheel dust unavailable: " + ex.Message);
        }
        try
        {
            var dispose = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose))
                ?? throw new MissingMethodException(typeof(Program).FullName, nameof(Program.Dispose));
            var update = AccessTools.Method(typeof(GameAudio), nameof(GameAudio.UpdateAudio), [typeof(double)])
                ?? throw new MissingMethodException(typeof(GameAudio).FullName, nameof(GameAudio.UpdateAudio));
            // The game closes its mixer in Program.Dispose, before StarMap unloads mods.
            Patch(harmony, dispose, nameof(RoverSound.BeforeGameDispose), typeof(RoverSound), prefix: true);
            // The camera and every craft are settled for the frame here, and the game sends our changes to the mixer right after.
            Patch(harmony, update, nameof(RoverSound.BeforeUpdateAudio), typeof(RoverSound), prefix: true);
            RoverSound.Start(registry, log);
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: sounds unavailable: " + ex.Message);
        }
    }

    /// <summary>Why the probe's markers cannot be drawn, or null. A test aid: its failure never stops the rovers.</summary>
    public static string? MarkersProblem { get; private set; }

    private static void ApplyRecovery(Harmony harmony)
    {
        try
        {
            var readback = AccessTools.Method(typeof(ConstraintSim), nameof(ConstraintSim.ReadBackFromSim))
                ?? throw new MissingMethodException(typeof(ConstraintSim).FullName, nameof(ConstraintSim.ReadBackFromSim));
            var observe = AccessTools.Method(typeof(RoverRecovery), nameof(RoverRecovery.ObserveReadback));
            harmony.Patch(readback, finalizer: new HarmonyMethod(observe));
            Applied.Add((readback, observe));
#if RECOVERY_TEST
            var inject = AccessTools.Method(typeof(RecoveryTestProbe), nameof(RecoveryTestProbe.BeforeReadback));
            harmony.Patch(readback, prefix: new HarmonyMethod(inject));
            Applied.Add((readback, inject));
#endif
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: native physics recovery unavailable: " + ex.Message);
        }
    }

    private static void ApplyViews(Harmony harmony)
    {
        try
        {
            MethodBase fixedFrame = AccessTools.Method(typeof(FixedController), nameof(FixedController.OnFrame),
                [typeof(IViewport), typeof(double)]) ?? throw new MissingMethodException("FixedController.OnFrame");
            MethodBase draw = AccessTools.Method(typeof(GameViewport), nameof(GameViewport.DrawImGui), [])
                ?? throw new MissingMethodException("GameViewport.DrawImGui");
            Patch(harmony, fixedFrame, nameof(RoverViews.BeforeFixed), typeof(RoverViews), prefix: true);
            Patch(harmony, draw, nameof(RoverViews.BeforeDraw), typeof(RoverViews), prefix: true);
            RoverViews.Available = true;
        }
        catch (Exception ex)
        {
            _log?.Invoke("rovers: inspection cameras unavailable: " + ex.Message);
        }
    }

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
        TireTracks.Stop(harmony);
        RoverDust.Stop();
        RoverSound.Stop();
        RoverViews.Clear();
        RoverViews.Available = false;
        AgentCommands.ReleaseCameraProbe();
        foreach (var (target, patch) in Applied) harmony.Unpatch(target, patch);
        Applied.Clear();
        _control?.Stop();
        _control = null;
        _registry = null;
        ProbeMarkers.Clear();
        RoverRecovery.ClearSharedFault();
    }

    // KSA 6121 draws the first landmark when the old key is absent, but LaunchVehicle still
    // looks up the old key and silently closes. Synchronize the selection at the body change,
    // before the combo is drawn. The constructor chooses StartingLocation itself.
    private static void AfterSetLocations(List<LocationObject> ____locationObjects, ref LocationObject ____selectedLocation)
    {
        if (!____selectedLocation.IsEnabled || ____locationObjects.Count == 0) return;
        foreach (var site in ____locationObjects)
            if (site.GetKey().Equals(____selectedLocation.GetKey(), StringComparison.OrdinalIgnoreCase))
            {
                ____selectedLocation = site;
                return;
            }
        ____selectedLocation = ____locationObjects[0];
    }

    private static void Patch(Harmony harmony, MethodBase target, string name, Type owner, bool prefix, int priority = Priority.Normal)
    {
        MethodInfo method = AccessTools.Method(owner, name) ?? throw new MissingMethodException(owner.FullName, name);
        var patch = new HarmonyMethod(method) { priority = priority };
        if (prefix) harmony.Patch(target, prefix: patch);
        else harmony.Patch(target, postfix: patch);
        Applied.Add((target, method));
    }

    /// <summary>Managed bytes allocated by the main-thread frame work (registry, control, debug views), for P4.</summary>
    public static long FrameAllocatedBytes;

    private static void AfterVehicleSolvers()
    {
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            var reset = RoverResetPopup.Pending;
            RoverResetPopup.Pending = null;
            if (reset is { } choice && choice.Vehicle == Program.ControlledVehicle && _registry?.Find(choice.Vehicle) is { } requested)
            {
                CrabAssist.Clear();
                requested.Recovery.Reset(requested, choice.Forward, choice.Right, choice.Height, choice.Distance);
            }
            if (_registry != null)
                foreach (RoverInstance rover in _registry.Rovers) rover.Recovery.Apply(rover);
            RoverRecovery.ApplySharedFault();
            _registry?.Refresh();
            if (_registry != null)
            {
                if (TireTracks.Enabled) TireTracks.BeginFrame();
                bool dust = RoverDust.Enabled && RoverDust.BeginFrame();
                // The snapshots the main thread reads this frame, copied while the workers are idle (review 5).
                foreach (RoverInstance rover in _registry.Rovers)
                {
                    if (rover.Solver is { } solver) solver.SetTuning(RoverTuningWindow.For(solver.Soil));
                    rover.ShowLatest();
                    rover.Recovery.Capture(rover);
                    if (TireTracks.Enabled) TireTracks.Sample(rover);
                    if (dust) RoverDust.SampleRover(rover);
                }
                if (dust) RoverDust.EndFrame();
                RoverSound.Collect(_registry);
                // Rover poses are also collider transforms. PrepareImGui runs after the next worker dispatch.
                Poser.Frame(_registry, _registry.Catalogue);
                _control?.Frame(_registry);
                RoverViews.Update();
                try { DebugViews.Frame(_registry); }
                catch (Exception ex) { RoverControl.Fault(ex); }
            }
        }
        catch (Exception ex)
        {
            RoverViews.Clear();
            try { _control?.ReleaseClock(); } catch { }

            if (RefreshFaults++ == 0) _log?.Invoke($"rovers: refresh failed: {ex}");
            LastRefreshFault = ex.Message;
        }
        FrameAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
    }
}
