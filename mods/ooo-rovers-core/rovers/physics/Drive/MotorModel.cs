namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// A hub motor's torque and electrical power (docs/rovers/physics.md, "Drivetrain"): stall torque at standstill, then
/// the power limit P / |s|, then a linear fall to nothing over the last 15 % of the no-load speed.
/// </summary>
public static class MotorModel
{
    /// <summary>The torque falls to zero over this last share of the top speed.</summary>
    public const float NoLoadFall = 0.15f;

    /// <summary>Share of the braking power a motor gives back to the battery.</summary>
    public const float Regeneration = 0.6f;

    /// <summary>
    /// Torque for a throttle in [-1, 1] (turned so that positive spins the wheel its own positive way) at spin
    /// <paramref name="spin"/>, with <paramref name="topSpeed"/> (rad/s, at most the no-load speed) and
    /// <paramref name="power"/> (W, the peak power times the share the rover may use) as limits.
    /// <paramref name="slope"/> is d torque / d spin, for the implicit solve (only a falling torque is reported).
    /// In both directions <c>|T| &lt;= min(stall, P / |s|)</c>, and never more than the copper loss <c>r T^2</c> lets
    /// <c>P</c> pay for, so no power share means no torque; driving on, it also falls to nothing over the last 15 % of
    /// the top speed. More braking than that is the friction brake's job.
    /// </summary>
    public static float Torque(MotorSpec motor, float throttle, float spin, float topSpeed, float power, out float slope)
    {
        slope = 0;
        float demand = Math.Clamp(throttle, -1, 1) * motor.StallTorque;
        if (demand == 0 || power <= 0) return 0;
        float sign = MathF.Sign(demand);
        float along = spin * sign;
        float limit = MathF.Min(MathF.Abs(demand), CopperLimit(motor, power));
        if (along > 0)
        {
            float fallStart = (1 - NoLoadFall) * topSpeed;
            if (along >= topSpeed) return 0;
            if (along > fallStart)
            {
                float fall = motor.StallTorque * (topSpeed - along) / (topSpeed - fallStart);
                if (fall < limit)
                {
                    limit = fall;
                    slope = -motor.StallTorque / (topSpeed - fallStart);
                }
            }
        }
        float speed = MathF.Abs(along);
        if (speed > 0 && power / speed < limit)
        {
            limit = power / speed;
            // Driving on, the torque falls as the wheel speeds up; held against the spin it rises as the wheel slows,
            // which the implicit solve leaves out (a rising torque would damp negatively).
            slope = along > 0 ? -power / (speed * speed) : 0;
        }
        return sign * limit;
    }

    /// <summary>Largest torque whose copper loss <paramref name="power"/> pays for: what the motor gives at standstill.</summary>
    public static float CopperLimit(MotorSpec motor, float power) =>
        motor.CopperLoss > 0 ? MathF.Sqrt(MathF.Max(power, 0) / motor.CopperLoss) : float.MaxValue;

    /// <summary>
    /// Electrical power, W: <c>T s / efficiency + r T^2</c> while driving; while the motor brakes it gives back at most
    /// <see cref="Regeneration"/> and at most its efficiency of the mechanical power it takes, less the same copper loss.
    /// Negative charges the battery.
    /// </summary>
    public static float Power(MotorSpec? motor, float torque, float spin)
    {
        if (motor is null || torque == 0) return 0;
        float mechanical = torque * spin;
        float loss = motor.CopperLoss * torque * torque;
        float efficiency = Math.Clamp(motor.Efficiency, 0.05f, 1);
        return mechanical >= 0 ? mechanical / efficiency + loss : MathF.Min(Regeneration, efficiency) * mechanical + loss;
    }
}
