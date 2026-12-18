namespace MeowSci.Zoomies.Rovers.Physics;

/// <summary>
/// A hub motor as the physics sees it (docs/rovers/parts.md, "Hub motors"; docs/rovers/physics.md, "Drivetrain").
/// </summary>
/// <param name="StallTorque">Most torque at standstill, N m.</param>
/// <param name="PeakPower">Most mechanical power, W.</param>
/// <param name="NoLoadSpeed">Spin rate where the torque has fallen to zero, rad/s.</param>
/// <param name="Efficiency">Mechanical over electrical power while driving.</param>
/// <param name="BrakeTorque">Most holding torque of the brake, N m.</param>
/// <param name="CopperLoss">Electrical loss per torque squared, W/(N m)^2.</param>
/// <param name="SpeedChange">How fast W and S change the set speed, m/s per second at the tread (the part's default).</param>
public sealed record MotorSpec(string Id, float StallTorque, float PeakPower, float NoLoadSpeed, float Efficiency, float BrakeTorque,
    float CopperLoss, float SpeedChange = SetSpeed.DefaultRate);
