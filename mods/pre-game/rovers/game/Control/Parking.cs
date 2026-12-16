namespace MeowSci.PreGame.Rovers;

/// <summary>Where a rover stands in docs/rovers/integration.md, "Parking and time compression".</summary>
internal enum ParkState : byte
{
    /// <summary>Switched off: brakes hold, the motors are dead, the clock is never held.</summary>
    Off,

    /// <summary>On and standing: brakes hold themselves; after 1 s still the game puts it on rails.</summary>
    Idle,

    /// <summary>On and moving or driven: simulated in full, the clock held to the driving pace.</summary>
    Moving,
}

/// <summary>What one solved physics step says about a rover, for <see cref="Parking"/>.</summary>
internal readonly record struct ParkingInput(bool PowerOn, bool Driven, float Speed, float AngularSpeed, int WheelsTouching, int Wheels, float Dt);

/// <summary>
/// The parking state machine (docs/rovers/integration.md, "Parking and time compression"): at rest (all speeds below
/// 0.02 m/s and 0.02 rad/s for 1 s, enough wheels touching) a rover nobody drives is parked; one that creeps on the
/// ground under 0.5 m/s for 10 s of game time is parked too. Parked means the game puts it on rails, so no physics is
/// skipped. Game free, allocates nothing: stepped on the physics worker after each solved step.
/// </summary>
internal sealed class Parking
{
    public const float StillSpeed = 0.02f, StillTurn = 0.02f, StillSeconds = 1;
    public const float CreepSpeed = 0.5f, CreepSeconds = 10;

    private float _still, _creep;

    public ParkState State { get; private set; } = ParkState.Idle;

    /// <summary>Seconds the rover has stood still (diagnostics).</summary>
    public float StillFor => _still;

    /// <summary>What ended the last still spell: speed, turn rate, wheels touching, and how long it had lasted (diagnostics).</summary>
    public (float Speed, float Turn, int Touching, float After) LastBreak { get; private set; }

    /// <summary>One step; true when the rover should be parked now (put on rails by the game).</summary>
    public bool Update(in ParkingInput input)
    {
        bool touching = input.WheelsTouching >= Needed(input.Wheels);
        bool still = touching && input.Speed < StillSpeed && input.AngularSpeed < StillTurn;
        if (!still && _still > 0) LastBreak = (input.Speed, input.AngularSpeed, input.WheelsTouching, _still);
        _still = still ? _still + input.Dt : 0;
        _creep = touching && input.Speed < CreepSpeed ? _creep + input.Dt : 0;

        if (!input.PowerOn) State = ParkState.Off;
        else State = input.Driven || !still ? ParkState.Moving : ParkState.Idle;

        // A rover told to drive is never parked, even when it is held up against a rock.
        if (input.PowerOn && input.Driven) return false;
        return _still >= StillSeconds || _creep >= CreepSeconds;
    }

    /// <summary>Forgets the timers (taken off rails, rig rebuilt).</summary>
    public void Reset()
    {
        _still = _creep = 0;
    }

    /// <summary>Wheels that must touch for a rover to count as standing: 3, or 2 on a two-wheeler, or all of fewer.</summary>
    public static int Needed(int wheels) => wheels >= 3 ? 3 : Math.Max(wheels, 1);
}

/// <summary>
/// How fast the clock may run for one rover (docs/rovers/integration.md, "Parking and time compression"), game seconds
/// per real second: 10x with drive keys held, 50x on cruise (set speed kept, no key held), free otherwise. Only a rover
/// that is on, near ground and moving holds the clock.
/// </summary>
internal static class DrivePace
{
    public const double KeysPace = 10, CruisePace = 50;

    public static double For(ParkState state, bool nearGround, bool keysHeld) =>
        state == ParkState.Moving && nearGround ? keysHeld ? KeysPace : CruisePace : double.PositiveInfinity;
}
