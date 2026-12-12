using System;
using System.Collections.Generic;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.ZippoLib;

public sealed partial class ZippoSubmod : ISubmod
{
    public static ZippoSubmod? Instance { get; private set; }

    public string Name => "Zippo - Lights!";
    public string Tooltip => "Controls light appearance, queued transitions, and repeating Disco party-light cycles.";

    private List<Vehicle> _vehicles = new();
    private int _vehicleComboIdx;

    private List<Part> _lightParts = new();
    private int _lightPartComboIdx;

    private float _intensity = 1.0f;
    private float _savedIntensity = 1.0f;
    private bool _lightEnabled = true;
    // 0 = Default, 1..4 = named presets (offset -1 into LightController.ColorPresetNames), 5 = (Custom)
    private int _colorComboIdx;
    private bool _colorIsCustom;
    private float4 _currentColor = new(1.0f, 1.0f, 1.0f, 1.0f);
    private readonly Dictionary<Part, float3> _originalColors = new(ReferenceEqualityComparer.Instance);
    private readonly LightAnimationManager _animationManager = new();

    // ── Animation UI state ────────────────────────────────────────────────────
    private float4 _animStartColor4 = new(1f, 1f, 1f, 1f);
    private float4 _animEndColor4 = new(1f, 1f, 1f, 1f);
    private float _animStartIntensity = 1.0f;
    private float _animEndIntensity = 1.0f;
    private float _animDuration = 2.0f;
    private int _animEasingIdx = 3; // EaseInOut
    private float _animPowerStart = 3.0f;
    private float _animPowerEnd = 3.0f;
    private string _animStartXkcdName = "";
    private string _animEndXkcdName = "";
    private string? _animQueueError;

    public void Initialize() { Instance = this; }
    public void Update(double dt)
    {
        _animationManager.Update(dt, ResolvePartByKey);
        UpdateDisco(dt);
    }

    private static readonly string[] EasingNames = { "Linear", "Ease in", "Ease out", "Ease in and out" };
    private readonly ConsoleFilterCombo _vehiclePicker = new("zippo-vessel");
    private readonly ConsoleFilterCombo _lightPicker = new("zippo-light");
    private readonly ConsoleFilterCombo _startColorPicker = new("zippo-fade-from-name");
    private readonly ConsoleFilterCombo _endColorPicker = new("zippo-fade-to-name");

    public void RenderContent()
    {
        RefreshVehicles();

        ConsoleUi.Section("Light", first: true);
        if (_vehiclePicker.Row("Vessel", _vehicles, static v => v.Id, _vehicleComboIdx - 1, out int vehicle, none: "None"))
        {
            _vehicleComboIdx = vehicle + 1;
            ClearLightParts();
            if (SelectedVehicle is { } v) RebuildLightParts(v);
        }
        if (_vehicleComboIdx > 0 && _lightPicker.Row("Light", _lightParts, static p => p.DisplayName ?? p.Id, _lightPartComboIdx - 1, out int light, none: "None"))
        {
            _lightPartComboIdx = light + 1;
            if (SelectedLightPart is { } p) OnPartSelected(p);
            else { _lightEnabled = true; _intensity = 1.0f; }
        }

        var selectedPart = SelectedLightPart;
        if (selectedPart == null) ConsoleUi.Hint(_vehicleComboIdx > 0 && _lightParts.Count == 0 ? "This vessel has no lights." : "Pick a light to change it.");
        else
        {
            RenderLightControls(selectedPart);
            RenderFade(selectedPart);
        }
        RenderDisco(SelectedVehicle, selectedPart);

        if (_vehicleComboIdx > 0 && ConsoleUi.Fold("Debug", "zippo-debug")
            && ConsoleUi.Button("WRITE PARTS TO THE LOG", ConsoleUi.ButtonColumn(2), id: "zippo-dump") && SelectedVehicle is { } dumped)
        {
            Console.WriteLine("unscience/zippo: === debug dump (parts with Components > 0) ===");
            var parts = dumped.Parts.Parts;
            for (int i = 0; i < parts.Length; i++)
                LightController.DumpPartsWithComponents(parts[i]);
        }
    }

    private void RenderLightControls(Part selectedPart)
    {
        ConsoleUi.Gap();
        ImGui.BeginDisabled(_animationManager.IsAnimating(PartKey(selectedPart)));
        if (ConsoleUi.CheckboxRow("On", "zippo-on", ref _lightEnabled))
        {
            StopDisco(selectedPart);
            var ls = selectedPart.LightSwitch ?? selectedPart.FullPart.LightSwitch;
            if (ls != null)
                ls.LightIsActive = _lightEnabled;
            else
                LightController.ApplyIntensity(selectedPart, _lightEnabled ? _savedIntensity : 0f);
        }
        if (ConsoleUi.PercentRow("Intensity", "zippo-intensity", ref _intensity))
        {
            StopDisco(selectedPart);
            _savedIntensity = _intensity;
            LightController.ApplyIntensity(selectedPart, _intensity);
        }

        var color3 = new float3(_currentColor.X, _currentColor.Y, _currentColor.Z);
        if (ConsoleUi.ColorRow("Colour", "zippo-colour", ref color3))
        {
            StopDisco(selectedPart);
            _currentColor = new float4(color3.X, color3.Y, color3.Z, _currentColor.W);
            LightController.ApplyColor(selectedPart, color3);
            _colorIsCustom = true;
            _colorComboIdx = LightController.ColorPresetNames.Length + 1; // "Custom"
        }
        if (ConsoleUi.ComboRow("Colour preset", "zippo-colour-preset", BuildColorComboItems(), ref _colorComboIdx))
        {
            StopDisco(selectedPart);
            if (_colorComboIdx == 0)
            {
                // Restore original color
                if (_originalColors.TryGetValue(selectedPart, out var orig))
                {
                    _currentColor = new float4(orig.X, orig.Y, orig.Z, 1.0f);
                    LightController.ApplyColor(selectedPart, orig);
                }
                _colorIsCustom = false;
            }
            else if (_colorComboIdx >= 1 && _colorComboIdx <= LightController.ColorPresetNames.Length)
            {
                var presetColor = LightController.GetPresetColor(_colorComboIdx - 1);
                _currentColor = new float4(presetColor.X, presetColor.Y, presetColor.Z, 1.0f);
                LightController.ApplyColor(selectedPart, presetColor);
                _colorIsCustom = false;
            }
            // Selecting "Custom" keeps the current color as it is.
        }
        ImGui.EndDisabled();
    }

    private void RenderFade(Part selectedPart)
    {
        string selectedPartKey = PartKey(selectedPart);
        var active = _animationManager.GetActiveAnimation(selectedPartKey);
        int queueCount = _animationManager.GetQueueCount(selectedPartKey);
        if (!ConsoleUi.Fold("Fade", "zippo-fade", defaultOpen: true,
                note: active != null ? "playing" : queueCount > 0 ? $"{queueCount} queued" : "")) return;

        _startColorPicker.ColorRow("From colour", "zippo-fade-from", ref _animStartColor4, ref _animStartXkcdName);
        ConsoleUi.PercentRow("From intensity", "zippo-fade-from-intensity", ref _animStartIntensity);
        _endColorPicker.ColorRow("To colour", "zippo-fade-to", ref _animEndColor4, ref _animEndXkcdName);
        ConsoleUi.PercentRow("To intensity", "zippo-fade-to-intensity", ref _animEndIntensity);
        ConsoleUi.DragRow("Duration", "zippo-fade-duration", ref _animDuration, 0.1f, 60f, 0.1f, 1, " s");
        ConsoleUi.ComboRow("Easing", "zippo-fade-easing", EasingNames, ref _animEasingIdx);
        if (_animEasingIdx is 1 or 3) ConsoleUi.DragRow("Start softness", "zippo-fade-power-start", ref _animPowerStart, 1f, 6f, 0.1f, 1);
        if (_animEasingIdx is 2 or 3) ConsoleUi.DragRow("End softness", "zippo-fade-power-end", ref _animPowerEnd, 1f, 6f, 0.1f, 1);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("CLEAR QUEUE", width, id: "zippo-fade-clear", enabled: active != null || queueCount > 0))
            _animationManager.CancelAll(selectedPartKey);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("ADD TO QUEUE", width, ConsoleButton.Primary, "zippo-fade-add"))
        {
            StopDisco(selectedPart);
            _animQueueError = null;
            var startColor = new float3(_animStartColor4.X, _animStartColor4.Y, _animStartColor4.Z);
            var endColor = new float3(_animEndColor4.X, _animEndColor4.Y, _animEndColor4.Z);
            var anim = new LightAnimation(
                startColor, endColor,
                _animStartIntensity, _animEndIntensity,
                Math.Max(0.1, _animDuration), (EasingType)_animEasingIdx,
                _animPowerStart, _animPowerEnd);
            if (!_animationManager.Enqueue(selectedPartKey, anim))
                _animQueueError = $"The queue is full ({LightAnimationManager.MaxQueueDepth}).";
        }
        ConsoleUi.Message(_animQueueError, true);
        if (active != null)
        {
            ConsoleUi.Gap();
            ConsoleUi.Progress(active.ElapsedSeconds / active.DurationSeconds,
                $"{ConsoleUi.Number(active.ElapsedSeconds, 1)} / {ConsoleUi.Number(active.DurationSeconds, 1, " s")}");
        }
    }

    /// <summary>Builds the color preset combo items, appending "Custom" only when a custom color is active.</summary>
    private string[] BuildColorComboItems()
    {
        var presets = LightController.ColorPresetNames;
        int count = 1 + presets.Length + (_colorIsCustom ? 1 : 0);
        var items = new string[count];
        items[0] = "Default";
        for (int i = 0; i < presets.Length; i++)
            items[i + 1] = presets[i];
        if (_colorIsCustom)
            items[count - 1] = "Custom";
        return items;
    }

    // ── Public API for RPC use ────────────────────────────────────────────────

    /// <summary>Returns light part info for all light parts on a vehicle, or null if vehicle not found.</summary>
    public List<LightPartInfo>? GetLightPartInfos(string vehicleId)
    {
        var vehicle = VehicleProvider.GetAllVehicles().Find(v => v.Id == vehicleId);
        if (vehicle == null) return null;

        var parts = LightController.GetLightParts(vehicle);
        var result = new List<LightPartInfo>(parts.Count);
        foreach (var part in parts)
        {
            var ls = part.LightSwitch ?? part.FullPart?.LightSwitch;
            bool isEnabled = ls == null || ls.LightIsActive;
            result.Add(new LightPartInfo(
                part.Id,
                part.DisplayName ?? part.Id,
                LightController.ReadIntensity(part.Template),
                LightController.ReadColor(part.Template),
                isEnabled,
                _animationManager.IsAnimating(PartKey(part)),
                _animationManager.GetQueueCount(PartKey(part))));
        }
        return result;
    }

    /// <summary>Sets color and/or intensity on a specific light part. Returns error message or null on success.</summary>
    public string? SetLightState(string vehicleId, string partId, float3? color, float? intensity, bool? enabled)
    {
        var part = ResolvePartInVehicle(vehicleId, partId);
        if (part == null) return $"Part '{partId}' not found on vehicle '{vehicleId}'.";

        StopDisco(part);
        if (color.HasValue) LightController.ApplyColor(part, color.Value);
        if (intensity.HasValue) LightController.ApplyIntensity(part, intensity.Value);
        if (enabled.HasValue)
        {
            var ls = part.LightSwitch ?? part.FullPart?.LightSwitch;
            if (ls != null)
                ls.LightIsActive = enabled.Value;
            else if (!enabled.Value)
                LightController.ApplyIntensity(part, 0f);
        }
        return null;
    }

    /// <summary>Queues a light animation on a specific part. Returns error message or null on success.</summary>
    public string? QueueAnimation(string vehicleId, string partId, LightAnimation animation)
    {
        var part = ResolvePartInVehicle(vehicleId, partId);
        if (part == null) return $"Part '{partId}' not found on vehicle '{vehicleId}'.";

        StopDisco(part);
        if (!_animationManager.Enqueue(PartKey(part), animation))
            return $"Animation queue is full for part '{partId}' (max {LightAnimationManager.MaxQueueDepth}).";
        return null;
    }

    /// <summary>Clears the animation queue for a specific part. Returns error message or null on success.</summary>
    public string? ClearAnimationQueue(string vehicleId, string partId)
    {
        // No error if part doesn't exist — clear is idempotent.
        var part = ResolvePartInVehicle(vehicleId, partId);
        if (part != null) _animationManager.CancelAll(PartKey(part));
        return null;
    }

    /// <summary>Returns true if a part has an active animation.</summary>
    public bool IsAnimating(string partId)
    {
        foreach (var vehicle in VehicleProvider.GetAllVehicles(includeDebris: true))
        {
            foreach (var part in LightController.GetLightParts(vehicle))
            {
                if ((part.Id == partId || PartKey(part) == partId)
                    && _animationManager.IsAnimating(PartKey(part)))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private Part? ResolvePartByKey(string partKey)
    {
        var vehicles = VehicleProvider.GetAllVehicles(includeDebris: true);
        foreach (var v in vehicles)
        {
            var parts = LightController.GetLightParts(v);
            foreach (var p in parts)
                if (PartKey(p) == partKey) return p;
        }
        return null;
    }

    private static string PartKey(Part part) => $"part-instance:{part.InstanceId}";

    private Part? ResolvePartInVehicle(string vehicleId, string partId)
    {
        var vehicle = VehicleProvider.GetAllVehicles().Find(v => v.Id == vehicleId);
        if (vehicle == null) return null;
        return LightController.GetLightParts(vehicle).Find(p => p.Id == partId);
    }

    public void Dispose()
    {
        StopAllDisco();
        _animationManager.Clear();
        Instance = null;
    }

    private Vehicle? SelectedVehicle =>
        _vehicleComboIdx > 0 && (_vehicleComboIdx - 1) < _vehicles.Count
            ? _vehicles[_vehicleComboIdx - 1] : null;

    private Part? SelectedLightPart =>
        _lightPartComboIdx > 0 && (_lightPartComboIdx - 1) < _lightParts.Count
            ? _lightParts[_lightPartComboIdx - 1] : null;

    private void RefreshVehicles()
    {
        var list = VehicleProvider.GetAllVehicles();
        _vehicles.Clear();
        _vehicles.AddRange(list);

        if (_vehicleComboIdx > _vehicles.Count)
        {
            _vehicleComboIdx = 0;
            ClearLightParts();
        }
    }

    private void ClearLightParts()
    {
        _lightParts.Clear();
        _lightPartComboIdx = 0;
    }

    private void RebuildLightParts(Vehicle vehicle)
    {
        _lightParts = LightController.GetLightParts(vehicle);
        _lightPartComboIdx = 0;
    }

    private void OnPartSelected(Part part)
    {
        _intensity = Math.Clamp(LightController.ReadIntensity(part.Template), 0f, 1f);
        _savedIntensity = _intensity;
        var ls = part.LightSwitch ?? part.FullPart.LightSwitch;
        _lightEnabled = ls == null || ls.LightIsActive;

        // First-time discovery: save the original color for this part
        if (!_originalColors.ContainsKey(part))
            _originalColors[part] = LightController.ReadColor(part.Template);

        // Default to the "Default" preset (original color)
        _colorIsCustom = false;
        _colorComboIdx = 0;
        var orig = _originalColors[part];
        _currentColor = new float4(orig.X, orig.Y, orig.Z, 1.0f);

        // Seed animation start values from current part state
        _animStartColor4 = _currentColor;
        _animStartIntensity = _intensity;
        _animStartXkcdName = "";
        _animQueueError = null;
    }
}
