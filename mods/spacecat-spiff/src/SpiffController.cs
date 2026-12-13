using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Brutal.Numerics;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// Which EVA kittens are Spacecat Spiffs. "Configured" kittens carry the Spacecat Spiff attachment nodes and can be
/// edited in the vehicle editor; "enabled" kittens fly as rigid rockets (vessel physics, vessel input, the flight
/// computer). Every change is queued to <see cref="SpiffFrameHook"/> so it runs between physics steps.
/// The player-facing actions are in SpiffController.Actions.cs.
/// </summary>
public sealed partial class SpiffController
{
    private readonly Dictionary<KittenEva, SpiffEvaSettings> _enabled = new();
    private readonly HashSet<KittenEva> _configured = new();
    private KittenEva[] _enabledSnapshot = Array.Empty<KittenEva>();
    private bool _disposed;
    private bool _pending;
    private string _status = "";

    public static SpiffController? Instance { get; private set; }
    // The control frame and RCS mapping are also read by physics workers. Publish membership
    // snapshots so pruning a disposed kitten never races a worker's Dictionary lookup.
    public bool IsEnabled(KittenEva kitten) => Array.IndexOf(Volatile.Read(ref _enabledSnapshot), kitten) >= 0;
    public bool IsConfigured(KittenEva kitten) => !_disposed && _configured.Contains(kitten);
    private void PublishEnabled() => Volatile.Write(ref _enabledSnapshot, _enabled.Keys.ToArray());

    /// <summary>Kittens in Spacecat Spiff mode right now.</summary>
    public int EnabledCount => _enabled.Count;

    /// <summary>The window's status line (empty when there is nothing to say).</summary>
    internal string Status => _status;

    /// <summary>When <see cref="Status"/> last changed (<see cref="Environment.TickCount64"/>).</summary>
    internal long StatusTicks { get; private set; }

    /// <summary>A queued change waits for the next physics step.</summary>
    internal bool IsPending => _pending;

    private void SetStatus(string text)
    {
        _status = text;
        StatusTicks = Environment.TickCount64;
    }

    public void Initialize() => Instance = this;

    public void Update(double dt)
    {
        // A new save/system never inherits activation, even if its vehicle ids are identical.
        if (Universe.CurrentSystem == null) _pending = false;
        OnUpdate();
        if (_configured.Count == 0) return;
        var live = VehicleProvider.GetAllVehicles(includeDebris: true);
        bool changed = false;
        foreach (var kitten in _configured.ToArray())
            if (kitten.IsDisposed || !live.Contains(kitten))
            {
                _configured.Remove(kitten);
                changed |= _enabled.Remove(kitten);
            }
        if (changed) PublishEnabled();
    }

    /// <summary>Per-frame work of the player-facing features (load restore, stability assist).</summary>
    partial void OnUpdate();

    private void Queue(KittenEva kitten, Action action)
    {
        if (_pending) return;
        _pending = true;
        SpiffFrameHook.Enqueue(() =>
        {
            _pending = false;
            if (_disposed) return;
            try
            {
                if (kitten.IsDisposed || !VehicleProvider.GetAllVehicles(includeDebris: true).Contains(kitten))
                    throw new InvalidOperationException("That kitten is no longer here.");
                action();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message);
                Console.WriteLine($"spacecat-spiff: {ex}");
            }
        });
    }

    private void Enable(KittenEva kitten)
    {
        if (IsEnabled(kitten)) return;
        CheckCanEnter(kitten);
        Configure(kitten);
        var original = new SpiffEvaSettings(kitten);
        StopEngines(kitten);
        kitten.FlightComputer.AttitudeMode = FlightComputerAttitudeMode.Manual;
        // The jetpack leaves its last facing here as angles (PhysicsBubble.ApplyMmuAttitudeTarget); RATE reads the
        // same field as a turn rate, and the kitten would spin at up to 180 degrees/s.
        kitten.FlightComputer.CustomAttitudeTarget = double3.Zero;
        kitten.FlightComputer.BurnMode = FlightComputerBurnMode.Manual;
        kitten.FlightComputer.SetManualThrustMode(FlightComputerManualThrustMode.Direct);
        _enabled.Add(kitten, original);
        PublishEnabled();
        SpiffRcsOrientationPatches.InvalidateCache(kitten);
        SetStatus("Spacecat Spiff mode. Arm the engines and throttle up when ready.");
        Console.WriteLine($"spacecat-spiff: Spacecat Spiff mode {kitten.Id}");
    }

    private static void CheckCanEnter(KittenEva kitten)
    {
        if (!SpiffPatches.Ready)
            throw new InvalidOperationException("Spacecat Spiff could not hook into the game; see the game log.");
        if (Program.IsEditorOpen)
            throw new InvalidOperationException("Return to flight first.");
        if (kitten.LocomotionState.Mode == LocomotionMode.Ladder)
            throw new InvalidOperationException("Let go of the ladder first.");
    }

    private void Configure(KittenEva kitten)
    {
        if (IsConfigured(kitten)) return;
        SpiffConnectors.EnsureDefaults(kitten.Parts.Root);
        kitten.Parts.RecomputeAllDerivedData();
        kitten.UpdateVehicleConfiguration();
        _configured.Add(kitten);
    }

    private void Disable(KittenEva kitten)
    {
        if (!_enabled.TryGetValue(kitten, out var original)) return;
        if (Program.IsEditorOpen)
            throw new InvalidOperationException("Return to flight first.");
        StopEngines(kitten);
        original.Restore(kitten);
        _enabled.Remove(kitten);
        PublishEnabled();
        SpiffRcsOrientationPatches.InvalidateCache(kitten);
        SetStatus("Back to EVA.");
        Console.WriteLine($"spacecat-spiff: EVA mode {kitten.Id}");
    }

    private static void StopEngines(KittenEva kitten)
    {
        kitten.ClearHeldPlayerInput();
        kitten.SetEnum(VehicleEngine.MainShutdown);
        foreach (var engine in kitten.Parts.Modules.Get<EngineController>())
            engine.SetIsActive(null, false);
        kitten.Parts.RecomputeAllDerivedData();
        kitten.FlightComputer.ReadUpdatedVehicleConfiguration(kitten);
    }

    private void OpenEditor(KittenEva kitten)
    {
        CheckCanEnter(kitten);
        if (Program.ControlledVehicle != kitten)
            throw new InvalidOperationException("Fly this kitten first.");
        Configure(kitten);
        StopEngines(kitten);
        Program.EditorFlag = true;
        SetStatus("Editing the kitten. Exit the editor to fly it.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        // Lifecycle teardown is outside the normal queued handoff: wait before touching modules.
        JobSystems.VehicleSolver.Wait();
        JobSystems.ClothSolvers.Wait();
        if (Program.Editor?.ExistingVehicle is KittenEva editing && IsConfigured(editing))
        {
            // Finish the existing-vessel transaction while the avatar and root guards still
            // exist. This applies the edited tree just as the stock frame-loop teardown does.
            Program.Editor.Dispose();
            Program.Editor = null;
            Program.EditorFlag = false;
            CrewAssignmentWindow.Close();
            VehicleSaves.Close();
        }
        foreach (var pair in _enabled)
        {
            if (pair.Key.IsDisposed) continue;
            try
            {
                StopEngines(pair.Key);
                pair.Value.Restore(pair.Key);
                SpiffRcsOrientationPatches.InvalidateCache(pair.Key);
            }
            catch (Exception ex) { Console.WriteLine($"spacecat-spiff: teardown {pair.Key.Id}: {ex}"); }
        }
        _enabled.Clear();
        _configured.Clear();
        PublishEnabled();
        _disposed = true;
        if (ReferenceEquals(Instance, this)) Instance = null;
    }
}
