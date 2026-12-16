namespace MeowSci.PreGame.Rovers.Physics;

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
/// (Brake and PowerShare in [0, 1]); SpeedLimit is m/s along the tread, 0 for none.
/// </summary>
public readonly record struct DriveCommand(float Throttle, float Brake, float Steer, float Crab, float Spin, float RideHeight,
    float SpeedLimit, float PowerShare, DriveAids Aids);
