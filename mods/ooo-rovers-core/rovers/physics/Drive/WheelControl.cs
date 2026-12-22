namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>Freespin disconnects the motor but keeps any friction brake. Locked fixes the angle even without a motor.</summary>
public enum WheelMode : byte { Drive, Freespin, Locked }

/// <summary>
/// Independent controls for one wheel. Both new and default use the part's full capability. The percentage caps
/// motor torque in either direction as a share of stall torque, and the steering rate as a share of the actuator's speed.
/// </summary>
public readonly record struct WheelControl
{
    private readonly float? _torquePercent;
    private readonly float? _steeringRatePercent;
    private readonly bool _steeringOff;

    public WheelMode Mode { get; init; }
    public float TorquePercent
    {
        get => _torquePercent ?? 100;
        init => _torquePercent = float.IsFinite(value) && value < 100 ? MathF.Max(0, value) : null;
    }
    public bool Steering { get => !_steeringOff; init => _steeringOff = !value; }
    public float SteeringRatePercent
    {
        get => _steeringRatePercent ?? 100;
        init => _steeringRatePercent = float.IsFinite(value) && value < 100 ? MathF.Max(0, value) : null;
    }

    public WheelControl(WheelMode Mode = WheelMode.Drive, float TorquePercent = 100, bool Steering = true,
        float SteeringRatePercent = 100)
    {
        this.Mode = Mode;
        this.TorquePercent = TorquePercent;
        this.Steering = Steering;
        this.SteeringRatePercent = SteeringRatePercent;
    }

    /// <summary>Drive requires a motor and steering requires an actuator. Every wheel can lock.</summary>
    public WheelControl ForMount(in WheelMount mount) => this with
    {
        Mode = Mode == WheelMode.Drive && mount.Motor is null ? WheelMode.Freespin : Mode,
        Steering = Steering && Physics.Steering.Steers(mount),
    };
}
