namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// The set speed the keys ramp (docs/rovers/integration.md, "Keys"; docs/rovers/physics.md, "Drivetrain"): up and down
/// at the motors' speed change (m/s per second, the slowest driven motor's), three times as fast with Shift; through zero
/// it waits 0.25 s at zero before going on into reverse (or forward). Released, it stays.
/// </summary>
public static class SetSpeed
{
    public const float DefaultRate = 1, FastFactor = 3, ZeroWait = 0.25f;

    /// <summary>
    /// The set speed after <paramref name="dt"/> with W (<paramref name="up"/>) and S (<paramref name="down"/>) held,
    /// within +-<paramref name="top"/>. <paramref name="pause"/> is the wait still left at zero, s: it starts when the
    /// speed comes to zero from either side with a key held, and clears when the keys let go (start it at 0).
    /// </summary>
    public static float Step(float current, bool up, bool down, bool fast, float top, float rate, float dt, ref float pause)
    {
        top = MathF.Max(top, 0);
        current = Math.Clamp(current, -top, top);
        float way = (up ? 1 : 0) - (down ? 1 : 0);
        if (way == 0)
        {
            pause = 0;
            return current;
        }
        if (dt <= 0) return current;
        if (current == 0 && pause > 0)
        {
            pause -= dt;
            if (pause < 1e-4f) pause = 0;   // no extra step for rounding
            return 0;
        }
        rate = (float.IsFinite(rate) && rate > 0 ? rate : DefaultRate) * (fast ? FastFactor : 1);
        float next = current + way * rate * dt;
        if (current != 0 && (next == 0 || MathF.Sign(next) != MathF.Sign(current)))
        {
            pause = ZeroWait;
            return 0;
        }
        return Math.Clamp(next, -top, top);
    }

    /// <summary>The rig's speed change, m/s per second: the slowest of its driven motors' own.</summary>
    public static float Rate(RoverRig rig)
    {
        float rate = float.MaxValue;
        foreach (var w in rig.Wheels)
            if (w.Motor is not null) rate = MathF.Min(rate, w.Motor.SpeedChange);
        return rate == float.MaxValue ? DefaultRate : rate;
    }

    /// <summary>One motor's cruise limit at its tread, optionally lowered by the player's set-speed governor.</summary>
    public static float Top(MotorSpec motor, float radius, float governor = float.NaN, float leastSpeed = 0.1f)
    {
        float top = motor.CruiseSpeed * radius;
        return float.IsFinite(governor) ? Math.Clamp(governor * radius, MathF.Min(leastSpeed, top), top) : top;
    }

    /// <summary>The rover's top set speed, m/s: what its slowest driven wheel turns at full power, short of the motor's no-load fall.</summary>
    public static float Top(RoverRig rig)
    {
        float top = float.MaxValue;
        foreach (var w in rig.Wheels)
            if (w.Motor is not null) top = MathF.Min(top, Top(w.Motor, w.Wheel.Radius));
        return top == float.MaxValue ? 0 : top;
    }
}
