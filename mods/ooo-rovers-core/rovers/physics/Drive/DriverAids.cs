using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// The driver aids of docs/rovers/physics.md, "Drivetrain", as pure functions; each can be switched off in
/// <see cref="DriveCommand.Aids"/>.
/// </summary>
public static class DriverAids
{
    /// <summary>The traction limit holds the wheels' slip near this.</summary>
    public const float TargetSlip = 0.3f;

    /// <summary>The largest share of the tipping acceleration that assisted steering can ask for.</summary>
    public const float TipShare = 0.7f;

    /// <summary>Below this speed the steering limit leaves the wheel alone, m/s.</summary>
    public const float SteerLimitSpeed = 0.5f;

    /// <summary>Downhill hold brakes when the rover is slower than this and the driver asks for nothing, m/s.</summary>
    public const float HoldSpeed = 0.3f;

    /// <summary>Speed under which slip is measured against this speed, m/s.</summary>
    public const float SlipFloor = 0.3f;

    /// <summary>
    /// With a set speed, the slip the traction limit lets a wheel's speed run ahead of its ground: this at rest, rising to
    /// <see cref="PullSlipFast"/> at <see cref="PullSlipSpeed"/>. On every soil the pull still grows up to 50 % slip; the
    /// slip ripples by about 0.06 at a walking pace, so the margin to 50 % is wider there.
    /// </summary>
    public const float PullSlip = 0.42f, PullSlipFast = 0.48f, PullSlipSpeed = 3f;

    /// <summary>With a set speed the torque share only falls past this slip, where the spin target no longer holds it (a wheel over a rock).</summary>
    public const float SetSpeedSlip = 0.5f;

    /// <summary>
    /// With a set speed and the traction limit, the fastest tread speed (m/s, positive) for a wheel whose ground moves at
    /// <paramref name="ground"/> m/s the way it is driven: its pull slip above the ground, or from rest
    /// <see cref="TargetSlip"/> of the slip floor, so it can start, climb and dig itself free.
    /// </summary>
    public static float TreadLimit(float ground)
    {
        ground = MathF.Max(ground, 0);
        float slip = PullSlip + (PullSlipFast - PullSlip) * MathF.Min(1, ground / PullSlipSpeed);
        return MathF.Max(ground / (1 - slip), ground + TargetSlip * SlipFloor);
    }

    private const float TractionDrop = 6f;     // per second, per unit of slip over the target
    private const float TractionRecover = 2f;  // per second, while the slip is under the target
    private const float TractionFloor = 0.05f;

    /// <summary>With a very light supported tyre, its torque budget can be below the slip controller's minimum share.
    /// Use the supported share there, and let ordinary slip feedback act with its usual motor range once the restoring
    /// torque exceeds twice its minimum. The transition is continuous as the rover crosses bodies or changes weight.</summary>
    public static float LightLoadTorqueShare(float supportedShare)
    {
        supportedShare = Math.Clamp(supportedShare, 0, 1);
        float blend = Math.Clamp((supportedShare - TractionFloor) / TractionFloor, 0, 1);
        return supportedShare + (1 - supportedShare) * blend;
    }

    /// <summary>
    /// Sideways acceleration that lifts the inner wheels: gravity times half the track over the centre of mass's height
    /// above the ground, m/s2.
    /// </summary>
    public static float TipAcceleration(float gravity, float halfTrack, float height) =>
        height > 1e-3f ? MathF.Max(gravity, 0) * halfTrack / height : float.MaxValue;

    /// <summary>Assisted lateral acceleration in m/s², before the independent rollover limit.</summary>
    public static float CorneringBudget(float baseAcceleration, float gripBoost, float speed, float sideSpeed)
    {
        // Strong-gravity presets already turn tightly. Never lower their existing budget.
        const float boostCeiling = 3f;
        if (baseAcceleration >= boostCeiling || gripBoost <= 1) return baseAcceleration;

        // Up to twice the original budget at medium speeds. Back off smoothly as
        // sideways motion builds, and taper the extra authority above the lunar grip ramp.
        const float halfBonusSideSpeed = 0.35f;
        float slip = sideSpeed / halfBonusSideSpeed;
        float taper = MathF.Max(1, speed / RoverTuning.GripFullSpeed);
        float extra = MathF.Min((gripBoost - 1) * 0.5f, 1) / (taper * taper + slip * slip);
        return MathF.Min(boostCeiling, baseAcceleration * (1 + extra));
    }

    /// <summary>The tightest curvature (1/m) allowed at this planar speed by rollover risk and available lateral acceleration.</summary>
    public static float CurvatureLimit(float speed, float tipAcceleration, float lateralAcceleration = float.MaxValue,
        float steeringAtSpeed = 1)
    {
        if (MathF.Abs(speed) < SteerLimitSpeed) return float.MaxValue;
        // Lower settings soften both limits, but dialing up steering can never raise the tip limit.
        float tipLimit = TipShare * tipAcceleration;
        float budget = MathF.Min(tipLimit, lateralAcceleration) * steeringAtSpeed;
        return MathF.Max(0, MathF.Min(tipLimit, budget)) / (speed * speed);
    }

    /// <summary>
    /// The traction limit's share of the drive torque for one wheel, moved one step: it falls quickly while the wheel
    /// slips more than <see cref="TargetSlip"/> and comes back slowly below it. A wheel in the air may spin freely.
    /// </summary>
    public static float Traction(float share, float slip, bool touching, float dt, float target = TargetSlip)
    {
        if (!touching) return MathF.Min(1, share + 4 * TractionRecover * dt);
        float over = MathF.Abs(slip) - target;
        share = over > 0 ? share - TractionDrop * over * dt : share + TractionRecover * dt;
        return Math.Clamp(share, TractionFloor, 1);
    }

    /// <summary>
    /// Slip of a wheel on a contact with normal <paramref name="normal"/> (toward the wheel):
    /// (tread speed - hub speed along the tread) over the larger, positive while the wheel drives harder than it rolls.
    /// </summary>
    public static float Slip(float spin, float radius, Vector3 axle, Vector3 normal, Vector3 hubVelocity)
    {
        Vector3 along = Vector3.Cross(axle, normal);
        float length = along.Length();
        if (!(length > 1e-3f)) return 0;
        float tread = spin * radius, hub = Vector3.Dot(hubVelocity, along / length);
        // Below a walking pace slip is measured against that pace: a wheel starting from rest is not "all slip".
        float larger = MathF.Max(MathF.Max(MathF.Abs(tread), MathF.Abs(hub)), SlipFloor);
        return (tread - hub) / larger;
    }

    /// <summary>
    /// How far a sideways push from the centre of mass (the origin, looking down; X across to the right, Y forward)
    /// travels before it leaves the support polygon, the hull of <paramref name="feet"/>, the nearer side of the two:
    /// half the track for a box of wheels, less for a tricycle, 0 when the origin is not inside (wheels all on the
    /// centre line, or the centre of mass beyond the wheels).
    /// </summary>
    public static float SidewaysReach(ReadOnlySpan<Vector2> feet)
    {
        int n = feet.Length;
        if (n < 3) return 0;
        Span<Vector2> points = n <= 32 ? stackalloc Vector2[n] : new Vector2[n];
        feet.CopyTo(points);
        points.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        // Monotone chain hull, counter-clockwise.
        Span<Vector2> hull = n <= 32 ? stackalloc Vector2[2 * n] : new Vector2[2 * n];
        int k = 0;
        for (int i = 0; i < n; i++)
        {
            while (k >= 2 && Cross(hull[k - 2], hull[k - 1], points[i]) <= 0) k--;
            hull[k++] = points[i];
        }
        for (int i = n - 2, lower = k + 1; i >= 0; i--)
        {
            while (k >= lower && Cross(hull[k - 2], hull[k - 1], points[i]) <= 0) k--;
            hull[k++] = points[i];
        }
        k--;
        if (k < 3) return 0;
        float reach = float.MaxValue;
        for (int i = 0; i < k; i++)
        {
            Vector2 a = hull[i], b = hull[(i + 1) % k];
            // Inside means left of every counter-clockwise edge.
            if (Cross(a, b, Vector2.Zero) <= 1e-6f) return 0;
            // Where the X axis (both ways) crosses this edge.
            if ((a.Y > 0) == (b.Y > 0)) continue;
            float x = a.X + (b.X - a.X) * (0 - a.Y) / (b.Y - a.Y);
            reach = MathF.Min(reach, MathF.Abs(x));
        }
        return reach == float.MaxValue ? 0 : reach;
    }

    private static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

    /// <summary>
    /// Downhill hold: full brake while the driver asks for nothing (no throttle, set speed, brake, steer, crab or spin: on a
    /// skid-steer rig steering drives) and the rover is all but stopped; once on (<paramref name="holding"/>) it stays
    /// on until the driver asks for something, so a rover that lurches while it settles stays parked.
    /// </summary>
    public static bool Hold(in DriveCommand command, float speed, bool holding) =>
        !command.Coast && (command.Aids & DriveAids.DownhillHold) != 0 && MathF.Abs(command.Throttle) < 0.02f && MathF.Abs(command.Spin) < 0.02f
        && MathF.Abs(command.Crab) < 0.02f && MathF.Abs(command.Steer) < 0.02f && command.Brake < 0.02f
        && !(command.HasTargetSpeed && command.TargetSpeed != 0) && (holding || speed < HoldSpeed);
}
