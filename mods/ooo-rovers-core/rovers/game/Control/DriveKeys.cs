using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>What A and D do, the player's choice in the rover window (saved with the rover).</summary>
internal enum SteerKeys : byte { Steer, Crab, Spin }

/// <summary>Sticky holds the W/S target. Car disengages the motors when the keys are released.</summary>
internal enum DriveMode : byte { Sticky, Car }

/// <summary>The drive keys held, as one set (docs/rovers/integration.md, "Keys").</summary>
[Flags]
internal enum DriveKey : ushort
{
    None = 0,
    Up = 1,            // W (Forward)
    Down = 2,          // S (Backward)
    Left = 4,          // A
    Right = 8,         // D
    CrabLeft = 16,     // Q (RollLeft)
    CrabRight = 32,    // E (RollRight)
    SpinLeft = 64,     // J (TranslateLeft)
    SpinRight = 128,   // L (TranslateRight)
    Lower = 256,       // I (TranslateDown)
    Higher = 512,      // K (TranslateUp)
    Brake = 1024,      // Space
    Fast = 2048,       // Left Shift

    /// <summary>Keys that drive: while one is held the rover counts as driven by hand (clock at most 10x).</summary>
    Driving = Up | Down | Left | Right | CrabLeft | CrabRight | SpinLeft | SpinRight | Brake,
}

/// <summary>
/// A key-up ends the action its physical key started, even after Shift, the binding or UI focus has changed.
/// KSA action events (including vehicle.input) can also hold a command independently of a physical key.
/// </summary>
internal sealed class HeldDriveKeys
{
    private readonly Dictionary<int, DriveKey> _pressed = new(12);
    private DriveKey _actions;
    private DriveKey _hudSpin;

    public DriveKey Held
    {
        get
        {
            DriveKey held = _actions | _hudSpin;
            foreach (var pair in _pressed) held |= pair.Value;
            return held;
        }
    }

    public void Press(int key, DriveKey command) => _pressed[key] = command;
    public void Release(int key) => _pressed.Remove(key);
    public bool Has(int key) => _pressed.ContainsKey(key);
    public void Action(DriveKey command, bool press) =>
        _actions = press ? _actions | command : _actions & ~command;

    // Independent source: releasing a HUD button must not release J/L or a held KSA action.
    public DriveKey HudSpin => _hudSpin;
    public void SetHudSpin(DriveKey held) => _hudSpin = held & (DriveKey.SpinLeft | DriveKey.SpinRight);

    public void Clear()
    {
        _pressed.Clear();
        _actions = _hudSpin = DriveKey.None;
    }
}

/// <summary>
/// One rover's driving state from the keys and the HUD: the set speed (docs/rovers/integration.md, "Keys"), steering,
/// crab, turning on the spot and ride height ramped as the keys are held, turned into a <see cref="DriveCommand"/>
/// every frame. The set speed belongs to the rover. In Car the W/S target lasts only as long as either key
/// is held. Explicit speed-bar, H/N and stop commands still work until W/S takes over. Game free, main thread.
/// </summary>
internal sealed class DriveKeys
{
    /// <summary>Steering and crab reach full in this long, and come back as fast.</summary>
    public const float SteerSeconds = 0.25f;

    /// <summary>H and N change the set speed by this much, m/s.</summary>
    public const float SpeedStep = 0.5f;

    /// <summary>Motor power share without Shift.</summary>
    public const float NormalPower = 0.6f;

    /// <summary>Ride height moves this much of its range a second while I or K is held.</summary>
    public const float RideRate = 1f;

    private float _pause, _steer, _crab, _ride, _atZero;
    private bool _pedal, _explicitTarget = true, _brakeHeld;
    private DriveMode _mode = DriveMode.Car;

    public DriveMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            _brakeHeld = false;
            ClearSpeed();
        }
    }

    public bool Coasting { get; private set; }

    /// <summary>Seconds the set speed last held at zero, W or S held, before it moved on.</summary>
    public float LastZeroWait { get; private set; }

    /// <summary>The set speed, m/s along the rover, negative backward.</summary>
    public float SetSpeed { get; private set; }

    /// <summary>The limit set in the window, m/s, 0 for none.</summary>
    public float Limit { get; set; }

    /// <summary>Steering in [-1, 1] as ramped (negative left).</summary>
    public float Steer => _steer;

    public float Crab => _crab;

    public float RideHeight => _ride;

    /// <summary>The highest set speed allowed: what the motors turn the wheels at, or the window's limit.</summary>
    public float Top(float motorTop) => Limit > 0 ? MathF.Min(motorTop, Limit) : MathF.Max(motorTop, 0);

    private void ClearSpeed()
    {
        SetSpeed = 0;
        _pause = _atZero = 0;
        _pedal = _explicitTarget = Coasting = false;
    }

    /// <summary>An explicit stop (X or Stop All) also holds in Car until W or S is pressed.</summary>
    public void Zero()
    {
        ClearSpeed();
        _explicitTarget = true;
    }

    /// <summary>Everything back to rest: set speed, steering, crab (keeps the ride height, which is a setting).</summary>
    public void Reset()
    {
        Zero();
        _brakeHeld = false;
        _steer = _crab = 0;
    }

    /// <summary>H (+1) or N (-1): the next step of 0.5 m/s that way; it stops at zero on the way through.</summary>
    public void Step(int way, float motorTop)
    {
        float current = SetSpeed;
        float next = way > 0 ? MathF.Floor(current / SpeedStep + 1e-3f) * SpeedStep + SpeedStep
            : MathF.Ceiling(current / SpeedStep - 1e-3f) * SpeedStep - SpeedStep;
        if (current != 0 && MathF.Sign(next) != MathF.Sign(current)) next = 0;
        SetFromMouse(next, motorTop);
    }

    /// <summary>Settings from a save: set speed and ride height (integration.md, "Saving").</summary>
    public void Restore(float setSpeed, float rideHeight)
    {
        Zero();
        _brakeHeld = false;
        if (Mode == DriveMode.Sticky && float.IsFinite(setSpeed)) SetSpeed = setSpeed;
        _ride = float.IsFinite(rideHeight) ? Math.Clamp(rideHeight, -1, 1) : 0;
    }

    /// <summary>The HUD's bar or brake button: apply the requested speed immediately.</summary>
    public void SetFromMouse(float speed, float motorTop)
    {
        float top = Top(motorTop);
        ClearSpeed();
        _explicitTarget = true;
        SetSpeed = float.IsFinite(speed) ? Math.Clamp(speed, -top, top) : 0;
    }

    /// <summary>
    /// Moves the ramps by <paramref name="dt"/> real seconds with <paramref name="held"/> and gives the command for the
    /// next physics steps. <paramref name="motorTop"/> is <see cref="SetSpeed.Top"/> of the rover's rig.
    /// </summary>
    public DriveCommand Command(DriveKey held, float dt, float motorTop, AidSettings? assists = null,
        float change = float.NaN, float forwardSpeed = 0, bool stationary = false)
    {
        float top = Top(motorTop);
        bool fast = (held & DriveKey.Fast) != 0;
        bool brake = (held & DriveKey.Brake) != 0;
        float spin = Way(held, DriveKey.SpinRight, DriveKey.SpinLeft);
        bool pedal = Mode == DriveMode.Car && (held & (DriveKey.Up | DriveKey.Down)) != 0;
        if (Mode == DriveMode.Car && _brakeHeld && !brake && stationary && !pedal && spin == 0) Zero();
        _brakeHeld = brake;
        if (brake || spin != 0) ClearSpeed();
        else if (Mode == DriveMode.Car && !pedal && !_explicitTarget)
        {
            ClearSpeed();
            Coasting = true;
        }
        else
        {
            if (pedal && !_pedal)
            {
                // Re-engage at the actual speed, so S after a forward coast slows the rover before reversing.
                ClearSpeed();
                if (float.IsFinite(forwardSpeed) && MathF.Abs(forwardSpeed) >= Parking.StillSpeed)
                    SetSpeed = Math.Clamp(forwardSpeed, -top, top);
            }
            _pedal = pedal;
            float before = SetSpeed;
            SetSpeed = StepAt(SetSpeed, (held & DriveKey.Up) != 0, (held & DriveKey.Down) != 0, fast, top, dt, change, ref _pause);
            // How long the set speed last stayed at zero with W or S held (the wait at zero, checked in the game).
            if (before == 0 && SetSpeed == 0 && (held & (DriveKey.Up | DriveKey.Down)) != 0) _atZero += dt;
            else if (before == 0 && SetSpeed != 0) { LastZeroWait = _atZero; _atZero = 0; }
            else if (SetSpeed != 0) _atZero = 0;
        }

        float rate = dt / SteerSeconds;
        _steer = Toward(_steer, Way(held, DriveKey.Right, DriveKey.Left), rate);
        _crab = Toward(_crab, Way(held, DriveKey.CrabRight, DriveKey.CrabLeft), rate);
        float ride = Way(held, DriveKey.Higher, DriveKey.Lower);
        if (ride != 0) _ride = Math.Clamp(_ride + ride * RideRate * dt, -1, 1);

        // Left Shift: full power with the traction limit off, wheelspin allowed (integration.md, "Keys").
        var aids = assists ?? AidSettings.Default;
        if (fast) aids = aids.WithLevel(DriveAids.TractionLimit, 0);
        return new DriveCommand(0, brake ? 1 : 0, _steer, _crab, spin, _ride, Limit, fast ? 1 : NormalPower,
            aids, Coasting ? float.NaN : SetSpeed) { Coast = Coasting };
    }

    /// <summary>
    /// <see cref="Physics.SetSpeed.Step"/> at the motors' speed change, m/s per second (NaN: <see cref="Physics.SetSpeed.DefaultRate"/>);
    /// the wait at zero on real time. A set speed above a lowered top comes down at that change.
    /// </summary>
    public static float StepAt(float current, bool up, bool down, bool fast, float top, float dt, float change, ref float pause)
    {
        top = MathF.Max(top, 0);
        if (!float.IsFinite(change) || change <= 0) change = Physics.SetSpeed.DefaultRate;
        if (MathF.Abs(current) > top)
        {
            float down1 = MathF.Max(MathF.Abs(current) - change * dt, top);
            return MathF.CopySign(down1, current);
        }
        return Physics.SetSpeed.Step(current, up, down, fast, top, change, dt, ref pause);
    }

    /// <summary>A and D as the chosen steering mode: crab (as Q and E) or turn on the spot (as J and L).</summary>
    public static DriveKey MapSteer(DriveKey held, SteerKeys mode)
    {
        if (mode == SteerKeys.Steer) return held;
        DriveKey left = mode == SteerKeys.Crab ? DriveKey.CrabLeft : DriveKey.SpinLeft;
        DriveKey right = mode == SteerKeys.Crab ? DriveKey.CrabRight : DriveKey.SpinRight;
        DriveKey mapped = held & ~(DriveKey.Left | DriveKey.Right);
        if ((held & DriveKey.Left) != 0) mapped |= left;
        if ((held & DriveKey.Right) != 0) mapped |= right;
        return mapped;
    }

    private static float Way(DriveKey held, DriveKey plus, DriveKey minus) =>
        ((held & plus) != 0 ? 1 : 0) - ((held & minus) != 0 ? 1 : 0);

    private static float Toward(float value, float target, float step) =>
        value + Math.Clamp(target - value, -step, step);
}
