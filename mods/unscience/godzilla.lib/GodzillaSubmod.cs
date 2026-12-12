using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.GarrysTorchLib;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.GodzillaLib;

public sealed partial class GodzillaSubmod : ISubmod
{
    private const string Owner = "Godzilla";
    private sealed record Session(VesselScaleSnapshot Snapshot, bool Smart, float3 Factor, bool ScalePhysics, bool ScaleColliders);
    private readonly Dictionary<Vehicle, Session> _sessions = new();
    private readonly ConsoleFilterCombo _vessel = new("godzilla-vessel");
    private string? _vehicleId;
    private bool _smart = true;
    private float _uniform = 1;
    private float3 _axes = new(1);
    private string _status = "";
    private bool _disposed;

    public bool ScalePhysics { get; private set; } = true;
    public bool ScaleColliders { get; private set; } = true;
    public bool VisualOnly => !ScalePhysics && !ScaleColliders;

    /// <summary>Compatibility shortcut: enable/disable both physical scaling channels.</summary>
    public void SetVisualOnly(bool value) => SetChannels(!value, !value);
    public void SetScalePhysics(bool value) => SetChannels(value, ScaleColliders);
    public void SetScaleColliders(bool value) => SetChannels(ScalePhysics, value);

    private void SetChannels(bool physics, bool colliders)
    {
        if (_disposed || (ScalePhysics == physics && ScaleColliders == colliders)) return;
        ScalePhysics = physics;
        ScaleColliders = colliders;
        PhysicsFrameHook.Enqueue(() =>
        {
            if (_disposed) return;
            foreach (var (vehicle, session) in _sessions.ToArray())
                ApplyNow(vehicle, session.Smart, session.Factor, physics, colliders);
        });
    }

    public string Name => "Godzilla";
    public string Tooltip => "Resize vessels and kittens. Smart scaling preserves the craft's layout.";
    public void Initialize() => PhysicsFrameHook.BeforePhysics += CheckSessions;
    public void Update(double dt) { }

    /// <summary>Schedule a scale edit at the next safe physics handoff.</summary>
    public void RequestApply(Vehicle vehicle, bool smart, float3 factor)
    {
        if (!WeldScale.IsValid(factor)) { _status = "Each scale must be positive and finite."; return; }
        if (smart) factor = new float3(factor.X);
        _status = $"Applying to {vehicle.Id}…";
        bool physics = ScalePhysics, colliders = ScaleColliders;
        PhysicsFrameHook.Enqueue(() => ApplyNow(vehicle, smart, factor, physics, colliders));
    }

    private void ApplyNow(Vehicle vehicle, bool smart, float3 factor, bool physics, bool colliders)
    {
        if (_disposed) return;
        if (!IsLive(vehicle)) { _status = "That vessel is no longer available."; return; }
        if (!VehicleScaleOwnership.TryAcquire(vehicle, Owner))
        {
            _status = $"Release {VehicleScaleOwnership.GetOwner(vehicle)} control of this vessel first (unweld a source).";
            return;
        }
        VesselScaleSnapshot? snapshot = null;
        bool mutationStarted = false;
        try
        {
            snapshot = _sessions.TryGetValue(vehicle, out var session) ? session.Snapshot : new(vehicle);
            snapshot.ValidateApply(factor, physics, colliders);
            mutationStarted = true;
            snapshot.Apply(smart, factor, physics, colliders);
            _sessions[vehicle] = new(snapshot, smart, factor, physics, colliders);
            _status = $"Applied {(smart ? "Smart" : "XYZ")} scaling (physics {(physics ? "on" : "off")}, colliders {(colliders ? "on" : "off")}) to {vehicle.Id}.";
        }
        catch (Exception ex)
        {
            _status = $"Could not scale {vehicle.Id}: {ex.Message}";
            Console.WriteLine($"godzilla: {ex}");
            if (!mutationStarted)
            {
                if (!_sessions.ContainsKey(vehicle)) VehicleScaleOwnership.Release(vehicle, Owner);
                return; // Unsupported settings must not undo an existing successful session.
            }
            // Roll back partial mutations before the next worker can snapshot them.
            try
            {
                snapshot?.Restore();
                _sessions.Remove(vehicle);
                VehicleScaleOwnership.Release(vehicle, Owner);
            }
            catch (Exception restoreError)
            {
                // Keep the snapshot and ownership so Restore remains available for retry.
                if (snapshot != null) _sessions[vehicle] = new(snapshot, smart, factor, physics, colliders);
                _status += " Restoration also failed; use Restore to retry.";
                Console.WriteLine($"godzilla: restore failed: {restoreError}");
            }
        }
    }

    public void RequestRestore(Vehicle vehicle)
    {
        _status = $"Restoring {vehicle.Id}…";
        PhysicsFrameHook.Enqueue(() => { if (!_disposed) Restore(vehicle); });
    }

    private void Restore(Vehicle vehicle)
    {
        if (!_sessions.TryGetValue(vehicle, out var session)) return;
        try
        {
            if (IsLive(vehicle)) session.Snapshot.Restore();
            else ColliderScalePatches.Forget(vehicle);
            VisualScalePatches.ClearScale(vehicle);
            _sessions.Remove(vehicle);
            VehicleScaleOwnership.Release(vehicle, Owner);
            _status = $"Restored {vehicle.Id}.";
        }
        catch (Exception ex)
        {
            _status = $"Restore failed for {vehicle.Id}: {ex.Message}";
            Console.WriteLine($"godzilla: {ex}");
        }
    }

    private static bool IsLive(Vehicle vehicle) => !vehicle.IsDisposed && VehicleProvider.GetAllVehicles(true).Contains(vehicle);

    private void CheckSessions(double dt, UniverseTime time)
    {
        foreach (var (vehicle, session) in _sessions.ToArray())
        {
            if (!IsLive(vehicle))
            {
                VisualScalePatches.ClearScale(vehicle);
                ColliderScalePatches.Forget(vehicle);
                _sessions.Remove(vehicle);
                VehicleScaleOwnership.Release(vehicle, Owner);
            }
            else if (!session.Snapshot.TopologyMatches() || !ColliderScalePatches.TopologyMatches(vehicle))
            {
                Restore(vehicle);
                _status = $"{vehicle.Id}'s parts changed; restored its remaining parts. Detached pieces keep their current size.";
            }
        }
    }

    private static readonly string[] Modes = { "WHOLE CRAFT", "EACH PART" };
    private static readonly string[] RestoreButton = { "RESTORE" };

    public void RenderContent()
    {
        ConsoleUi.Section("Size", first: true);
        _vehicleId ??= VehicleProvider.GetControlledVehicle()?.Id;
        if (_vessel.VehicleRow("Vessel", _vehicleId, out var picked))
        {
            _vehicleId = picked!.Id;
            if (_sessions.TryGetValue(picked, out var session))
            {
                _smart = session.Smart;
                _uniform = session.Factor.X;
                _axes = session.Factor;
            }
        }
        var target = VehicleProvider.GetAllVehicles().FirstOrDefault(v => !v.IsDisposed && v.Id == _vehicleId);

        int mode = _smart ? 0 : 1;
        if (ConsoleUi.ChoiceRow("Scale", "godzilla-mode", Modes, ref mode,
                "Whole craft keeps its proportions and the space between parts. Each part sets every part's own size and leaves the spacing alone."))
            _smart = mode == 0;
        if (_smart) ConsoleUi.DragRow("Size", "godzilla-size", ref _uniform, WeldScale.Minimum, WeldScale.Maximum, 0.01f, 2, " x");
        else ConsoleUi.Drag3Row("Size", "godzilla-axes", ref _axes, WeldScale.Minimum, WeldScale.Maximum, 0.01f, 2, " x");
        if (!_smart && !ScalePhysics) ConsoleUi.Hint("With physics off, the whole craft is stretched along its axes, spacing included.");

        ConsoleUi.Gap();
        if (ConsoleUi.Button("USE CONTROLLED VESSEL", ConsoleUi.ButtonColumn(3), id: "godzilla-controlled"))
            _vehicleId = VehicleProvider.GetControlledVehicle()?.Id;
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RESTORE ORIGINAL", ConsoleUi.ButtonColumn(2), id: "godzilla-restore", enabled: target != null && _sessions.ContainsKey(target)))
            RequestRestore(target!);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("APPLY", ConsoleUi.FullWidth, ConsoleButton.Primary, "godzilla-apply", target != null,
                "Lasts for this session. Growing on the ground can push the vessel into it."))
            RequestApply(target!, _smart, _smart ? new float3(_uniform) : _axes);
        if (_status.Length > 0)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint(_status);
        }

        ConsoleUi.Section("What grows");
        ConsoleUi.Hint("For every scaled vessel. What you see always grows.");
        ConsoleUi.Gap();
        bool physics = ScalePhysics, colliders = ScaleColliders;
        if (ConsoleUi.CheckboxRow("Physics", "godzilla-physics", ref physics, "Mass, inertia, drag and the size of the physics bubble.")) SetScalePhysics(physics);
        if (ConsoleUi.CheckboxRow("Colliders", "godzilla-colliders", ref colliders, "The size it collides at. Stretched shapes use their largest axis.")) SetScaleColliders(colliders);
        if (!ScalePhysics && ScaleColliders)
            ConsoleUi.Hint("With physics off, very large vessels can miss contacts outside their original bubble.");

        if (_sessions.Count == 0) return;
        ConsoleUi.Section("Scaled vessels");
        foreach (var (vehicle, session) in _sessions.ToArray())
        {
            ImGui.PushID(vehicle.Id);
            string size = session.Smart ? ConsoleUi.Number(session.Factor.X, 2, " x") : "each part";
            if (ConsoleUi.ActionRow(vehicle.Id, $"{size}, physics {(session.ScalePhysics ? "on" : "off")}, colliders {(session.ScaleColliders ? "on" : "off")}",
                    "godzilla-scaled", RestoreButton) == 0)
                RequestRestore(vehicle);
            ImGui.PopID();
        }
        ConsoleUi.Gap();
        if (ConsoleUi.Button("RESTORE ALL", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "godzilla-restore-all"))
            foreach (var vehicle in _sessions.Keys.ToArray()) RequestRestore(vehicle);
    }

    public void Dispose()
    {
        _disposed = true;
        PhysicsFrameHook.BeforePhysics -= CheckSessions;
        JobSystems.OrbitSolvers.Wait();
        JobSystems.VehicleSolver.Wait();
        JobSystems.ClothSolvers.Wait();
        foreach (var vehicle in _sessions.Keys.ToArray()) Restore(vehicle);
        foreach (var vehicle in _sessions.Keys)
        {
            VisualScalePatches.ClearScale(vehicle);
            ColliderScalePatches.Clear(vehicle);
            VehicleScaleOwnership.Release(vehicle, Owner);
        }
        _sessions.Clear();
    }
}
