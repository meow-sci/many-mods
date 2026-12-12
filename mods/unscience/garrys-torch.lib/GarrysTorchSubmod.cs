using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using WeldEasingType = MeowSci.KsaAbstractions.EasingType;
using MeowSci.Ui;

namespace MeowSci.GarrysTorchLib;

public sealed partial class GarrysTorchSubmod : ISubmod
{
    public string Name => "Garry's Torch - Vehicle Welding";
    public string Tooltip => "Welds vehicle parts together with adjustable position, rotation, and XYZ scale.";

    public static GarrysTorchSubmod? Instance { get; private set; }

    private readonly List<WeldEntry> _welds = new();
    public IReadOnlyList<WeldEntry> Welds => _welds;
    private readonly PresetManager _presetManager = new();
    private readonly WeldAnimationManager _animationManager = new();

    public WeldAnimationManager AnimationManager => _animationManager;

    // Create weld form state
    private string? _sourceId;
    private string? _presetName;
    private float3 _pendingPosition = new float3(0f, 0f, 0f);
    private float3 _pendingRotation = new float3(0f, 0f, 0f);
    private float3 _pendingScale = WeldScale.Identity;
    private bool _pendingLockRotation = true;
    private bool _pendingCollisions;
    private string? _weldError;

    private readonly ConsoleFilterCombo _sourcePicker = new("gt-source");
    private readonly ConsoleFilterCombo _presetPicker = new("gt-preset");
    private readonly AnchorPicker _target = new("gt-target", subParts: false);
    private readonly PresetDialogs _dialogs = new("gt");

    public void Initialize()
    {
        Instance = this;
        _presetManager.Initialize();
    }

    public void Update(double dt)
    {
    }

    /// <summary>
    /// Called only by GarrysTorchPatches in PrepareFrame, after completed results are applied
    /// and before cloth/vehicle/orbit workers start. Retains player-time weld animation pacing.
    /// </summary>
    internal void UpdateBeforeVehicleSolvers(double dt, UniverseTime stateTime)
    {
        // Applying results may have destroyed a source or target. Cancel its animations before
        // they can write scale through disposed parts; surviving sources still restore scale.
        for (int i = _welds.Count - 1; i >= 0; i--)
            if (_welds[i].Source.IsDisposed || _welds[i].Target.IsDisposed)
                RemoveWeld(_welds[i]);

        _animationManager.Update(dt);

        if (_welds.Count == 0) return;

        var toRemove = new List<WeldEntry>();
        foreach (var weld in _welds)
            if (!WeldEngine.UpdateWeld(weld, stateTime)) toRemove.Add(weld);
        foreach (var weld in toRemove)
            RemoveWeld(weld);
    }

    public void RenderContent()
    {
        RenderCreateSection();

        ConsoleUi.Section($"Welds ({_welds.Count})");
        if (_welds.Count == 0)
        {
            ConsoleUi.Hint("No welds yet.");
            return;
        }
        WeldEntry? toRemove = null;
        for (int i = 0; i < _welds.Count; i++)
        {
            ImGui.PushID(_welds[i].Source.Id);
            RenderWeldSection(_welds[i], first: i == 0, ref toRemove);
            ImGui.PopID();
        }
        if (toRemove != null) RemoveWeld(toRemove);

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("UNWELD ALL", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "gt-unweld-all"))
            for (int i = _welds.Count - 1; i >= 0; i--)
                RemoveWeld(_welds[i]);
    }

    public void RenderFloatingWindows() => _dialogs.Render();

    public void Dispose()
    {
        _animationManager.Clear();
        foreach (var weld in _welds)
        {
            WeldEngine.RestoreVehicleScale(weld.Source);
            VehicleScaleOwnership.Release(weld.Source, "Garry's Torch");
        }
        _welds.Clear();
        WeldCollisionPatches.Clear();
        Instance = null;
    }

    // ---- Create Section ----

    private void RenderCreateSection()
    {
        ConsoleUi.Section("New weld", first: true);
        if (_sourcePicker.VehicleRow("Source", _sourceId, out var picked, tip: "The vessel that moves."))
            _sourceId = picked?.Id;
        _target.Render("Target", "Target part", "The vessel it is held to.", "The source follows this part.");

        ConsoleUi.Gap();
        RenderPresetRow();
        ConsoleUi.Gap();
        RenderDataFields("gt-new", ref _pendingPosition, ref _pendingRotation, ref _pendingScale, ref _pendingLockRotation,
            ref _pendingCollisions);

        ConsoleUi.Gap();
        var source = _sourceId == null ? null : VehicleProvider.FindVehicle(_sourceId);
        bool same = source != null && ReferenceEquals(source, _target.Vehicle);
        if (ConsoleUi.Button("CREATE WELD", ConsoleUi.FullWidth, ConsoleButton.Primary, "gt-create",
                source != null && !same && _target.TopPart != null))
            InitiateWeld(source!, _target.Vehicle!, _target.TopPart!, _pendingPosition, _pendingRotation, _pendingScale,
                _pendingLockRotation, _pendingCollisions);
        if (same) ConsoleUi.Message("Source and target must be different vessels.", true);
        ConsoleUi.Message(_weldError, true);
    }

    private void RenderPresetRow()
    {
        var names = _presetManager.GetPresetNames();
        int current = _presetName == null ? -1 : Array.IndexOf(names, _presetName);
        if (_presetPicker.Row("Preset", names, current, out int index, "Select a preset...",
                tip: "Fills in the values below. Save one from a weld.")
            && _presetManager.GetPreset(names[index]) is { } preset)
        {
            _presetName = names[index];
            _pendingPosition = preset.Position;
            _pendingRotation = preset.Rotation;
            _pendingScale = preset.Scale;
            _pendingLockRotation = preset.LockRotation;
            _pendingCollisions = preset.Collisions;
        }
        if (current < 0) return;
        if (ConsoleUi.Button("DELETE PRESET", ConsoleUi.ButtonColumn(2), id: "gt-preset-delete"))
        {
            string name = names[current];
            _dialogs.AskDelete("DELETE PRESET", name, () =>
            {
                _presetManager.DeletePreset(name);
                _presetName = null;
                return null;
            });
        }
    }

    // ---- Weld Section ----

    private void RenderWeldSection(WeldEntry weld, bool first, ref WeldEntry? toRemove)
    {
        string note = weld.TargetPart != null ? $"to {weld.Target.Id} / {weld.TargetPart.Id}" : $"to {weld.Target.Id}";
        if (!ConsoleUi.Fold(weld.Source.Id, "gt-weld", defaultOpen: true, note, first)) return;

        ConsoleUi.CheckboxRow("Enabled", "gt-enabled", ref weld.WeldEnabled);
        ConsoleUi.Gap();
        float3 before = weld.Scale;
        RenderDataFields("gt-weld", ref weld.Position, ref weld.Rotation, ref weld.Scale, ref weld.LockRotation, ref weld.Collisions);
        if (!WeldScale.Equals(weld.Scale, before)) WeldEngine.ApplyVehicleScale(weld.Source, weld.Scale);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("SAVE AS PRESET...", width, id: "gt-save"))
        {
            var preset = new WeldPreset
            {
                Position = weld.Position,
                Rotation = weld.Rotation,
                Scale = weld.Scale,
                LockRotation = weld.LockRotation,
                Collisions = weld.Collisions,
            };
            _dialogs.AskName("SAVE WELD PRESET", "SAVE", _presetManager.PresetExists,
                name => _presetManager.SavePreset(name, preset) ? null : "Could not save the preset.");
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("UNWELD", width, ConsoleButton.Danger, "gt-unweld")) toRemove = weld;
    }

    // ---- Shared Data Fields ----

    private static void RenderDataFields(string id, ref float3 position, ref float3 rotation, ref float3 scale,
        ref bool lockRotation, ref bool collisions)
    {
        ConsoleUi.Drag3Row("Position", id + "-pos", ref position, 0f, 0f, 0.001f, 3, " m");
        ConsoleUi.Drag3Row("Rotation", id + "-rot", ref rotation, -180f, 180f, 0.025f, 2, " deg", names: RotationNames);
        var edited = scale;
        if (ConsoleUi.Drag3Row("Scale", id + "-scale", ref edited, WeldScale.Minimum, WeldScale.Maximum, 0.001f, 3, " x",
                "Drag from 0.05 to 20; Ctrl-click to type any other size.", clamp: false) && WeldScale.IsValid(edited))
            scale = edited;
        ConsoleUi.CheckboxRow("Lock rotation", id + "-lock", ref lockRotation, "The source turns with the target.");
        ConsoleUi.CheckboxRow("Collisions", id + "-collisions", ref collisions, "The welded source can hit vessels and scenery.");
    }

    private static readonly string[] RotationNames = { "P", "Y", "R" };

    // ---- Weld Logic (Public API) ----

    /// <summary>Creates a weld between two vehicles by their IDs.</summary>
    public (WeldEntry? Weld, string? Error) CreateWeld(
        string sourceVehicleId, string targetVehicleId,
        float3 position, float3 rotation, float3 scale, bool lockRotation,
        Part? targetPart = null, bool collisions = false)
    {
        if (!WeldScale.IsValid(scale))
            return (null, "Scale axes must each be positive and finite.");

        if (sourceVehicleId == targetVehicleId)
            return (null, "Source and target must be different vehicles.");

        var vehicles = VehicleProvider.GetAllVehicles();
        var source = vehicles.FirstOrDefault(v => v.Id == sourceVehicleId);
        if (source == null)
            return (null, $"Source vehicle '{sourceVehicleId}' not found.");

        var target = vehicles.FirstOrDefault(v => v.Id == targetVehicleId);
        if (target == null)
            return (null, $"Target vehicle '{targetVehicleId}' not found.");

        foreach (var weld in _welds)
        {
            if (weld.Source == source)
                return (null, $"Vehicle {source.Id} is already welded as a source.");
        }

        if (!VehicleScaleOwnership.TryAcquire(source, "Garry's Torch"))
            return (null, $"Restore {VehicleScaleOwnership.GetOwner(source)} scaling on {source.Id} before welding it.");

        try
        {
            // Capture even at identity: unwelding must restore this instance, not template defaults.
            WeldEngine.CaptureVehicleScale(source);
        }
        catch (Exception ex)
        {
            VehicleScaleOwnership.Release(source, "Garry's Torch");
            Console.WriteLine($"garrys-torch: Could not capture source scale: {ex}");
            return (null, $"Could not capture source scale: {ex.Message}");
        }

        var entry = new WeldEntry
        {
            Source = source,
            Target = target,
            TargetPart = targetPart,
            Position = position,
            Rotation = rotation,
            Scale = scale,
            LockRotation = lockRotation,
            Collisions = collisions,
        };
        _welds.Add(entry);

        if (!WeldScale.Equals(scale, WeldScale.Identity))
            WeldEngine.ApplyVehicleScale(source, scale);

        SortWelds();
        Console.WriteLine($"garrys-torch: Welded {source.Id} to {target.Id}");
        return (entry, null);
    }

    /// <summary>Backwards-compatible overload for callers that create a uniformly scaled weld.</summary>
    public (WeldEntry? Weld, string? Error) CreateWeld(
        string sourceVehicleId, string targetVehicleId,
        float3 position, float3 rotation, float scale, bool lockRotation,
        Part? targetPart = null, bool collisions = false) =>
        CreateWeld(sourceVehicleId, targetVehicleId, position, rotation,
            WeldScale.Uniform(scale), lockRotation, targetPart, collisions);

    /// <summary>Finds a weld by its source vehicle ID.</summary>
    public WeldEntry? FindWeld(string sourceVehicleId)
    {
        for (int i = 0; i < _welds.Count; i++)
            if (_welds[i].Source.Id == sourceVehicleId)
                return _welds[i];
        return null;
    }

    /// <summary>Modifies an existing weld. Only non-null fields are updated.</summary>
    public (WeldEntry? Weld, string? Error) ModifyWeld(
        string sourceVehicleId, float3? position, float3? rotation, float3? scale, bool? lockRotation, bool? collisions = null)
    {
        var weld = FindWeld(sourceVehicleId);
        if (weld == null)
            return (null, $"No weld found with source vehicle '{sourceVehicleId}'.");

        if (scale.HasValue && !WeldScale.IsValid(scale.Value))
            return (null, "Scale axes must each be positive and finite.");

        if (position.HasValue) weld.Position = position.Value;
        if (rotation.HasValue) weld.Rotation = rotation.Value;
        if (lockRotation.HasValue) weld.LockRotation = lockRotation.Value;
        if (collisions.HasValue) weld.Collisions = collisions.Value;

        if (scale.HasValue && !WeldScale.Equals(scale.Value, weld.Scale))
        {
            weld.Scale = scale.Value;
            WeldEngine.ApplyVehicleScale(weld.Source, weld.Scale);
        }

        return (weld, null);
    }

    /// <summary>Backwards-compatible overload for uniformly scaled partial updates.</summary>
    public (WeldEntry? Weld, string? Error) ModifyWeld(
        string sourceVehicleId, float3? position, float3? rotation, float? scale, bool? lockRotation, bool? collisions = null) =>
        ModifyWeld(sourceVehicleId, position, rotation,
            scale.HasValue ? WeldScale.Uniform(scale.Value) : null, lockRotation, collisions);

    /// <summary>Removes a weld by its source vehicle ID.</summary>
    public bool RemoveWeld(string sourceVehicleId)
    {
        var weld = FindWeld(sourceVehicleId);
        if (weld == null) return false;
        RemoveWeld(weld);
        return true;
    }

    // ---- Preset API ----

    public string[] GetPresetNames() => _presetManager.GetPresetNames();
    public WeldPreset? GetPreset(string name) => _presetManager.GetPreset(name);
    public bool PresetExists(string name) => _presetManager.PresetExists(name);
    public bool SavePreset(string name, WeldPreset preset) => _presetManager.SavePreset(name, preset);
    public bool DeletePreset(string name) => _presetManager.DeletePreset(name);

    /// <summary>Starts or queues an animated transition of a weld's position, rotation, and scale.</summary>
    public string? AnimateWeld(
        string sourceVehicleId,
        float3 targetPosition, float3 targetRotation, float3 targetScale,
        double durationSeconds, WeldEasingType easing,
        double easingPowerStart = 3.0, double easingPowerEnd = 3.0)
    {
        var weld = FindWeld(sourceVehicleId);
        if (weld == null)
            return $"No active weld found with source: {sourceVehicleId}";

        if (durationSeconds <= 0)
            return "Duration must be greater than 0";

        if (!WeldScale.IsValid(targetScale))
            return "Scale axes must each be positive and finite.";

        var animation = new WeldAnimation(
            weld.Position, weld.Rotation, weld.Scale,
            targetPosition, targetRotation, targetScale,
            durationSeconds, easing, easingPowerStart, easingPowerEnd);

        _animationManager.Enqueue(weld, animation);
        return null;
    }

    /// <summary>Backwards-compatible overload for animations targeting a uniform scale.</summary>
    public string? AnimateWeld(
        string sourceVehicleId,
        float3 targetPosition, float3 targetRotation, float targetScale,
        double durationSeconds, WeldEasingType easing,
        double easingPowerStart = 3.0, double easingPowerEnd = 3.0) =>
        AnimateWeld(sourceVehicleId, targetPosition, targetRotation,
            WeldScale.Uniform(targetScale), durationSeconds, easing,
            easingPowerStart, easingPowerEnd);

    // ---- Weld Logic (Internal) ----

    private void InitiateWeld(Vehicle source, Vehicle target, Part targetPart, float3 position, float3 rotation,
        float3 scale, bool lockRotation, bool collisions)
    {
        var (_, error) = CreateWeld(source.Id, target.Id, position, rotation, scale, lockRotation, targetPart, collisions);
        if (error != null)
        {
            _weldError = error;
            return;
        }

        _weldError = null;
        _pendingPosition = new float3(0f, 0f, 0f);
        _pendingRotation = new float3(0f, 0f, 0f);
        _pendingScale = WeldScale.Identity;
        _pendingLockRotation = true;
        _pendingCollisions = false;
    }

    private void RemoveWeld(WeldEntry entry)
    {
        _animationManager.CancelAll(entry);
        WeldEngine.RestoreVehicleScale(entry.Source);
        Console.WriteLine($"garrys-torch: Unwelded {entry.Source.Id} from {entry.Target.Id}");
        _welds.Remove(entry);
        VehicleScaleOwnership.Release(entry.Source, "Garry's Torch");
    }

    private void SortWelds()
    {
        var sorted = WeldEngine.TopologicalSort(_welds);
        _welds.Clear();
        foreach (var w in sorted)
            _welds.Add(w);
    }
}
