using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>A momentary request from the rover HUD. The normal steering actuators and tire solver execute it.</summary>
internal static class CrabAssist
{
    internal const float CrawlSpeed = .20f;
    private const float Overspeed = .35f, Ramp = .4f, Aligned = .009f;
    private static RoverInstance? _ready, _owner;
    private static RoverRig? _rig;
    private static long _startStep;
    private static bool _held;
    private static float _speed;
    private static int _direction;
    internal enum Blocked { None, Input, Ground, Chassis, Speed, Steering, Locked, Drive, Moving, Command }
    internal static Blocked Why { get; private set; }

    public static bool Ready(RoverInstance rover) => ReferenceEquals(_ready, rover);
    public static int Direction(RoverInstance rover) => ReferenceEquals(_owner, rover) ? _direction : 0;
    public static float Speed(RoverInstance rover) => Direction(rover) == 0 ? 0 : _speed;

    public static void Hold(RoverInstance rover, int direction, bool pressed)
    {
        if (pressed && Ready(rover) && _owner == null && rover.Latest is { } snap)
        {
            _owner = rover;
            _rig = rover.Rig;
            _startStep = snap.Step;
            _direction = direction;
        }
        if (Direction(rover) == direction) _held = true;
    }

    public static void Cancel()
    {
        _owner = null;
        _rig = null;
        _held = false;
        _speed = 0;
    }

    public static void Clear()
    {
        Cancel();
        _ready = null;
        Why = Blocked.Input;
    }

    public static DriveCommand? Frame(RoverInstance rover, bool allowed, bool grounded, DriveKey keys, float dt)
    {
        RoverSnapshot? snap = rover.Latest;
        RoverRig? rig = rover.Rig;
        float top = MathF.Min(rover.Keys.Top(rover.TopSpeed), CrawlSpeed);
        Blocked why = !allowed ? Blocked.Input : !grounded ? Blocked.Ground : !(top > 0) ? Blocked.Speed
            : snap is { ChassisContact: true } ? Blocked.Chassis
            : snap is not { Solved: true } || rig == null || snap.WheelsTouching != rig.WheelCount ? Blocked.Ground : Blocked.None;
        float angle = why == Blocked.None ? CommonAngle(rover, rig!, out why) : 0;
        bool still = angle > 0 && IsStill(snap!, rig!);
        _ready = still && rover.Keys.SetSpeed == 0 && (keys & (DriveKey.Driving & ~DriveKey.Brake)) == 0 ? rover : null;
        Why = why != Blocked.None ? why : !still ? Blocked.Moving : !Ready(rover) ? Blocked.Command : Blocked.None;

        if (Direction(rover) == 0) return null;
        bool continuing = _held;
        _held = false;
        if (!continuing || angle == 0 || rig != _rig || (_startStep == snap!.Step && !still)
            || !(snap.Velocity.LengthSquared() < Overspeed * Overspeed) || !(snap.AngularSpeed < .2f))
        {
            Cancel();
            return null;
        }

        // Wake parked rovers with the brakes on and wait for a new pose before giving the motors a target.
        float target = -_direction * angle;
        bool aligned = snap.Step != _startStep;
        foreach (float steer in snap.Steer)
            aligned &= MathF.Abs(steer - target) <= Aligned;
        if (!aligned || (_speed == 0 && !still))
        {
            _speed = 0;
            return new DriveCommand(0, 1, 0, _direction, 0, rover.Keys.RideHeight, top, 0, rover.Assists) { Coast = true };
        }
        _speed = MathF.Min(top, _speed + Ramp * dt);
        return new DriveCommand(0, 0, 0, _direction, 0, rover.Keys.RideHeight, top, DriveKeys.NormalPower, rover.Assists, _speed)
            { CrabPathSpeed = true };
    }

    private static float CommonAngle(RoverInstance rover, RoverRig rig, out Blocked why)
    {
        float angle = float.PositiveInfinity;
        bool driven = false;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            var wheel = rig.Wheels[i];
            var setting = rover.GetWheelControl(i);
            if (setting.Mode == WheelMode.Locked)
            {
                why = Blocked.Locked;
                return 0;
            }
            if (!setting.Steering || wheel.SteerRate <= 0 || wheel.SteerLimit <= 0)
            {
                why = Blocked.Steering;
                return 0;
            }
            angle = MathF.Min(angle, wheel.SteerLimit);
            driven |= wheel.Motor != null && setting.Mode == WheelMode.Drive && setting.TorquePercent > 0;
        }
        why = driven ? Blocked.None : Blocked.Drive;
        return driven ? angle : 0;
    }

    private static bool IsStill(RoverSnapshot snap, RoverRig rig)
    {
        if (!(snap.Velocity.LengthSquared() < Parking.StillSpeed * Parking.StillSpeed) || !(snap.AngularSpeed < Parking.StillTurn))
            return false;
        for (int i = 0; i < rig.WheelCount; i++)
            if (!(MathF.Abs(snap.SpinRate[i]) * rig.Wheels[i].Wheel.Radius < Parking.StillSpeed)) return false;
        return true;
    }
}
