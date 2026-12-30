using KSA;
using MeowSci.OutOfOptions.Contracts;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Driving, parking, the clock and power, once a frame on the main thread after the solvers' results are applied
/// (docs/rovers/integration.md, "Keys", "Parking and time compression", "Power"). The controlled rover takes the keys
/// and the HUD; every other rover gets "parked" unless a test drives it. One clock hold for all rovers: the slowest
/// pace any rover in use needs, none while all stand, are off or are away from the ground.
/// </summary>
internal sealed class RoverControl(IClockPace clock, Action<string> log)
{
    /// <summary>A step seen this recently (real seconds) counts as the rover being stepped near ground.</summary>
    internal const double StepRecent = 0.5;

    private static RoverControl? _current;

    private IClockHold? _hold;
    private string? _holdReason;
    private string? _reasonId, _reasonText;

    /// <summary>Why the clock is held (the rover that sets the pace), or null.</summary>
    public static string? PaceReason { get; private set; }

    /// <summary>Every rover's set speed to zero (the Mods menu's "Stop all rovers").</summary>
    public static void StopAll()
    {
        CrabAssist.Clear();
        KeyHooks.ClearHudSpin();
        if (RoverSystem.Registry is not { } registry) return;
        foreach (RoverInstance rover in registry.Rovers)
        {
            rover.Keys.Reset();
            rover.Keys.Zero();
        }
    }
    private RoverInstance? _controlled;
    private readonly Dictionary<RoverInstance, DrivePower> _power = new(ReferenceEqualityComparer.Instance);
    private readonly List<RoverInstance> _gone = [];

    /// <summary>The controlled rover and what it takes, for the keys and the HUD; null when no rover is controlled.</summary>
    public static Controlled? Current { get; private set; }

    /// <summary>
    /// The controlled rover the HUD and the rover window show, on the ground and in flight while the rover core is active,
    /// with why it does not drive (<see cref="HudText.Why"/>); null when no rover is controlled.
    /// </summary>
    public static Shown? Showing { get; private set; }

    public sealed record Shown(RoverInstance Rover, HudText.Blocked Why);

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

    /// <summary>Lets go of the clock (Frame threw half-way, review 7): the next good frame takes a hold again if it needs one.</summary>
    public void ReleaseClock()
    {
        CrabAssist.Clear();
        KeyHooks.ClearHudSpin();
        _hold?.Dispose();
        _hold = null;
        _holdReason = null;
        PaceReason = null;
        Pace = double.PositiveInfinity;
    }

    public void Stop()
    {
        CrabAssist.Clear();
        KeyHooks.ClearHudSpin();
        _hold?.Dispose();
        _hold = null;
        _holdReason = null;
        PaceReason = null;
        Current = null;
        Showing = null;
        Pace = double.PositiveInfinity;
        if (_current == this) _current = null;
        KeyHooks.Clear();
        foreach (DrivePower power in _power.Values) power.Release();
        _power.Clear();
    }

    /// <summary>What the controlled rover takes this frame: keys at all (a core, control), the drive keys (on), in the air.</summary>
    public sealed record Controlled(RoverInstance Rover, bool On, bool InAir);

    private static bool UsesRoverControls(RoverInstance rover)
    {
        Vehicle vehicle = rover.Vehicle;
        if (vehicle.IsDisposed || vehicle.ControlConnector != null) return false;
        // KSA represents a reset control point as null. A selected seat or capsule is explicit.
        bool? selectedCore = vehicle.ControlPart is { } part ? RoverCoreModule.Find(part) != null : null;
        return DriveRules.RoverControlActive(rover.Layout.Core >= 0, rover.Layout.OtherControl, selectedCore);
    }

    /// <summary>The controlled rover's take on keys, when <paramref name="vehicle"/> is it and the keys are ours.</summary>
    public static Controlled? Taking(Vehicle vehicle) =>
        // A control-point event may have been applied since the last joined frame.
        Current is { } c && c.Rover.Vehicle == vehicle && vehicle == Program.ControlledVehicle
            && UsesRoverControls(c.Rover) ? c : null;

    /// <summary>One frame: keys and HUD to commands, parking flags, power, and the clock's hold.</summary>
    private double? _lastNow;

    public void Frame(RoverRegistry registry)
    {
        var vessel = Program.ControlledVehicle is { } vehicle ? registry.Find(vehicle) : null;
        var controlled = vessel != null && UsesRoverControls(vessel) ? vessel : null;
        if (!ReferenceEquals(controlled, _controlled))
        {
            // Both a vessel switch and a handoff to flight controls end held inputs.
            RoverHud.Clicked = null;
            KeyHooks.Clear();
            CrabAssist.Clear();
            _controlled = controlled;
        }
        bool inputAllowed = KeyHooks.CanDrive;
        if (!inputAllowed)
        {
            KeyHooks.Clear();
            CrabAssist.Clear();
        }

        KeyHooks.RefreshHudSpin();
        float dt = (float)Math.Clamp(Program.GetPlayerDeltaTime(), 0, 0.25);
        double now = Universe.GetElapsedSeconds();
        double real = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        var (toggle, zero, steps) = KeyHooks.TakeOneShots();
        Controlled? current = null;
        Shown? showing = null;
        double pace = double.PositiveInfinity;
        RoverInstance? slowest = null;

        RoverSystem.Service?.Frame();
        double gameDt = _lastNow is double last && now > last ? Math.Min(now - last, 3600) : 0;
        _lastNow = now;
        foreach (RoverInstance rover in registry.Rovers)
        {
            // Saved settings wait for the rig (a loaded rover has none until its bubble is built).
            if (rover.CanSolve) RoverSaves.ApplyPending(rover);
            if (rover.Latest is { } seen && float.IsFinite(seen.ForwardSpeed)) rover.Distance += Math.Abs(seen.ForwardSpeed) * gameDt;
            bool mine = ReferenceEquals(rover, controlled);
            // Switching vessels preserves sticky speed. Handing this vessel to a flight controller ends it.
            bool hasControl = (mine || !ReferenceEquals(rover, vessel)) && rover.Layout.Core >= 0
                && !rover.Vehicle.IsDisposed && rover.Vehicle.IsControllable;
            bool canDrive = hasControl && rover.CanSolve;
            DrivePower power = PowerOf(rover);
            power.Frame(rover);
            // T works on a rover the solver gave up on, too: off and on again lets it try once more.
            if (mine && toggle && CrabAssist.Direction(rover) == 0 && hasControl && (canDrive || rover.SwitchedOff))
            {
                rover.PowerOn = !rover.PowerOn;
                if (rover.PowerOn) rover.ClearFault();
            }

            RoverSnapshot? snap = rover.Latest;
            // A rover seen for the first time (just loaded or built) counts its wait for a step from now, so "not stepped yet"
            // never reads as "off the ground for long" and its saved set speed is kept (save scenario, after a load).
            DriveRules.SinceStep(ref rover.SeenStepReal, real);
            bool newStep = snap != null && snap.Step != rover.SeenStep;
            if (newStep)
            {
                rover.SeenStep = snap!.Step;
                rover.SeenStepReal = real;
                rover.WakeInputUntil = double.NegativeInfinity;
            }
            bool onRails = rover.UpdateOnRails(real - rover.SeenStepReal);
            // Off the ground for long (flying, in orbit, carried with its wheels in the air): the craft's keys are its own.
            rover.OnWheels = DriveRules.OnWheels(rover.OnWheels, newStep ? snap!.WheelsTouching : -1, ref rover.AirSince, now, onRails,
                real - rover.SeenStepReal, rover.NearGround);
            bool stepped = real - rover.SeenStepReal < StepRecent && rover.NearGround && !onRails;
            // A deliberate wake can precede the first fresh ground sample by a frame at high time compression.
            bool waking = real < rover.WakeInputUntil;
            bool inAir = !onRails && (snap == null || snap.WheelsTouching == 0 || (!stepped && !waking));

            // The set speed goes to zero when the rover is off, loses power or control, or no longer stands on its wheels.
            // A rover without a rig yet (just loaded) keeps it.
            bool on = rover.PowerOn && !power.Out;
            if (DriveRules.ResetSetSpeed(on, !hasControl, rover.OnWheels, rover.CanSolve)) rover.Keys.Reset();
            bool drives = on && canDrive && rover.OnWheels;

            bool scripted = rover.IsScripted(now);
            bool keysHere = DriveRules.TakesKeys(mine, rover.Layout.Core >= 0, rover.CanSolve, hasControl, on, rover.OnWheels);
            // Readers can keep these immutable records across a frame. Reuse them while the published state is the same.
            if (mine && canDrive && rover.OnWheels)
                current = Current is { } previous && ReferenceEquals(previous.Rover, rover)
                    && previous.On == on && previous.InAir == inAir ? previous : new Controlled(rover, on, inAir);
            // The game refuses every command to an uncrewed rover without signal and leaves it only its SAS hold: our keys
            // then do nothing, and the HUD says so. The game's comms rule stands.
            if (mine && rover.Rig != null)
            {
                ControlAuthority authority = rover.Vehicle.Authority;
                bool signalLost = authority == ControlAuthority.NoSignal;
                HudText.Blocked why = HudText.Why(power.Out, signalLost, rover.Vehicle.IsControllable,
                    rover.PowerOn && !rover.SwitchedOff, rover.OnWheels);
                showing = Showing is { } previousShown && ReferenceEquals(previousShown.Rover, rover)
                    && previousShown.Why == why ? previousShown : new Shown(rover, why);
            }
            if (mine && (!keysHere || inAir)) KeyHooks.ClearHudSpin();
            DriveKey held = keysHere && !inAir ? KeyHooks.Held : DriveKey.None;
            DriveCommand? crab = mine ? CrabAssist.Frame(rover, keysHere && inputAllowed && !scripted && Universe.SimulationSpeed > 0,
                onRails || stepped, held, dt) : null;
            if (keysHere && crab == null)
            {
                if (zero) rover.Keys.Zero();
                if (steps != 0) rover.Keys.Step(steps, rover.TopSpeed);
                if (RoverHud.Clicked is { } clicked) rover.Keys.SetFromMouse(clicked, rover.TopSpeed);
            }
            if (mine && !keysHere) KeyHooks.Clear();
            bool keysDrive = crab != null || (held & DriveKey.Driving) != 0;
            bool cruising = false;
            if (!scripted)
            {
                // Only the controlled rover takes keys. Sticky keeps its target when switching vessels, Car coasts.
                DriveKey mine2 = DriveKeys.MapSteer(held, rover.SteerKeys);
                bool stationary = keysHere && inputAllowed && !inAir && (onRails ||
                    (snap is { } sample && sample.Velocity.LengthSquared() < Parking.StillSpeed * Parking.StillSpeed
                        && sample.AngularSpeed < Parking.StillTurn));
                DriveCommand command = crab ?? (drives
                    ? rover.Keys.Command(mine2, dt, rover.TopSpeed, rover.Assists, rover.SpeedChange, snap?.ForwardSpeed ?? 0, stationary)
                    : RoverInstance.Parked);
                rover.Submit(command, scripted: false);
                cruising = command.HasTargetSpeed && command.TargetSpeed != 0;
                rover.Driven = keysDrive || cruising;
            }
            else rover.Driven = rover.ScriptDrives(now);

            // Keys or a set speed on a parked rover take it off rails, where the game simulates it (its bubble).
            if (DriveRules.WakeFromRails(onRails, rover.Vehicle.TryGetClutterStatics(out _, out _),
                    keysDrive, cruising, rover.Driven))
            {
                rover.Vehicle.TakeOffRails();
                rover.Parking.Reset();
                rover.SeenStepReal = real;
                rover.WakeInputUntil = real + StepRecent;
            }

            // In use: driven (keys, a set speed, a test) or still rolling at creep speed or more. A rover left standing
            // that only trembles under 0.5 m/s holds nothing; it parks by the creep rule (integration.md, "Parking").
            bool inUse = rover.Driven || (snap?.Velocity.Length() ?? 0) >= Parking.CreepSpeed;
            double own = double.PositiveInfinity;
            if (on && snap != null && inUse) own = DrivePace.For(snap.Park, stepped, keysDrive);
            // Keys on a rover that has not stepped yet (just off rails): held from this frame, so no step runs unheld.
            if (keysDrive || (cruising && !stepped && rover.Vehicle.HasPhysicsBubble))
                own = Math.Min(own, keysDrive ? DrivePace.KeysPace : DrivePace.CruisePace);
            // Fine parking needs the same creep speed on screen even if the player left time compression selected.
            if (crab != null) own = Math.Min(own, 1);
            if (own < pace)
            {
                pace = own;
                slowest = rover;
            }
        }
        if (current == null) { CrabAssist.Clear(); KeyHooks.ClearHudSpin(); }
        RoverHud.Clicked = null;
        Current = current;
        Showing = showing;
        BoulderNotice(current);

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
        // One hold for all rovers at the lowest pace; its reason names the rover that sets it.
        // Built only when the rover that sets it changes, so a drive allocates nothing per frame (P4).
        if (slowest != null && !ReferenceEquals(slowest.Vehicle.Id, _reasonId))
        {
            _reasonId = slowest.Vehicle.Id;
            _reasonText = $"rover {_reasonId} is driving";
        }
        string? reason = slowest == null ? null : _reasonText;
        PaceReason = double.IsFinite(pace) ? reason : null;
        if (double.IsFinite(pace) && reason != _holdReason)
        {
            _hold?.Dispose();
            _hold = clock.Hold(reason!);
            _holdReason = reason;
        }
        if (double.IsFinite(pace)) _hold!.MaximumPace = pace;
        else if (_hold != null)
        {
            _hold.Dispose();
            _hold = null;
            _holdReason = null;
        }
    }

    private bool _boulderNoticed;

    /// <summary>
    /// Once a session, the first time a rover is driven while the game's ground clutter collisions are off: boulders are
    /// not solid for it, and where to switch them on. The mod never changes the setting itself.
    /// </summary>
    private void BoulderNotice(Controlled? current)
    {
        if (_boulderNoticed || current is not { On: true } || GameSettings.Current.Simulation.GroundClutterCollisions) return;
        _boulderNoticed = true;
        BoulderNotices++;
        KSA.TimedAlert.Create("Boulder collisions off. See Out of Alignment Rovers > World.",
            new Brutal.Numerics.byte4(255, 200, 60, 255), 12);
        Log("boulder collisions are off: told the player");
    }

    /// <summary>Times the boulder notice was shown (harness).</summary>
    public static int BoulderNotices { get; private set; }

    private DrivePower PowerOf(RoverInstance rover)
    {
        if (!_power.TryGetValue(rover, out DrivePower? power)) _power[rover] = power = new DrivePower();
        return power;
    }

    /// <summary>The power state of a rover, for rover.state and the HUD.</summary>
    public DrivePower? PowerFor(RoverInstance rover) => _power.GetValueOrDefault(rover);

    public static DrivePower? PowerOfRover(RoverInstance rover) => _current?.PowerFor(rover);
}
