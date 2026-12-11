using Brutal.ImGuiApi;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using Purr2D2.Core;

namespace Purr2D2.Runtime;

// Test entry points for the harness bridge commands (AgentCommands.cs). They feed the same queues and code paths
// a player's menu, overlay and click use; nothing here runs unless the harness calls it.
internal sealed partial class SaberRuntime
{
    internal KittenEva? AgentOwner => _owner;

    /// <summary>The mod switch and the controlled kitten's blade, as the game menu and overlay set them.</summary>
    internal string? AgentEquip(bool enabled, bool saber)
    {
        if (!_ready || _disposed) return "Purr2D2 is not initialized.";
        SetEnabled(enabled);
        if (!enabled) return null;
        if (Program.ControlledVehicle is not KittenEva kitten) return "The controlled vessel is not an EVA kitten.";
        RefreshOverlayKittens();
        if (!_currentKittens.Contains(kitten)) return "The controlled kitten is not eligible for a saber yet.";
        QueueKittenSaber(kitten, saber);
        return null;
    }

    // A requested harness slice waits here, kitten-relative, until the blade the Slice button lit is fully out.
    private (double3 FromOffsetCci, double3 DirectionCci, double Until)? _agentSlice;
    private string _agentSliceState = "";

    /// <summary>
    /// A player's assisted slice without a mouse: enter selection like the overlay's Slice button (which lights the
    /// blade), then, once the lit blade has a slice reach, hand a pick ray to the same CutPicked request a click makes.
    /// The ray is kept relative to the kitten (CCI axes) and turned into the click's ego ray on the frame it is used.
    /// </summary>
    internal string? AgentSlice(double3 fromOffsetCci, double3 directionCci)
    {
        if (!_enabled) return "Purr2D2 is not enabled; call purr2d2.equip first.";
        if (Program.ControlledVehicle is not KittenEva kitten || !ReferenceEquals(kitten, _owner))
            return "The controlled kitten does not hold the saber yet.";
        if (!SaberHeldForActions) return "The saber is not in the kitten's hand.";
        if (SliceWorkActive || ClutterSliceWorkActive || _slicer.Busy || _agentSlice != null) return "A previous slice is still running.";
        if (_commands.Count > 14) return "The slice request queue is full.";
        if (!_selectingSlice) _commands.Enqueue(new(kitten, Command.SelectSlice));
        _agentSlice = (fromOffsetCci, directionCci, _playerTime + 5);
        _agentSliceState = "waiting for the lit blade";
        return null;
    }

    // Called before the frame's requests are drained, so the click lands in the same place a mouse click's would.
    private void PumpAgentSlice()
    {
        if (_agentSlice is not { } request) return;
        if (_owner == null || !ReferenceEquals(Program.ControlledVehicle, _owner) || _playerTime > request.Until)
        { _agentSlice = null; _agentSliceState = "abandoned: the kitten changed or the blade never reached slice reach"; return; }
        // A player clicks once the blade is out: slice reach grows with the visible blade while it extends.
        if (!_selectingSlice || _blade.Deployment < .999f || !TrySliceReach(out _, out _, out _)
            || Program.GetMainCamera() is not { } camera) return;
        var toEgo = _owner.Parent.GetCce2Cci().Inverse();
        var origin = camera.GetPositionEgo(_owner) + request.FromOffsetCci.Transform(toEgo);
        _commands.Enqueue(new(_owner, Command.CutPicked, PickRay: new Ray(origin, request.DirectionCci.Transform(toEgo))));
        _selectingSlice = false;
        _agentSlice = null;
        _agentSliceState = "clicked";
    }

    /// <summary>
    /// The settings window (shown or hidden as Mods > purr2d2 > Settings does, on one of its rail sections) and the
    /// kitten saber window for the controlled kitten (as clicking its row in the kitten list does).
    /// </summary>
    internal string? AgentWindows(bool settings, string? section, bool kittenSaber)
    {
        if (!_enabled) return "Purr2D2 is not enabled; call purr2d2.equip first.";
        if (settings != _windowVisible) ToggleSettingsWindow();
        if (section != null)
        {
            int index = Array.FindIndex(SettingsTabLabels, label => label.Equals(section, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return $"Unknown section '{section}'; one of {string.Join(", ", SettingsTabLabels)}.";
            _settingsTab = index;
        }
        if (!kittenSaber) { DismissKittenColorPicker(); return null; }
        if (!KittenListVisible) return "The kitten list is hidden (Mods > purr2d2 > Kitten List).";
        RefreshOverlayKittens();
        if (Program.ControlledVehicle is not KittenEva kitten || !_currentKittens.Contains(kitten))
            return "The controlled vessel is not a listed EVA kitten.";
        var viewport = ImGui.GetMainViewport();
        _kittenColorPickerOwner = kitten;
        _kittenColorPickerAnchor = viewport.WorkPos + new float2(viewport.WorkSize.X * .97f, viewport.WorkSize.Y * .08f);
        _kittenColorPickerRequested = true;
        return null;
    }

    internal JsonObject AgentWindowState() => new()
    {
        ["settings"] = _windowVisible,
        ["section"] = SettingsTabLabels[_settingsTab],
        ["settingsDrawn"] = _settingsWindowBoundsAvailable,
        ["settingsRect"] = _settingsWindowBoundsAvailable ? Rect(_settingsWindowMin, _settingsWindowMax) : null,
        // The kitten saber window closes whenever the game loses focus, as it does for a player.
        ["focused"] = HudApplicationHasFocus,
        ["kittenSaber"] = _kittenColorPickerOpen || _kittenColorPickerRequested,
        ["kittenSaberOwner"] = _kittenColorPickerOwner?.Id,
        ["kittenSaberDrawn"] = _kittenColorPickerBoundsAvailable,
        ["kittenSaberRect"] = _kittenColorPickerBoundsAvailable ? Rect(_kittenColorPickerMin, _kittenColorPickerMax) : null,
    };

    private static JsonArray Rect(float2 min, float2 max) =>
        [Math.Round(min.X), Math.Round(min.Y), Math.Round(max.X - min.X), Math.Round(max.Y - min.Y)];

    internal JsonObject AgentRuntimeState()
    {
        bool reach = TrySliceReach(out _, out double sliceReach, out string reachReason);
        return new JsonObject
        {
            ["ready"] = _ready,
            ["enabled"] = _enabled,
            ["fault"] = _fault,
            ["owner"] = _owner?.Id,
            ["bladeEquipped"] = _blade.Equipped,
            ["bladeLit"] = _blade.TargetOn,
            ["bladeDeployment"] = Math.Round(_blade.Deployment, 3),
            ["held"] = SaberHeldForActions,
            ["sliceReach"] = reach ? Math.Round(sliceReach, 3) : 0,
            ["sliceReachReason"] = reachReason,
            ["selecting"] = _selectingSlice,
            ["sliceStatus"] = _sliceStatus,
            ["sliceError"] = _sliceError ?? _slicer.Error,
            ["sliceActive"] = SliceWorkActive,
            ["clutterSliceActive"] = ClutterSliceWorkActive,
            ["slicerBusy"] = _slicer.Busy,
            ["pendingCommands"] = _commands.Count,
            ["agentSlice"] = _agentSliceState,
            ["windows"] = AgentWindowState(),
            ["settings"] = new JsonObject
            {
                ["sliceReachMultiplier"] = _settings.SliceReachMultiplier,
                ["sliceExecutionMode"] = _settings.SliceExecutionMode,
                ["sliceClutterReachExtension"] = _settings.SliceClutterReachExtension,
                ["sliceAutoGrow"] = _settings.SliceAutoGrow,
                ["sliceVertexArenaMiB"] = _settings.SliceVertexArenaMiB,
                ["sliceIndexArenaMiB"] = _settings.SliceIndexArenaMiB,
                ["extendedEnvironmentLighting"] = _settings.ExtendedEnvironmentLighting,
            },
        };
    }
}
