namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>Driver aids that can each be switched off (docs/rovers/physics.md, "Drivetrain").</summary>
[Flags]
public enum DriveAids : byte
{
    None = 0,
    TractionLimit = 1,
    SteeringLimit = 2,
    DownhillHold = 4,
    All = TractionLimit | SteeringLimit | DownhillHold,
}

/// <summary>
/// What the driver asks for in one step. Throttle, Brake, Steer, Crab, Spin, RideHeight and PowerShare lie in [-1, 1]
/// (Brake and PowerShare in [0, 1]); SpeedLimit is m/s along the tread, 0 for none. <see cref="TargetSpeed"/> is the
/// set speed, m/s along the rover (negative backward), or NaN for none: then Throttle drives. <c>default</c> has none.
/// </summary>
public readonly record struct DriveCommand(float Throttle, float Brake, float Steer, float Crab, float Spin, float RideHeight,
    float SpeedLimit, float PowerShare, DriveAids Aids)
{
    /// <summary>The same command with a set speed (m/s along the rover, NaN for none), as the last parameter.</summary>
    public DriveCommand(float Throttle, float Brake, float Steer, float Crab, float Spin, float RideHeight, float SpeedLimit,
        float PowerShare, DriveAids Aids, float TargetSpeed)
        : this(Throttle, Brake, Steer, Crab, Spin, RideHeight, SpeedLimit, PowerShare, Aids) => this.TargetSpeed = TargetSpeed;

    // Kept as a flag and a value so that default(DriveCommand) has no set speed.
    private readonly bool _hasTarget;
    private readonly float _target;

    /// <summary>
    /// Set speed, m/s along the rover, negative backward; NaN for none (Throttle drives). With one, every driven wheel
    /// is held to the speed its place in the turn needs, within its motor's limits, and Throttle is not used.
    /// </summary>
    public float TargetSpeed
    {
        get => _hasTarget ? _target : float.NaN;
        init
        {
            _hasTarget = float.IsFinite(value);
            _target = _hasTarget ? value : 0;
        }
    }

    /// <summary>Whether a set speed drives the motors.</summary>
    public bool HasTargetSpeed => _hasTarget;

    /// <summary>
    /// Let driven wheels roll freely for this command, including during skid steering and turns on the spot.
    /// Disengages motor targets and downhill hold. Steering, wheel locks and explicit braking still apply.
    /// </summary>
    public bool Coast { get; init; }

    /// <summary>For assisted crab steering, measure target speed along the common wheel direction.</summary>
    public bool CrabPathSpeed { get; init; }
}
