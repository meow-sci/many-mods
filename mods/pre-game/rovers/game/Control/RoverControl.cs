using Brutal.ImGuiApi;
using KSA;
using MeowSci.PreGame.Contracts;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// Driving, parking, the clock and power, once a frame on the main thread after the solvers' results are applied
/// (docs/rovers/integration.md, "Keys", "Parking and time compression", "Power"). The controlled rover takes the keys
/// and the HUD; every other rover gets "parked" unless a test drives it. One clock hold for all rovers: the slowest
/// pace any rover in use needs, none while all stand, are off or are away from the ground.
/// </summary>
internal sealed class RoverControl(IClockPace clock, Action<string> log)
{
    /// <summary>A step seen this recently (real seconds) counts as the rover being stepped near ground.</summary>
    private const double StepRecent = 0.5;

    private static RoverControl? _current;

    private IClockHold? _hold;
    private Vehicle? _controlled;
    private readonly Dictionary<RoverInstance, DrivePower> _power = new(ReferenceEqualityComparer.Instance);
    private readonly List<RoverInstance> _gone = [];

    /// <summary>The controlled rover and what it takes, for the keys and the HUD; null when no rover is controlled.</summary>
    public static Controlled? Current { get; private set; }

    /// <summary>Faults caught in the key hooks and the frame, for rover.state.</summary>
    public static int Faults { get; private set; }
    public static string? LastFault { get; private set; }

    /// <summary>The pace this frame asked for (infinity when free) and why, for rover.state.</summary>
    public static double Pace { get; private set; } = double.PositiveInfinity;

    public static void Fault(Exception ex)
    {
        if (Faults++ == 0) _current?.Log($"control: {ex}");
        LastFault = ex.Message;
    }

    private void Log(string line) => log("rovers: " + line);

    public void Start()
    {
        _current = this;
        KeyHooks.Resolve();
        KeyHooks.Clear();
    }

    public void Stop()
    {
        _hold?.Dispose();
        _hold = null;
        Current = null;
        Pace = double.PositiveInfinity;
        if (_current == this) _current = null;
        KeyHooks.Clear();
        foreach (DrivePower power in _power.Values) power.Release();
        _power.Clear();
    }

    /// <summary>What the controlled rover takes this frame: keys at all (a core, control), the drive keys (on), in the air.</summary>
    public sealed record Controlled(RoverInstance Rover, bool On, bool InAir);

    /// <summary>The controlled rover's take on keys, when <paramref name="vehicle"/> is it and the keys are ours.</summary>
    public static Controlled? Taking(Vehicle vehicle) => Current is { } c && c.Rover.Vehicle == vehicle ? c : null;

    /// <summary>One frame: keys and HUD to commands, parking flags, power, and the clock's hold.</summary>
    public void Frame(RoverRegistry registry)
    {
        Vehicle? controlled = Program.ControlledVehicle;
        if (!ReferenceEquals(controlled, _controlled))
        {
            // Another vehicle taken: the rover left behind stops and parks.
            if (_controlled != null && registry.Find(_controlled) is { } left) left.Keys.Reset();
            KeyHooks.Clear();
            _controlled = controlled;
        }
        if (!Program.IsControlledVehicleActive || ImGui.GetIO().WantCaptureKeyboard) KeyHooks.Clear();

        float dt = (float)Math.Clamp(Program.GetPlayerDeltaTime(), 0, 0.25);
        double now = Universe.GetElapsedSeconds();
        double real = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        var (toggle, zero, steps) = KeyHooks.TakeOneShots();
        DriveKey held = KeyHooks.Held;
        Controlled? current = null;
        double pace = double.PositiveInfinity;

        foreach (RoverInstance rover in registry.Rovers)
        {
            bool mine = ReferenceEquals(rover.Vehicle, controlled);
            bool canDrive = rover.Layout.Core >= 0 && rover.CanSolve && !rover.Vehicle.IsDisposed && rover.Vehicle.IsControllable;
            DrivePower power = PowerOf(rover);
            power.Frame(rover);
            if (mine && canDrive && toggle) rover.PowerOn = !rover.PowerOn;

            RoverSnapshot? snap = rover.Latest;
            if (snap != null && snap.Step != rover.SeenStep)
            {
                rover.SeenStep = snap.Step;
                rover.SeenStepReal = real;
            }
            bool stepped = real - rover.SeenStepReal < StepRecent && rover.NearGround && !rover.Vehicle.Situation.IsOnRails();
            bool inAir = snap != null && snap.WheelsTouching == 0 && !rover.Vehicle.Situation.IsOnRails() && stepped;

            // The set speed goes to zero when the rover is off, loses power or control, or nobody drives it.
            bool on = rover.PowerOn && !power.Out;
            if (!on || !canDrive || !mine) rover.Keys.Reset();

            bool scripted = rover.IsScripted(now);
            bool keysHere = mine && canDrive && on;
            if (mine && canDrive) current = new Controlled(rover, on, inAir);
            if (keysHere)
            {
                if (zero) rover.Keys.Zero();
                if (steps != 0) rover.Keys.Step(steps, rover.TopSpeed);
                if (RoverHud.Clicked is { } clicked) rover.Keys.SetFromMouse(clicked, rover.TopSpeed);
            }
            bool keysDrive = keysHere && (held & DriveKey.Driving) != 0;
            if (!scripted)
            {
                DriveCommand command = keysHere ? rover.Keys.Command(held, dt, rover.TopSpeed) : RoverInstance.Parked;
                rover.Submit(command, scripted: false);
                rover.Driven = keysHere && (keysDrive || rover.Keys.SetSpeed != 0);
            }
            else rover.Driven = rover.ScriptDrives(now);

            // Keys on a parked rover take it off rails.
            if ((keysDrive || (keysHere && rover.Keys.SetSpeed != 0)) && rover.Vehicle.Situation.IsOnRails())
            {
                rover.Vehicle.TakeOffRails();
                rover.Parking.Reset();
            }

            // In use: driven (keys, a set speed, a test) or still rolling at creep speed or more. A rover left standing
            // that only trembles under 0.5 m/s holds nothing; it parks by the creep rule (integration.md, "Parking").
            bool inUse = rover.Driven || (snap?.Velocity.Length() ?? 0) >= Parking.CreepSpeed;
            if (on && snap != null && inUse) pace = Math.Min(pace, DrivePace.For(snap.Park, stepped, keysDrive));
            // Keys on a rover that has not stepped yet (just off rails): held from this frame, so no step runs unheld.
            if (keysDrive || (keysHere && rover.Keys.SetSpeed != 0 && !stepped))
                pace = Math.Min(pace, keysDrive ? DrivePace.KeysPace : DrivePace.CruisePace);
        }
        RoverHud.Clicked = null;
        Current = current;

        // Rovers gone from the registry give their consumers back.
        _gone.Clear();
        foreach (RoverInstance rover in _power.Keys)
            if (registry.Find(rover.Vehicle) != rover) _gone.Add(rover);
        foreach (RoverInstance rover in _gone)
        {
            _power[rover].Release();
            _power.Remove(rover);
        }

        Pace = pace;
        if (double.IsFinite(pace)) (_hold ??= clock.Hold("a rover is driving")).MaximumPace = pace;
        else if (_hold != null)
        {
            _hold.Dispose();
            _hold = null;
        }
    }

    private DrivePower PowerOf(RoverInstance rover)
    {
        if (!_power.TryGetValue(rover, out DrivePower? power)) _power[rover] = power = new DrivePower();
        return power;
    }

    /// <summary>The power state of a rover, for rover.state and the HUD.</summary>
    public DrivePower? PowerFor(RoverInstance rover) => _power.GetValueOrDefault(rover);

    public static DrivePower? PowerOfRover(RoverInstance rover) => _current?.PowerFor(rover);
}
