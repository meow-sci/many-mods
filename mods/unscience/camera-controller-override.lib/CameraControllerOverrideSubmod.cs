using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using MeowSci.KsaAbstractions;
using MeowSci.CameraControllerOverrideLib.Animation;
using MeowSci.CameraControllerOverrideLib.Animation.Animations;
using MeowSci.CameraControllerOverrideLib.UI;
using MeowSci.Ui;

namespace MeowSci.CameraControllerOverrideLib;

public partial class CameraControllerOverrideSubmod : ISubmod
{
    public string Name => "Camera Animations";
    public string Tooltip => "Animates the flight camera with zoom, orbit, shake, and spiral sequences.";

    private readonly KeyframeSequencePlayer _sequencePlayer = new();
    public KeyframeSequencePlayer SequencePlayer => _sequencePlayer;

    /// <summary>
    /// Static accessor for RPC integration. Set when the submod initializes, cleared on dispose.
    /// </summary>
    public static CameraControllerOverrideSubmod? Instance { get; private set; }

    // Zoom Out configuration
    private float _zoomOutSpeed = 25.0f;
    private float _zoomOutDuration = 5.0f;
    private int _zoomOutEasing = (int)EasingType.EaseOut;
    private float _zoomOutEasingPowerStart = 3.0f;
    private float _zoomOutEasingPowerEnd = 3.0f;

    // Zoom In configuration
    private float _zoomInSpeed = 25.0f;
    private float _zoomInDuration = 5.0f;
    private int _zoomInEasing = (int)EasingType.EaseOut;
    private float _zoomInEasingPowerStart = 3.0f;
    private float _zoomInEasingPowerEnd = 3.0f;

    // Zoom In To Offset configuration
    private float _zoomInOffsetSpeed = 25.0f;
    private float _zoomInOffsetDuration = 5.0f;
    private int _zoomInOffsetEasing = (int)EasingType.EaseOut;
    private float _zoomInOffsetEasingPowerStart = 3.0f;
    private float _zoomInOffsetEasingPowerEnd = 3.0f;
    private float _zoomInOffsetX = 0.0f;   // meters
    private float _zoomInOffsetY = 0.5f;   // meters (default: slightly above center)
    private float _zoomInOffsetZ = 0.0f;   // meters

    // Spiral Zoom In configuration
    private float _spiralZoomInSpeed = 25.0f;
    private float _spiralZoomInDuration = 5.0f;
    private int _spiralZoomInEasing = (int)EasingType.EaseOut;
    private float _spiralZoomInEasingPowerStart = 3.0f;
    private float _spiralZoomInEasingPowerEnd = 3.0f;
    private float _spiralZoomInDegrees = 360.0f;

    // Orbit configuration
    private float _orbitDegrees = 360.0f;
    private float _orbitDuration = 5.0f;
    private int _orbitEasing = (int)EasingType.EaseOut;
    private float _orbitEasingPowerStart = 3.0f;
    private float _orbitEasingPowerEnd = 3.0f;

    // Loopy Orbit configuration
    private float _loopyOrbitDegrees = 720.0f;
    private float _loopyLoopInterval = 90.0f;
    private float _loopyAmplitude = 50.0f;
    private float _loopyDuration = 8.0f;
    private int _loopyEasing = (int)EasingType.EaseOut;
    private float _loopyEasingPowerStart = 3.0f;
    private float _loopyEasingPowerEnd = 3.0f;

    // Shake configuration
    private float _shakeDuration = 2.0f;
    private int _shakeCount = 4;
    private float _shakeAmplitude = 5.0f;  // degrees
    private float _shakeSpeed = 1.0f;       // speed modifier
    private int _shakeEasing = (int)EasingType.EaseInOut;
    private float _shakeEasingPowerStart = 3.0f;
    private float _shakeEasingPowerEnd = 3.0f;

    // Spiral Zoom Out configuration
    private float _spiralZoomOutSpeed = 25.0f;
    private float _spiralZoomOutDuration = 5.0f;
    private int _spiralZoomOutEasing = (int)EasingType.EaseOut;
    private float _spiralZoomOutEasingPowerStart = 3.0f;
    private float _spiralZoomOutEasingPowerEnd = 3.0f;
    private float _spiralZoomOutDegrees = 360.0f;

    // Pan configuration
    private float _panOffsetX = 0.0f;
    private float _panOffsetY = 0.0f;
    private float _panOffsetZ = 0.0f;
    private float _panDuration = 5.0f;
    private int _panEasing = (int)EasingType.EaseInOut;
    private float _panEasingPowerStart = 3.0f;
    private float _panEasingPowerEnd = 3.0f;

    // Rotate configuration
    private float _rotateYaw = 0.0f;
    private float _rotatePitch = 0.0f;
    private float _rotateDuration = 3.0f;
    private int _rotateEasing = (int)EasingType.EaseInOut;
    private float _rotateEasingPowerStart = 3.0f;
    private float _rotateEasingPowerEnd = 3.0f;

    // Animation group mode
    private bool _groupMode;
    private readonly List<IKeyframeAnimation> _pendingGroupAnimations = new();

    private static readonly string[] MoveNames =
    {
        "Zoom out", "Zoom in", "Zoom in to offset", "Spiral zoom out", "Spiral zoom in",
        "Orbit", "Loopy orbit", "Pan", "Rotate", "Shake",
    };
    private static readonly string[] Tabs = new string[2];
    private readonly ConsoleFilterCombo _movePicker = new("cco-move");
    private int _move;
    private int _tab;

    public void Initialize()
    {
        Instance = this;
        Console.WriteLine("camera-controller-override.lib: CameraControllerOverrideSubmod initialized");
    }

    public void Update(double dt) { }

    private void AddAnimation(IKeyframeAnimation animation)
    {
        if (_groupMode)
            _pendingGroupAnimations.Add(animation);
        else
            _sequencePlayer.AddKeyframe(animation);
    }

    public void Dispose()
    {
        Console.WriteLine("camera-controller-override.lib: CameraControllerOverrideSubmod disposed");
        Instance = null;
    }

    public void RenderContent()
    {
        Tabs[0] = "MOVES";
        Tabs[1] = _sequencePlayer.Keyframes.Count > 0 ? $"SEQUENCE ({_sequencePlayer.Keyframes.Count})" : "SEQUENCE";
        ConsoleUi.Tabs("cco-tabs", Tabs, ref _tab);
        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (_tab == 1)
        {
            KeyframeSequencePanel.Render(_sequencePlayer);
            return;
        }
        RenderMove();
        RenderGroup();
        ConsoleUi.Gap();
        ConsoleUi.Gap();
        KeyframeSequencePanel.RenderPlayback(_sequencePlayer);
    }

    /// <summary>One camera move: which, its settings, and the button that puts it in the sequence (or the open group).</summary>
    private void RenderMove()
    {
        ConsoleUi.Section("Move", first: true);
        if (_movePicker.Row("Move", MoveNames, _move, out int picked)) _move = picked;
        ConsoleUi.Gap();
        ImGui.PushID(_move);
        Func<IKeyframeAnimation> create = MoveSettings();
        ImGui.PopID();
        ConsoleUi.Gap();
        if (ConsoleUi.Button(_groupMode ? "ADD TO GROUP" : "ADD TO SEQUENCE", ConsoleUi.FullWidth, ConsoleButton.Primary, "cco-add"))
            AddAnimation(create());
    }

    private Func<IKeyframeAnimation> MoveSettings()
    {
        switch (_move)
        {
            case 0:
                ZoomRows(ref _zoomOutSpeed, ref _zoomOutDuration);
                EasingRows(ref _zoomOutEasing, ref _zoomOutEasingPowerStart, ref _zoomOutEasingPowerEnd);
                return () => new ZoomOutAnimation(
                    speedMetersPerSecond: _zoomOutSpeed,
                    durationSeconds: _zoomOutDuration,
                    easing: (EasingType)_zoomOutEasing,
                    easingPowerStart: _zoomOutEasingPowerStart,
                    easingPowerEnd: _zoomOutEasingPowerEnd);
            case 1:
                ZoomRows(ref _zoomInSpeed, ref _zoomInDuration);
                EasingRows(ref _zoomInEasing, ref _zoomInEasingPowerStart, ref _zoomInEasingPowerEnd);
                return () => new ZoomInAnimation(
                    speedMetersPerSecond: _zoomInSpeed,
                    durationSeconds: _zoomInDuration,
                    easing: (EasingType)_zoomInEasing,
                    easingPowerStart: _zoomInEasingPowerStart,
                    easingPowerEnd: _zoomInEasingPowerEnd);
            case 2:
                ZoomRows(ref _zoomInOffsetSpeed, ref _zoomInOffsetDuration);
                ConsoleUi.Drag3Row("Offset", "cco-offset", ref _zoomInOffsetX, ref _zoomInOffsetY, ref _zoomInOffsetZ, -20f, 20f, 0.1f, 1, " m",
                    "The point beside the vessel it zooms to.");
                EasingRows(ref _zoomInOffsetEasing, ref _zoomInOffsetEasingPowerStart, ref _zoomInOffsetEasingPowerEnd);
                return () => new ZoomInToOffsetAnimation(
                    speedMetersPerSecond: _zoomInOffsetSpeed,
                    durationSeconds: _zoomInOffsetDuration,
                    easing: (EasingType)_zoomInOffsetEasing,
                    offsetX: _zoomInOffsetX,
                    offsetY: _zoomInOffsetY,
                    offsetZ: _zoomInOffsetZ,
                    easingPowerStart: _zoomInOffsetEasingPowerStart,
                    easingPowerEnd: _zoomInOffsetEasingPowerEnd);
            case 3:
                ZoomRows(ref _spiralZoomOutSpeed, ref _spiralZoomOutDuration);
                ConsoleUi.DragRow("Turn", "cco-turn", ref _spiralZoomOutDegrees, -1080f, 1080f, 1f, 0, " deg");
                EasingRows(ref _spiralZoomOutEasing, ref _spiralZoomOutEasingPowerStart, ref _spiralZoomOutEasingPowerEnd);
                return () => new SpiralZoomOutAnimation(
                    speedMetersPerSecond: _spiralZoomOutSpeed,
                    durationSeconds: _spiralZoomOutDuration,
                    easing: (EasingType)_spiralZoomOutEasing,
                    spiralDegrees: _spiralZoomOutDegrees,
                    easingPowerStart: _spiralZoomOutEasingPowerStart,
                    easingPowerEnd: _spiralZoomOutEasingPowerEnd);
            case 4:
                ZoomRows(ref _spiralZoomInSpeed, ref _spiralZoomInDuration);
                ConsoleUi.DragRow("Turn", "cco-turn", ref _spiralZoomInDegrees, -1080f, 1080f, 1f, 0, " deg");
                EasingRows(ref _spiralZoomInEasing, ref _spiralZoomInEasingPowerStart, ref _spiralZoomInEasingPowerEnd);
                return () => new SpiralZoomInAnimation(
                    speedMetersPerSecond: _spiralZoomInSpeed,
                    durationSeconds: _spiralZoomInDuration,
                    easing: (EasingType)_spiralZoomInEasing,
                    spiralDegrees: _spiralZoomInDegrees,
                    easingPowerStart: _spiralZoomInEasingPowerStart,
                    easingPowerEnd: _spiralZoomInEasingPowerEnd);
            case 5:
                ConsoleUi.DragRow("Turn", "cco-turn", ref _orbitDegrees, 90f, 1080f, 1f, 0, " deg");
                DurationRow(ref _orbitDuration);
                EasingRows(ref _orbitEasing, ref _orbitEasingPowerStart, ref _orbitEasingPowerEnd);
                return () => new OrbitAnimation(
                    degrees: _orbitDegrees,
                    durationSeconds: _orbitDuration,
                    easing: (EasingType)_orbitEasing,
                    easingPowerStart: _orbitEasingPowerStart,
                    easingPowerEnd: _orbitEasingPowerEnd);
            case 6:
                ConsoleUi.DragRow("Turn", "cco-turn", ref _loopyOrbitDegrees, 90f, 1080f, 1f, 0, " deg");
                ConsoleUi.DragRow("Loop every", "cco-loop", ref _loopyLoopInterval, 10f, 180f, 1f, 0, " deg");
                ConsoleUi.DragRow("Loop size", "cco-amplitude", ref _loopyAmplitude, 10f, 200f, 1f, 0, " m");
                DurationRow(ref _loopyDuration);
                EasingRows(ref _loopyEasing, ref _loopyEasingPowerStart, ref _loopyEasingPowerEnd);
                return () => new LoopyOrbitAnimation(
                    degrees: _loopyOrbitDegrees,
                    loopIntervalDegrees: _loopyLoopInterval,
                    amplitudeMeters: _loopyAmplitude,
                    durationSeconds: _loopyDuration,
                    easing: (EasingType)_loopyEasing,
                    easingPowerStart: _loopyEasingPowerStart,
                    easingPowerEnd: _loopyEasingPowerEnd);
            case 7:
                ConsoleUi.Drag3Row("Offset", "cco-offset", ref _panOffsetX, ref _panOffsetY, ref _panOffsetZ, -500f, 500f, 0.5f, 1, " m");
                DurationRow(ref _panDuration);
                EasingRows(ref _panEasing, ref _panEasingPowerStart, ref _panEasingPowerEnd);
                return () => new PanAnimation(
                    offsetX: _panOffsetX,
                    offsetY: _panOffsetY,
                    offsetZ: _panOffsetZ,
                    durationSeconds: _panDuration,
                    easing: (EasingType)_panEasing,
                    easingPowerStart: _panEasingPowerStart,
                    easingPowerEnd: _panEasingPowerEnd);
            case 8:
                ConsoleUi.DragRow("Yaw", "cco-yaw", ref _rotateYaw, -360f, 360f, 1f, 0, " deg");
                ConsoleUi.DragRow("Pitch", "cco-pitch", ref _rotatePitch, -90f, 90f, 1f, 0, " deg");
                DurationRow(ref _rotateDuration);
                EasingRows(ref _rotateEasing, ref _rotateEasingPowerStart, ref _rotateEasingPowerEnd);
                return () => new RotateAnimation(
                    yawDegrees: _rotateYaw,
                    pitchDegrees: _rotatePitch,
                    durationSeconds: _rotateDuration,
                    easing: (EasingType)_rotateEasing,
                    easingPowerStart: _rotateEasingPowerStart,
                    easingPowerEnd: _rotateEasingPowerEnd);
            default:
                ConsoleUi.DragIntRow("Shakes", "cco-count", ref _shakeCount, 1, 20, 0.1f);
                ConsoleUi.DragRow("Strength", "cco-amplitude", ref _shakeAmplitude, 1f, 45f, 0.1f, 1, " deg");
                ConsoleUi.DragRow("Speed", "cco-speed", ref _shakeSpeed, 0.5f, 3f, 0.05f, 2, " x");
                DurationRow(ref _shakeDuration, 10f);
                EasingRows(ref _shakeEasing, ref _shakeEasingPowerStart, ref _shakeEasingPowerEnd);
                return () => new ShakeAnimation(
                    durationSeconds: _shakeDuration,
                    shakeCount: _shakeCount,
                    amplitudeDegrees: _shakeAmplitude,
                    shakeSpeed: _shakeSpeed,
                    easing: (EasingType)_shakeEasing,
                    easingPowerStart: _shakeEasingPowerStart,
                    easingPowerEnd: _shakeEasingPowerEnd);
        }
    }

    private static void ZoomRows(ref float speed, ref float duration)
    {
        ConsoleUi.DragRow("Speed", "cco-speed", ref speed, 1f, 250f, 1f, 0, " m/s");
        DurationRow(ref duration);
    }

    private static void DurationRow(ref float duration, float max = 30f) =>
        ConsoleUi.DragRow("Duration", "cco-duration", ref duration, 1f, max, 0.1f, 1, " s");

    private static void EasingRows(ref int easing, ref float powerStart, ref float powerEnd) =>
        KeyframeSequencePanel.EasingRows("cco-easing", ref easing, ref powerStart, ref powerEnd);

    /// <summary>Moves that play at the same time: collected here, then added to the sequence as one.</summary>
    private void RenderGroup()
    {
        ConsoleUi.Section("Group");
        if (!_groupMode)
        {
            ConsoleUi.Hint("Plays several moves at the same time.");
            ConsoleUi.Gap();
            if (ConsoleUi.Button("START A GROUP", ConsoleUi.ButtonColumn(2), id: "cco-group-start"))
            {
                _groupMode = true;
                _pendingGroupAnimations.Clear();
            }
            return;
        }

        if (_pendingGroupAnimations.Count == 0) ConsoleUi.Hint("Add two or more moves.");
        for (int i = 0; i < _pendingGroupAnimations.Count; i++)
        {
            var move = _pendingGroupAnimations[i];
            if (ConsoleUi.ActionRow(move.Name, ConsoleUi.Number(move.DurationSeconds, 1, " s"), $"cco-group-{i}", RemoveButton) == 0)
                _pendingGroupAnimations.RemoveAt(i--);
        }
        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("ADD GROUP TO SEQUENCE", width, ConsoleButton.Primary, "cco-group-add", _pendingGroupAnimations.Count >= 2))
        {
            var group = new AnimationGroup();
            foreach (var move in _pendingGroupAnimations) group.Add(move);
            _sequencePlayer.AddKeyframe(group);
            _pendingGroupAnimations.Clear();
            _groupMode = false;
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("CANCEL", width, id: "cco-group-cancel"))
        {
            _pendingGroupAnimations.Clear();
            _groupMode = false;
        }
    }

    private static readonly string[] RemoveButton = { "REMOVE" };
}
