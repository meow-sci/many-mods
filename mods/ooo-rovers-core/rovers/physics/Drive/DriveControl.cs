using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Turns the driver's command into what each wheel gets in one step: a steering angle that follows its target at the
/// wheel's rate, a throttle in the wheel's own spin sense and a brake share, with the aids applied. One per solver;
/// allocates nothing per step.
/// </summary>
public sealed class DriveControl
{
    private readonly RoverRig _rig;
    private readonly float _longitudinalReach;
    private readonly WheelControl[] _wheelControls;
    private readonly MotorSpec?[] _motors;
    internal bool AnyLocked { get; private set; }
    private readonly float[] _targets, _drive, _traction, _unassistedThrottle;
    private readonly float[] _savedTraction, _savedRideOffset;
    private bool _savedHolding, _savedSetSpeed, _savedBehind;
    private float _savedCurvature;
    private DriveAids _savedActiveAids;

    /// <summary>
    /// Per wheel, this step: throttle in [-1, 1] in the wheel's own spin sense (with a set speed, the share of the
    /// motor's torque the traction limit allows, in [0, 1]: it bounds the spin target and only past 50 % slip the torque), brake share in [0, 1].
    /// </summary>
    public readonly float[] Throttle, Brake;

    /// <summary>Per wheel, with a set speed, the spin the motor holds the wheel to, rad/s in its own sense; NaN otherwise.</summary>
    public readonly float[] SpinTarget;

    /// <summary>With a set speed, whether the rover is short of it this step (then no motor holds back).</summary>
    public bool Behind { get; private set; }

    /// <summary>Aids which changed this step's actual control demand; the solver also records torque interventions.</summary>
    public DriveAids ActiveAids { get; private set; }

    internal ReadOnlySpan<float> UnassistedThrottle => _unassistedThrottle;
    internal void NoteTractionLimit() => ActiveAids |= DriveAids.TractionLimit;

    /// <summary>Set speed: how much of the rover's own speed error is added to the wheels' target.</summary>
    public const float SpeedFeedback = 2;

    public Steering Geometry { get; }

    /// <summary>Controls in rig order, restricted to each mount's motor and steering capabilities.</summary>
    public ReadOnlySpan<WheelControl> WheelControls => _wheelControls;

    public ReadOnlySpan<MotorSpec?> Motors => _motors;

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
        _wheelControls = new WheelControl[n];
        _motors = new MotorSpec?[n];
        _targets = new float[n];
        _drive = new float[n];
        _traction = new float[n];
        _unassistedThrottle = new float[n];
        _savedTraction = new float[n];
        _savedRideOffset = new float[rig.CoordCount];
        Throttle = new float[n];
        Brake = new float[n];
        SpinTarget = new float[n];
        Array.Fill(SpinTarget, float.NaN);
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
            _wheelControls[i] = default(WheelControl).ForMount(w);
            _motors[i] = w.Motor;
            ground = MathF.Min(ground, w.Hub.X - w.Wheel.Radius);
            feet[i] = new Vector2(w.Hub.Y, w.Hub.Z);
        }
        HalfTrack = DriverAids.SidewaysReach(feet);
        for (int i = 0; i < n; i++) feet[i] = new Vector2(feet[i].Y, feet[i].X);
        _longitudinalReach = DriverAids.SidewaysReach(feet);
        Height = n > 0 ? MathF.Max(-ground, 0) : 0;
    }

    /// <summary>
    /// Copies the controls between steps. Missing entries take the part's defaults. A disabled actuator returns
    /// to centre at its limited rate. Wheel settings remain in force across resets and rejected steps.
    /// </summary>
    public void SetWheelControls(ReadOnlySpan<WheelControl> controls)
    {
        AnyLocked = false;
        for (int i = 0; i < _wheelControls.Length; i++)
        {
            var control = (i < controls.Length ? controls[i] : default).ForMount(_rig.Wheels[i]);
            _wheelControls[i] = control;
            AnyLocked |= control.Mode == WheelMode.Locked;
        }
        Geometry.Configure(_rig.Wheels, _wheelControls);
    }

    /// <summary>Refreshes the effective immutable motor specifications between steps. The rig owns the installed motors.</summary>
    public void SetMotors(ReadOnlySpan<MotorSpec?> motors)
    {
        for (int i = 0; i < _motors.Length; i++)
            _motors[i] = _rig.Wheels[i].Motor is { } rated && i < motors.Length ? motors[i] ?? rated : _rig.Wheels[i].Motor;
    }

    public void Reset()
    {
        Array.Fill(_traction, 1f);
        Array.Clear(RideOffset);
        _holding = false;
        ActiveAids = DriveAids.None;
    }

    private bool _holding;

    // Plan and Observe both change what the next step will do. Save the persistent part before either runs.
    internal void Mark()
    {
        _traction.CopyTo(_savedTraction, 0);
        RideOffset.CopyTo(_savedRideOffset, 0);
        (_savedHolding, _savedSetSpeed, _savedBehind, _savedCurvature, _savedActiveAids) = (_holding, _setSpeed, Behind, Curvature, ActiveAids);
    }

    internal void Undo()
    {
        _savedTraction.CopyTo(_traction, 0);
        _savedRideOffset.CopyTo(RideOffset, 0);
        (_holding, _setSpeed, Behind, Curvature, ActiveAids) = (_savedHolding, _savedSetSpeed, _savedBehind, _savedCurvature, _savedActiveAids);
    }

    /// <summary>
    /// Takes over <paramref name="old"/>'s wheel controls, traction shares, ride height, parking and set-speed mode, mapped as
    /// <see cref="RoverState.TakeOver"/> maps wheels and coordinates. Allocates nothing.
    /// </summary>
    public void TakeOver(DriveControl old, ReadOnlySpan<int> wheelFrom, ReadOnlySpan<int> coordFrom)
    {
        Reset();
        Array.Clear(_wheelControls);
        for (int i = 0; i < _traction.Length && i < wheelFrom.Length; i++)
        {
            int k = wheelFrom[i];
            if (k < 0 || k >= old._traction.Length) continue;
            _traction[i] = old._traction[k];
            _wheelControls[i] = old._wheelControls[k];
        }
        SetWheelControls(_wheelControls);
        for (int c = 0; c < RideOffset.Length && c < coordFrom.Length; c++)
            if (coordFrom[c] >= 0 && coordFrom[c] < old.RideOffset.Length) RideOffset[c] = old.RideOffset[coordFrom[c]];
        _holding = old._holding;
        _setSpeed = old._setSpeed;
        Curvature = old.Curvature;
    }

    // Blend only the intervention. Preserve exact endpoints and leave small demands untouched.
    private static float Assist(float requested, float limited, int level) =>
        level == 0 ? requested : level == AidSettings.MaxLevel ? limited
            : requested + (limited - requested) * (level / (float)AidSettings.MaxLevel);

    /// <summary>
    /// Plans one step: steering targets, angles moved toward them by <paramref name="dt"/> at each wheel's rate into
    /// <paramref name="steer"/>, and <see cref="Throttle"/> and <see cref="Brake"/>. <paramref name="velocity"/> is the
    /// craft's velocity in the rover frame, <paramref name="yawRate"/> its turn about the rover's up axis (rad/s, left
    /// positive), for the wheels' speeds at a set speed.
    /// </summary>
    public void Plan(in DriveCommand command, Vector3 velocity, float gravity, float dt, Span<float> steer,
        float yawRate = float.NaN, float steeringAtSpeed = 1, float lateralAcceleration = float.MaxValue)
    {
        var wheels = _rig.Wheels;
        int n = wheels.Length;
        float throttle = Math.Clamp(command.Throttle, -1, 1);
        float spin = Math.Clamp(command.Spin, -1, 1), crab = Math.Clamp(command.Crab, -1, 1);
        float steerAmount = Math.Clamp(command.Steer, -1, 1);
        float speed = velocity.Z;
        // A slide trades forward for sideways speed. Letting the steering open up then can turn it into a spin.
        float planarSpeed = new Vector2(velocity.Y, velocity.Z).Length();
        int steering = command.Assists.Steering;
        float steeringLimit = steering > 0
            ? DriverAids.CurvatureLimit(planarSpeed,
                DriverAids.TipAcceleration(gravity, HalfTrack, Height), lateralAcceleration, steeringAtSpeed)
            : float.MaxValue;
        ActiveAids = DriveAids.None;

        SteerMode mode;
        float way = 0;
        Curvature = 0;
        bool turningInPlace = MathF.Abs(spin) > 0.01f;
        if (turningInPlace)
        {
            mode = Geometry.AnySteers ? SteerMode.Spin : SteerMode.Skid;
            way = spin;
        }
        else if (MathF.Abs(crab) > 0.01f && Geometry.AnySteers) mode = SteerMode.Crab;
        else if (Geometry.AnySteers)
        {
            mode = SteerMode.Ackermann;
            float curvature = steerAmount * Geometry.MaxCurvature;
            Curvature = Assist(curvature, Math.Clamp(curvature, -steeringLimit, steeringLimit), steering);
            if (Curvature != curvature) ActiveAids |= DriveAids.SteeringLimit;
        }
        else
        {
            mode = SteerMode.Skid;
            way = steerAmount;
        }
        Geometry.Targets(mode, Curvature, crab, way, _targets, _drive);
        if (command.CrabPathSpeed && mode == SteerMode.Crab)
        {
            var (sin, cos) = MathF.SinCos(_targets[0]);
            speed = velocity.Z * cos - velocity.Y * sin;
        }

        // Set speed (not while turning on the spot): each wheel the speed its place in the turn needs.
        bool setSpeed = _setSpeed = !command.Coast && command.HasTargetSpeed && !turningInPlace;
        float pathCurvature = mode == SteerMode.Ackermann ? Curvature : 0;
        float unassistedSkid = 0;
        bool skidLimited = false;
        if (setSpeed && mode == SteerMode.Skid)
        {
            unassistedSkid = steerAmount * Geometry.SkidCurvature;
            pathCurvature = Math.Clamp(unassistedSkid, -steeringLimit, steeringLimit);
            skidLimited = pathCurvature != unassistedSkid;
        }
        // The path the rover really takes curves no tighter than it steers: on soil it slides wider, and wheels set to
        // the steered path would hold the rover back on the inside.
        if (setSpeed && float.IsFinite(yawRate) && MathF.Abs(speed) > 0.3f)
        {
            float real = -yawRate / speed;
            pathCurvature = MathF.Sign(pathCurvature) * MathF.Min(MathF.Abs(pathCurvature), MathF.Max(real * MathF.Sign(pathCurvature), 0));
            if (skidLimited) unassistedSkid = MathF.Sign(unassistedSkid) * MathF.Min(MathF.Abs(unassistedSkid), MathF.Max(real * MathF.Sign(unassistedSkid), 0));
        }
        if (skidLimited) pathCurvature = Assist(unassistedSkid, pathCurvature, steering);
        float setTarget = setSpeed ? command.TargetSpeed : 0;
        if (setSpeed && command.SpeedLimit > 0) setTarget = Math.Clamp(setTarget, -command.SpeedLimit, command.SpeedLimit);
        // The wheels' speed is set a little past the rover's for the slip a load takes: proportional to how far the
        // rover's own speed is off (no sum kept), at most half the set speed and 0.2 m/s more.
        Behind = setSpeed && MathF.Abs(setTarget) > 0.01f && speed * MathF.Sign(setTarget) < MathF.Abs(setTarget);
        if (setSpeed)
        {
            float reach = 0.5f * MathF.Abs(setTarget) + 0.2f;
            setTarget += Math.Clamp(SpeedFeedback * (setTarget - speed), -reach, reach);
        }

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

        bool hold = _holding = DriverAids.Hold(command, planarSpeed, _holding);
        float brake = hold ? 1 : Math.Clamp(command.Brake, 0, 1);
        int tractionLevel = command.Assists.Traction;
        bool traction = tractionLevel > 0;
        float tipForcePerWheel = traction && _longitudinalReach > 0 && n > 0
            ? _rig.TotalMass * DriverAids.TipShare * DriverAids.TipAcceleration(gravity, _longitudinalReach, Height) / n
            : float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            var w = wheels[i];
            var control = _wheelControls[i];
            if (Steering.Steers(w))
            {
                float step = w.SteerRate * dt * (control.SteeringRatePercent / 100);
                steer[i] = Math.Clamp(steer[i] + Math.Clamp(_targets[i] - steer[i], -step, step), -w.SteerLimit, w.SteerLimit);
            }
            else steer[i] = 0;

            var motor = _motors[i];
            Brake[i] = motor is null || control.Mode == WheelMode.Locked ? 0 : brake;
            if (hold && Brake[i] > 0 && motor!.BrakeTorque > 0) ActiveAids |= DriveAids.DownhillHold;
            float wheelCap = control.TorquePercent / 100;
            float cap = wheelCap;
            _unassistedThrottle[i] = 0;
            if (command.Coast || motor is null || control.Mode != WheelMode.Drive || cap == 0)
            {
                SpinTarget[i] = float.NaN;
                Throttle[i] = 0;
                continue;
            }

            // The first full-strength motor command can lift a tiny moon's rover before slip feedback responds.
            // Feed a longitudinal support budget into the traction aid, retaining manual wheel reaction in flight.
            float gravityShare = traction && motor.StallTorque > 0
                ? DriverAids.LightLoadTorqueShare(tipForcePerWheel * w.Wheel.Radius / motor.StallTorque) : 1;
            cap = MathF.Min(cap, gravityShare);

            float t = mode switch
            {
                SteerMode.Spin => MathF.Abs(way) * _drive[i],
                SteerMode.Skid => Math.Clamp(throttle + _drive[i], -1, 1),
                _ => throttle,
            };
            if (setSpeed)
            {
                float top = motor.CruiseSpeed;
                float ratio = Geometry.PathRatio(i, pathCurvature);
                if (skidLimited && command.PowerShare > 0 && setTarget != 0 && _rig.ForwardSpin[i] != 0
                    && ratio != Geometry.PathRatio(i, unassistedSkid)) ActiveAids |= DriveAids.SteeringLimit;
                // Apply the motor's own limit first so partial TRAC still works above cruise speed.
                float wheelSpeed = Math.Clamp(setTarget * ratio / w.Wheel.Radius, -top, top);
                // The traction limit keeps the tread within the best-pulling slip of the ground under it, so a set speed
                // that runs ahead of what the soil gives does not spin the wheels.
                if (traction)
                {
                    float tread = DriverAids.TreadLimit(speed * MathF.Sign(setTarget) * ratio) / w.Wheel.Radius;
                    float adjusted = Assist(wheelSpeed, Math.Clamp(wheelSpeed, -tread, tread), tractionLevel);
                    if (command.PowerShare > 0 && _rig.ForwardSpin[i] != 0 && adjusted != wheelSpeed)
                        ActiveAids |= DriveAids.TractionLimit;
                    wheelSpeed = adjusted;
                }
                SpinTarget[i] = wheelSpeed * _rig.ForwardSpin[i];
                _unassistedThrottle[i] = wheelCap;
                Throttle[i] = Assist(wheelCap, MathF.Min(_traction[i], cap), tractionLevel);
                continue;
            }
            SpinTarget[i] = float.NaN;
            _unassistedThrottle[i] = Math.Clamp(t, -wheelCap, wheelCap) * _rig.ForwardSpin[i];
            if (traction) t *= _traction[i] * gravityShare;
            Throttle[i] = Assist(_unassistedThrottle[i], Math.Clamp(t, -cap, cap) * _rig.ForwardSpin[i], tractionLevel);
        }
    }

    /// <summary>
    /// What wheel <paramref name="i"/> did in the last step, for the traction limit: whether it touched anything and its
    /// slip there.
    /// </summary>
    public void Observe(int i, bool touching, float slip, float dt) =>
        _traction[i] = DriverAids.Traction(_traction[i], slip, touching, dt, _setSpeed ? DriverAids.SetSpeedSlip : DriverAids.TargetSlip);

    private bool _setSpeed;
}
