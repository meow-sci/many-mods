namespace MeowSci.PreGame.Rovers.Physics;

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
    /// <paramref name="power"/> (W) as limits. <paramref name="slope"/> is d torque / d spin, for the implicit solve.
    /// Against the spin (braking with the motor) it gives up to its stall torque.
    /// </summary>
    public static float Torque(MotorSpec motor, float throttle, float spin, float topSpeed, float power, out float slope)
    {
        slope = 0;
        float demand = Math.Clamp(throttle, -1, 1) * motor.StallTorque;
        if (demand == 0) return 0;
        float sign = MathF.Sign(demand);
        float along = spin * sign;
        if (along <= 0) return demand;
        float limit = MathF.Abs(demand);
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
        if (power >= 0 && power / along < limit)
        {
            limit = power / along;
            slope = -power / (along * along);
        }
        return sign * limit;
    }

    /// <summary>
    /// Electrical power, W: <c>T s / efficiency + r T^2</c> while driving; while the motor brakes it gives back
    /// <see cref="Regeneration"/> of the mechanical power, less the same copper loss. Negative charges the battery.
    /// </summary>
    public static float Power(MotorSpec? motor, float torque, float spin)
    {
        if (motor is null || torque == 0) return 0;
        float mechanical = torque * spin;
        float loss = motor.CopperLoss * torque * torque;
        return mechanical >= 0 ? mechanical / MathF.Max(motor.Efficiency, 0.05f) + loss : Regeneration * mechanical + loss;
    }
}
