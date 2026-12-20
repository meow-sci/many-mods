namespace MeowSci.OutOfOptions.Rovers.Physics;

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
    float CopperLoss, float SpeedChange = SetSpeed.DefaultRate)
{
    public const float MaxTorqueMultiplier = 5, MaxSpeedMultiplier = 3;
    public const float RpmPerRadSecond = 60 / (2 * MathF.PI);

    public float CruiseSpeed => NoLoadSpeed * (1 - MotorModel.NoLoadFall);

    /// <summary>Same torque density, rated angular speed and efficiency at a different physical size.</summary>
    public MotorSpec AtScale(float scale)
    {
        if (scale == 1) return this;
        float volume = scale * scale * scale;
        return this with { StallTorque = StallTorque * volume, PeakPower = PeakPower * volume,
            BrakeTorque = BrakeTorque * volume, CopperLoss = CopperLoss / volume };
    }

    /// <summary>Creates an overdriven curve; unset or out-of-range settings use the rated minimum.
    /// Peak power scales with torque times speed; copper loss at the new stall scales by the same amount.
    /// The brake and efficiency keep their rated values.</summary>
    public MotorSpec Overdrive(float stallTorque, float noLoadSpeed)
    {
        float torque = Limit(stallTorque, StallTorque, MaxTorqueMultiplier);
        float speed = Limit(noLoadSpeed, NoLoadSpeed, MaxSpeedMultiplier);
        if (torque == StallTorque && speed == NoLoadSpeed) return this;
        float torqueScale = torque / StallTorque, speedScale = speed / NoLoadSpeed;
        return this with { StallTorque = torque, NoLoadSpeed = speed,
            PeakPower = PeakPower * torqueScale * speedScale, CopperLoss = CopperLoss * speedScale / torqueScale };
    }

    private static float Limit(float setting, float rated, float multiplier) =>
        float.IsFinite(setting) ? Math.Clamp(setting, rated, rated * multiplier) : rated;
}
