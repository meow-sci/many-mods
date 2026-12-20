using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

public enum SteerMode : byte { Ackermann, Crab, Spin, Skid }

/// <summary>
/// Steering geometry of one rig (docs/rovers/physics.md, "Drivetrain"): every steered wheel aims its axle through one
/// turning centre, which lies on the line across the rover through the wheels that do not steer (the middle of the
/// wheelbase when all steer). So front-only, front and rear opposite, four, six and rocker-bogie layouts all follow
/// Ackermann's rule. Turn on the spot puts the centre in the middle of the wheels; crab turns all wheels alike. A rig
/// where nothing steers turns by driving left against right. Positive steer turns right; rover frame +X up, +Y right,
/// +Z forward.
/// </summary>
public sealed class Steering
{
    /// <summary>The tightest Ackermann turn stops where any steered wheel reaches this angle, rad.</summary>
    public const float AckermannLimit = 1.0472f;   // 60 degrees: past it the inner wheel scrubs more than it steers

    private readonly Vector2[] _place;    // steering pivot (Y, Z) per wheel
    private readonly float[] _limit;      // largest angle, 0 for a wheel that does not steer
    private readonly float[] _side;       // +1 right of the middle, -1 left
    private float _crabLimit;             // the smallest limit, so that every steered wheel turns alike

    /// <summary>Along the rover, where the turning centre lies, m.</summary>
    public float CentreZ { get; private set; }

    /// <summary>Across, the middle of the wheels (turning on the spot), m.</summary>
    public float CentreY { get; }

    /// <summary>Largest curvature of an Ackermann turn, 1/m; 0 when nothing steers.</summary>
    public float MaxCurvature { get; private set; }

    public bool AnySteers { get; private set; }

    /// <summary>
    /// Whether a wheel steers: its suspension can turn it (the actuator belongs to the suspension, so a wheel without a
    /// motor steers too). The rig builder gives no wheel a steering limit on a craft without a core.
    /// </summary>
    public static bool Steers(in WheelMount wheel) => wheel.SteerLimit > 0;

    public Steering(ReadOnlySpan<WheelMount> wheels)
    {
        int n = wheels.Length;
        _place = new Vector2[n];
        _limit = new float[n];
        _side = new float[n];
        float sumY = 0;
        for (int i = 0; i < n; i++)
        {
            var w = wheels[i];
            _place[i] = new Vector2(w.SteerPivot.Y, w.SteerPivot.Z);
            sumY += w.SteerPivot.Y;
        }
        CentreY = n > 0 ? sumY / n : 0;
        for (int i = 0; i < n; i++) _side[i] = _place[i].X >= CentreY ? 1 : -1;
        Configure(wheels, default);
    }

    // Disabling an actuator changes the common turning centre and path speeds for every wheel.
    internal void Configure(ReadOnlySpan<WheelMount> wheels, ReadOnlySpan<WheelControl> controls)
    {
        int n = wheels.Length;
        float fixedZ = 0, steerMin = float.MaxValue, steerMax = float.MinValue;
        int fixedCount = 0;
        _crabLimit = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var w = wheels[i];
            _limit[i] = Steers(w) && (controls.IsEmpty || controls[i].Steering) ? w.SteerLimit : 0;
            if (_limit[i] > 0)
            {
                _crabLimit = MathF.Min(_crabLimit, _limit[i]);
                steerMin = MathF.Min(steerMin, w.SteerPivot.Z);
                steerMax = MathF.Max(steerMax, w.SteerPivot.Z);
            }
            else
            {
                fixedZ += w.SteerPivot.Z;
                fixedCount++;
            }
        }
        AnySteers = fixedCount < n;
        CentreZ = fixedCount > 0 && AnySteers ? fixedZ / fixedCount : AnySteers ? 0.5f * (steerMin + steerMax) : 0;

        // Tightest radius: where the first steered wheel on the inside reaches its limit, turning either way.
        float radius = 0;
        for (int i = 0; i < n; i++)
        {
            if (_limit[i] <= 0) continue;
            float dz = MathF.Abs(_place[i].Y - CentreZ);
            float limit = MathF.Min(_limit[i], AckermannLimit);
            float reach = dz / MathF.Tan(limit) + MathF.Abs(_place[i].X - CentreY);
            radius = MathF.Max(radius, reach);
        }
        MaxCurvature = AnySteers && radius > 1e-3f ? 1 / radius : 0;
    }

    /// <summary>
    /// The angle that aims wheel <paramref name="i"/>'s axle through a turning centre at (<paramref name="centreY"/>,
    /// <paramref name="centreZ"/>), within its limit. Turning about +X, so a negative angle heads the wheel right.
    /// </summary>
    public static float AimAt(Vector2 place, float centreY, float centreZ, float limit)
    {
        float dy = place.X - centreY, dz = place.Y - centreZ;
        if (MathF.Abs(dz) < 1e-6f) return 0;
        float angle = MathF.Abs(dy) < 1e-6f ? MathF.Sign(dz) * MathF.Sign(dy == 0 ? 1 : dy) * MathF.PI / 2 : MathF.Atan(dz / dy);
        return Math.Clamp(angle, -limit, limit);
    }

    /// <summary>
    /// Steering targets for a mode and an amount in [-1, 1] (curvature share for Ackermann, angle share for crab, turn
    /// direction for spin), and how each wheel's drive takes part: +1 forward, -1 backward, for spin and skid as a
    /// share of the throttle.
    /// </summary>
    public void Targets(SteerMode mode, float curvature, float crab, float spinWay, Span<float> angles, Span<float> drive)
    {
        int n = _place.Length;
        for (int i = 0; i < n; i++)
        {
            angles[i] = 0;
            drive[i] = 1;
            switch (mode)
            {
                case SteerMode.Ackermann:
                    if (_limit[i] > 0 && MathF.Abs(curvature) > 1e-6f)
                        angles[i] = AimAt(_place[i], CentreY + 1 / curvature, CentreZ, _limit[i]);
                    break;
                case SteerMode.Crab:
                    angles[i] = _limit[i] > 0 ? -Math.Clamp(crab, -1, 1) * _crabLimit : 0;
                    break;
                case SteerMode.Spin:
                {
                    float a = _limit[i] > 0 ? AimAt(_place[i], CentreY, CentreZ, _limit[i]) : 0;
                    angles[i] = a;
                    // A turn to the right (yaw about -X): the tread moves along (dz, -dy), against the rolled direction.
                    float dy = _place[i].X - CentreY, dz = _place[i].Y - CentreZ;
                    float along = -(dy * MathF.Cos(a) + dz * MathF.Sin(a));
                    drive[i] = MathF.Sign(spinWay) * (MathF.Abs(along) < 1e-4f ? -_side[i] : MathF.Sign(along));
                    break;
                }
                case SteerMode.Skid:
                    // Turning right: the left side drives harder than the right.
                    drive[i] = -_side[i] * spinWay;
                    break;
            }
        }
    }

    /// <summary>
    /// How fast wheel <paramref name="i"/> rolls against the rover's speed in a turn of <paramref name="curvature"/>
    /// (1/m, positive right) about the line across through <see cref="CentreZ"/>: its distance from the turning centre
    /// times the curvature, 1 going straight. Used for Ackermann and for skid steer alike.
    /// </summary>
    public float PathRatio(int i, float curvature)
    {
        float dy = _place[i].X - CentreY, dz = _place[i].Y - CentreZ;
        float across = 1 - curvature * dy, along = curvature * dz;
        return MathF.Sqrt(across * across + along * along);
    }

    /// <summary>Curvature of a full skid-steer turn at a set speed: the inner wheels at half the rover's speed, 1/m.</summary>
    public float SkidCurvature
    {
        get
        {
            float reach = 0;
            for (int i = 0; i < _place.Length; i++) reach = MathF.Max(reach, MathF.Abs(_place[i].X - CentreY));
            return reach > 1e-3f ? 0.5f / reach : 0;
        }
    }

    /// <summary>Which side of the middle wheel <paramref name="i"/> is on: +1 right, -1 left.</summary>
    public float Side(int i) => _side[i];
}
