using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// Turns the driver's command into what each wheel gets in one step: a steering angle that follows its target at the
/// wheel's rate, a throttle in the wheel's own spin sense and a brake share, with the aids applied. One per solver;
/// allocates nothing per step. The traction limit's per-wheel shares are its only memory.
/// </summary>
public sealed class DriveControl
{
    private readonly RoverRig _rig;
    private readonly float[] _targets, _drive, _traction;

    /// <summary>Per wheel, this step: throttle in [-1, 1] in the wheel's own spin sense, brake share in [0, 1].</summary>
    public readonly float[] Throttle, Brake;

    public Steering Geometry { get; }

    /// <summary>Half the track and the centre of mass's height over the ground, standing, m.</summary>
    public float HalfTrack { get; }
    public float Height { get; }

    /// <summary>The curvature the last step asked for, after the steering limit, 1/m (positive turns right).</summary>
    public float Curvature { get; private set; }

    /// <summary>
    /// Per coordinate, what the ride height adds to the spring's free angle, rad: it moves at a quarter of the travel
    /// a second toward its target and is zero for coordinates without a spring.
    /// </summary>
    public readonly float[] RideOffset;

    public DriveControl(RoverRig rig)
    {
        _rig = rig;
        int n = rig.WheelCount;
        _targets = new float[n];
        _drive = new float[n];
        _traction = new float[n];
        Throttle = new float[n];
        Brake = new float[n];
        Array.Fill(_traction, 1f);
        RideOffset = new float[rig.CoordCount];
        Geometry = new Steering(rig.Wheels);

        // Tipping: about the edge of the support polygon (the wheels seen from above) that a sideways push from the
        // centre of mass (the origin) crosses first; the narrower side decides.
        var feet = new Vector2[n];
        float ground = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var w = rig.Wheels[i];
            ground = MathF.Min(ground, w.Hub.X - w.Wheel.Radius);
            feet[i] = new Vector2(w.Hub.Y, w.Hub.Z);
        }
        HalfTrack = DriverAids.SidewaysReach(feet);
        Height = n > 0 ? MathF.Max(-ground, 0) : 0;
    }

    public void Reset()
    {
        Array.Fill(_traction, 1f);
        Array.Clear(RideOffset);
        _holding = false;
    }

    private bool _holding;

    /// <summary>
    /// Plans one step: steering targets, angles moved toward them by <paramref name="dt"/> at each wheel's rate into
    /// <paramref name="steer"/>, and <see cref="Throttle"/> and <see cref="Brake"/>. <paramref name="velocity"/> is the
    /// craft's velocity in the rover frame.
    /// </summary>
    public void Plan(in DriveCommand command, Vector3 velocity, float gravity, float dt, Span<float> steer)
    {
        var wheels = _rig.Wheels;
        int n = wheels.Length;
        float throttle = Math.Clamp(command.Throttle, -1, 1);
        float spin = Math.Clamp(command.Spin, -1, 1), crab = Math.Clamp(command.Crab, -1, 1);
        float steerAmount = Math.Clamp(command.Steer, -1, 1);
        float speed = velocity.Z;

        SteerMode mode;
        float way = 0;
        Curvature = 0;
        if (MathF.Abs(spin) > 0.01f)
        {
            mode = Geometry.AnySteers ? SteerMode.Spin : SteerMode.Skid;
            way = spin;
        }
        else if (MathF.Abs(crab) > 0.01f && Geometry.AnySteers) mode = SteerMode.Crab;
        else if (Geometry.AnySteers)
        {
            mode = SteerMode.Ackermann;
            float curvature = steerAmount * Geometry.MaxCurvature;
            if ((command.Aids & DriveAids.SteeringLimit) != 0)
            {
                float limit = DriverAids.CurvatureLimit(speed, DriverAids.TipAcceleration(gravity, HalfTrack, Height));
                curvature = Math.Clamp(curvature, -limit, limit);
            }
            Curvature = curvature;
        }
        else
        {
            mode = SteerMode.Skid;
            way = steerAmount;
        }
        Geometry.Targets(mode, Curvature, crab, way, _targets, _drive);

        // Ride height: +1 lifts the body by half the corners' droop travel, -1 lowers it by half their bump travel.
        float ride = Math.Clamp(command.RideHeight, -1, 1);
        var coords = _rig.Coords;
        for (int c = 0; c < RideOffset.Length; c++)
        {
            var spec = coords[c];
            float target = spec.Locked || spec.Spring <= 0 ? 0 : ride > 0 ? 0.5f * ride * spec.Min : -0.5f * ride * spec.Max;
            float step = 0.25f * (spec.Max - spec.Min) * dt;
            RideOffset[c] += Math.Clamp(target - RideOffset[c], -step, step);
        }

        bool hold = _holding = DriverAids.Hold(command, new Vector2(velocity.Y, velocity.Z).Length(), _holding);
        float brake = hold ? 1 : Math.Clamp(command.Brake, 0, 1);
        bool traction = (command.Aids & DriveAids.TractionLimit) != 0;
        for (int i = 0; i < n; i++)
        {
            var w = wheels[i];
            if (Steering.Steers(w))
            {
                float step = w.SteerRate * dt;
                steer[i] = Math.Clamp(steer[i] + Math.Clamp(_targets[i] - steer[i], -step, step), -w.SteerLimit, w.SteerLimit);
            }
            else steer[i] = 0;

            float t = mode switch
            {
                SteerMode.Spin => MathF.Abs(way) * _drive[i],
                SteerMode.Skid => Math.Clamp(throttle + _drive[i], -1, 1),
                _ => throttle,
            };
            if (traction) t *= _traction[i];
            Throttle[i] = w.Motor is null ? 0 : t * _rig.ForwardSpin[i];
            Brake[i] = w.Motor is null ? 0 : brake;
        }
    }

    /// <summary>
    /// What wheel <paramref name="i"/> did in the last step, for the traction limit: whether it touched anything and its
    /// slip there.
    /// </summary>
    public void Observe(int i, bool touching, float slip, float dt) => _traction[i] = DriverAids.Traction(_traction[i], slip, touching, dt);
}
