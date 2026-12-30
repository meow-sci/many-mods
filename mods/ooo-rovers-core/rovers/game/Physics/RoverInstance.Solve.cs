using System.Diagnostics;
using System.Numerics;
using BepuPhysics;
using BepuUtilities;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

internal sealed partial class RoverInstance
{
    /// <summary>Steps in a row the solver may fail before the rover is switched off (docs/rovers/physics.md, "Failed steps").</summary>
    public const int FailuresToSwitchOff = 10;

    /// <summary>What a rover does when nobody drives it: brakes held (docs/rovers/integration.md, "Parking": Off).</summary>
    public static readonly DriveCommand Parked = new(0, 1, 0, 0, 0, 0, 0, 1, DriveAids.All);

    // The rig and its solver, made together on the main thread; the worker reads the reference once a step.
    private sealed class Rigged(RoverRig rig, RigLayout layout, RoverSolver solver, Vector3 centreOfMass, Celestial? body, string[] warnings, uint[] ids)
    {
        public readonly uint[] Ids = ids;
        public readonly RoverRig Rig = rig;
        public readonly RigLayout Layout = layout;
        public readonly RoverSolver Solver = solver;
        public readonly StepReport Report = new(rig);
        public readonly RoverSnapshot[] Snapshots = [new(rig.WheelCount, rig.CoordCount), new(rig.WheelCount, rig.CoordCount)];

        /// <summary>The main thread's copy of the latest step, taken while the workers are idle.</summary>
        public readonly RoverSnapshot Shown = new(rig.WheelCount, rig.CoordCount);
        public readonly RigPose Pose = new(rig);
        public readonly ContactListener Listener = new(rig.WheelCount);
        public PosePlan? Looks;
        public int WheelVersion = -1;
        public int MotorVersion = -1;
        public readonly Vector3 CentreOfMass = centreOfMass;
        public readonly Celestial? Body = body;
        public readonly string[] Warnings = warnings;
        public int Next;
    }

    private Rigged? _rigged;
    private bool _rigWanted;
    private RoverSnapshot? _latest;
    private DriveCommand _command = Parked;
    private double _commandEnds = double.NegativeInfinity;

    // The mass the solver was last given, as the body carries it (inverse mass and inverse inertia).
    private float _givenInverseMass;
    private Symmetric3x3 _givenInverseInertia;

    // Left for the postfix of the same step.
    private bool _solvedThisStep, _touchingThisStep;
    private float _speed, _angularSpeed, _stepDt;
    private int _touching;
    private readonly record struct NativePush(BodyHandle Handle, BodyVelocity Velocity);
    private readonly NativePush[] _nativePushes = new NativePush[ObstacleSet.MaxObstacles];

    public int NativeHandoffRejections { get; private set; }

    /// <summary>Main thread writes, the worker reads: the rover's main switch, and whether anyone drives it (keys, a set speed, a test).</summary>
    public volatile bool PowerOn = true, Driven;

    /// <summary>Parking state machine, stepped by the worker after each solved step.</summary>
    public Parking Parking { get; } = new();

    /// <summary>The rover's own driving state from keys and HUD (main thread).</summary>
    public DriveKeys Keys { get; } = new();
    public DriveMode DriveMode { get => Keys.Mode; set => Keys.Mode = value; }
    public bool Coasting => _command.Coast;

    /// <summary>The last step's speed and turn rate as parking saw them (diagnostics).</summary>
    public float ParkSpeed => _speed;
    public float ParkTurn => _angularSpeed;
    public int ParkTouching => _touching;

    /// <summary>Steps at which parking put the rover to rest (diagnostics).</summary>
    public long ParkedSteps;

    /// <summary>
    /// Top set speed, m/s (0 without a rig): the lowest of the driven wheels' maxima, each what its motor turns it at or the
    /// player's setting on that motor (integration.md, "Motor settings").
    /// </summary>
    public float TopSpeed { get { RefreshLimits(); return _top; } }

    /// <summary>How fast W and S change the set speed, m/s per second: the slowest setting among the driven wheels' motors.</summary>
    public float SpeedChange { get { RefreshLimits(); return _change; } }

    private float _top, _change = OutOfOptionsMotor.DefaultSpeedChange;
    private int _limitsVersion = -1, _limitsWheelVersion = -1;
    private Rigged? _limitsRig;
    private int _motorsVersion = -1;
    private Rigged? _motorsRig;
    private MotorSpec?[] _motors = [];

    public MotorSpec? GetEffectiveMotor(int i)
    {
        RefreshMotorSpecifications();
        return (uint)i < (uint)_motors.Length ? _motors[i] : null;
    }

    public Part? MotorPart(int i)
    {
        if (_rigged is not { } rigged || (uint)i >= (uint)rigged.Rig.WheelCount || Vehicle.IsDisposed) return null;
        int index = rigged.Layout.MotorParts[i];
        var parts = Vehicle.Parts.Parts;
        return (uint)index < (uint)parts.Length && (uint)index < (uint)rigged.Ids.Length
            && parts[index].InstanceId == rigged.Ids[index] ? parts[index] : null;
    }

    private void RefreshMotorSpecifications()
    {
        Rigged? rigged = _rigged;
        int version = MotorSettings.Version;
        if (rigged == _motorsRig && version == _motorsVersion) return;
        _motorsRig = rigged;
        _motorsVersion = version;
        var motors = new MotorSpec?[rigged?.Rig.WheelCount ?? 0];
        for (int i = 0; i < motors.Length; i++)
        {
            var rated = rigged!.Rig.Wheels[i].Motor;
            motors[i] = rated != null && MotorPart(i) is { } part && MotorSettings.Of(part) is { } settings
                ? settings.Effective(rated) : rated;
        }
        _motors = motors;
    }

    private void RefreshSolverMotors(Rigged rigged)
    {
        RefreshMotorSpecifications();
        if (rigged.MotorVersion == _motorsVersion) return;
        rigged.Solver.Drive.SetMotors(_motors);
        rigged.MotorVersion = _motorsVersion;
    }

    // UI and save callbacks can run during a physics step. Read and write the wheel part here and only
    // pass a copy to the worker's solver in Prepare, once the previous step has finished.
    private Part? WheelPart(int i)
    {
        if (_rigged is not { } rigged || (uint)i >= (uint)rigged.Rig.WheelCount || Vehicle.IsDisposed) return null;
        int index = rigged.Layout.WheelParts[i];
        var parts = Vehicle.Parts.Parts;
        return (uint)index < (uint)parts.Length && parts[index].InstanceId == rigged.Ids[index] ? parts[index] : null;
    }

    public WheelControl GetWheelControl(int i) => WheelPart(i) is { } wheel
        ? WheelSettings.Of(wheel).ForMount(_rigged!.Rig.Wheels[i]) : default;

    public bool SetWheelControl(int i, WheelControl control)
    {
        if (WheelPart(i) is not { } wheel) return false;
        WheelSettings.Edit(wheel, _rigged!.Rig.Wheels[i], control);
        return true;
    }

    private void RefreshWheelControls(Rigged rigged)
    {
        int version = WheelSettings.Version;
        if (rigged.WheelVersion == version) return;
        Span<WheelControl> controls = stackalloc WheelControl[rigged.Rig.WheelCount];
        for (int i = 0; i < controls.Length; i++) controls[i] = GetWheelControl(i);
        rigged.Solver.Drive.SetWheelControls(controls);
        rigged.WheelVersion = version;
    }

    /// <summary>Changes all installed motors. Boost values are multiples of the rated part; NaN resets, null keeps.</summary>
    public void SetMotorSettings(float? maxSpeed, float? change, float? torqueScale = null, float? rpmScale = null)
    {
        if (_rigged is not { } rigged || RoverSystem.Registry is not { } registry) return;
        MotorSettings.SetAll(Vehicle.Parts, registry.Catalogue, rigged.Rig, rigged.Layout, maxSpeed, change, torqueScale, rpmScale);
    }

    // Main thread: update the cap and the slowest ramp of the driven wheels, preserving the separate governor.
    private void RefreshLimits()
    {
        Rigged? rigged = _rigged;
        if (rigged == _limitsRig && _limitsVersion == MotorSettings.Version && _limitsWheelVersion == WheelSettings.Version) return;
        _limitsRig = rigged;
        _limitsVersion = MotorSettings.Version;
        _limitsWheelVersion = WheelSettings.Version;
        RefreshMotorSpecifications();
        if (rigged == null) { _top = 0; _change = OutOfOptionsMotor.DefaultSpeedChange; return; }
        float top = float.MaxValue, change = float.MaxValue;
        for (int i = 0; i < _motors.Length; i++)
        {
            if (_motors[i] is not { } motor || GetWheelControl(i) is not { Mode: WheelMode.Drive, TorquePercent: > 0 }) continue;
            float radius = rigged.Rig.Wheels[i].Wheel.Radius;
            float wheelTop = MotorPart(i) is { } part && MotorSettings.Of(part) is { } settings
                ? settings.Top(motor, radius) : motor.CruiseSpeed * radius;
            top = MathF.Min(top, wheelTop);
            change = MathF.Min(change, motor.SpeedChange);
        }
        _top = top == float.MaxValue ? 0 : top;
        _change = change == float.MaxValue ? OutOfOptionsMotor.DefaultSpeedChange : change;
    }

    /// <summary>The rig's pose and the plan of what to move, for the looks (main thread).</summary>
    public RigPose? Pose => _rigged?.Pose;
    public PosePlan? Looks
    {
        get => _rigged?.Looks;
        set { if (_rigged != null) _rigged.Looks = value; }
    }

    /// <summary>The snapshot step last drawn, and the parts signature its plan was made for (main thread).</summary>
    public long PosedStep = -1, LooksFor = long.MinValue;

    /// <summary>The centre of mass the rig was built about (vehicle frame).</summary>
    public Vector3 RigCentreOfMass => _rigged?.CentreOfMass ?? default;
    private readonly int[] _hitStatic = new int[ObstacleSet.MaxObstacles];
    private readonly float[] _hitEnergy = new float[ObstacleSet.MaxObstacles];
    private readonly Vector3[] _hitOffset = new Vector3[ObstacleSet.MaxObstacles], _hitSeparation = new Vector3[ObstacleSet.MaxObstacles];
    private int _hitCount;
    private float _hitMass;

    // Diagnostics for the main thread (reports only).
    public long Solved, SolverFailures, SolverThrows, Fallbacks, BoulderHits, Pushes, ChassisContacts;
    public double SolveMicros, SolveMicrosMax, SolveMicrosSum, StepMicros, StepMicrosMax, StepMicrosSum;
    public StepFallback LastFallback;
    public Exception? LastSolverException;

    /// <summary>
    /// The solver failed <see cref="FailuresToSwitchOff"/> steps in a row: the game's own contact carries the rover until the
    /// player switches it off and on again. A rebuilt rig (a part lost) does not bring it back by itself.
    /// </summary>
    public bool SwitchedOff { get; private set; }

    /// <summary>The player switched the rover on again: it may try the solver once more. Main thread.</summary>
    public void ClearFault() => SwitchedOff = false;

    /// <summary>Discards transient wheel and drive state after a successful main-thread reposition.</summary>
    internal void ResetPhysics()
    {
        EndScript();
        Keys.Reset();
        Parking.Reset();
        ClearFault();
        Driven = false;
        OnWheels = false;
        AirSince = double.NaN;
        _speed = _angularSpeed = 0;
        _touching = _hitCount = 0;
        _touchingThisStep = _solvedThisStep = ChassisTouchedLastStep = false;
        _tap = default;
        LastFallback = StepFallback.None;
        LastSolverException = null;
        LastFault = null;
        Ground = new GroundMaps(Ground.Spacing);
        Obstacles.Clear();
        _shown = null;
        WakeInputUntil = double.NegativeInfinity;
        Volatile.Write(ref _latest, null);
        PosedStep = -1;

        if (_rigged is not { } current) return;
        SoilDef soil = current.Body is { } body ? Soils.ForBody(body.Id, body.GetAtmosphereReference() != null) : Soils.Luna;
        _rigged = new Rigged(current.Rig, current.Layout, new RoverSolver(current.Rig, soil), current.CentreOfMass,
            current.Body, current.Warnings, current.Ids) { Looks = current.Looks };
        RefreshWheelControls(_rigged);
        RefreshSolverMotors(_rigged);
        _givenInverseMass = float.NaN;
    }

#if RECOVERY_TEST
    internal void SuspendSolverForTest() => SwitchedOff = true;
#endif

    /// <summary>The game's motionless time found when the last parked step set it (diagnostics: under 1 s means the game reset it).</summary>
    public float MotionlessBefore;

    /// <summary>Why no rig could be made from the parts, or null.</summary>
    public string? RigFault { get; private set; }

    public RoverRig? Rig => _rigged?.Rig;
    public RigLayout? RigLayout => _rigged?.Layout;
    public RoverSolver? Solver => _rigged?.Solver;
    public IReadOnlyList<string> RigWarnings => _rigged?.Warnings ?? (IReadOnlyList<string>)[];

    /// <summary>
    /// The last step's results as of this frame, or null before the first solved step: a copy taken in the
    /// <c>ApplyVehicleSolvers</c> postfix while the workers are idle, so a worker's next steps never change it while the
    /// HUD, window, looks and debug views read it (review 5). Main thread only.
    /// </summary>
    public RoverSnapshot? Latest => _shown;

    private RoverSnapshot? _shown;

    /// <summary>Copies the worker's latest snapshot for this frame's readers. Main thread, workers idle; allocates nothing.</summary>
    public void ShowLatest()
    {
        RoverSnapshot? latest = Volatile.Read(ref _latest);
        Rigged? rigged = _rigged;
        if (latest == null || rigged == null || latest.Wheels.Length != rigged.Shown.Wheels.Length)
        {
            _shown = null;
            return;
        }
        if (_shown != rigged.Shown || rigged.Shown.Step != latest.Step || rigged.Shown.Park != latest.Park) rigged.Shown.CopyAll(latest);
        _shown = rigged.Shown;
    }

    /// <summary>A rig exists and the rover is not switched off.</summary>
    public bool CanSolve => _rigged != null && !SwitchedOff;

    /// <summary>The wheels touched something in the last solved step and the game's own contact did not carry the chassis.</summary>
    public bool ChassisTouchedLastStep { get; private set; }

    private bool _scripted;

    /// <summary>
    /// Drives with <paramref name="command"/> until <paramref name="until"/> (universe seconds), then parks. Main thread.
    /// A test's command (<paramref name="scripted"/>) keeps the keys off this rover until it ends or <see cref="EndScript"/>.
    /// </summary>
    public void Submit(in DriveCommand command, double until = double.PositiveInfinity, bool scripted = true)
    {
        _command = command;
        _commandEnds = until;
        _scripted = scripted;
    }

    /// <summary>A test's drive is over: the keys (and parking) take the rover back.</summary>
    public void EndScript()
    {
        _scripted = false;
        _command = Parked;
    }

    /// <summary>Whether a test drives the rover at <paramref name="time"/>.</summary>
    public bool IsScripted(double time) => _scripted && time < _commandEnds;

    /// <summary>Whether a test's command asks the rover to move (anything but brakes held).</summary>
    public bool ScriptDrives(double time)
    {
        DriveCommand c = CommandAt(time);
        return c.Throttle != 0 || c.Steer != 0 || c.Spin != 0 || c.Crab != 0 || (c.HasTargetSpeed && c.TargetSpeed != 0);
    }

    /// <summary>The last snapshot step the main thread saw, and when (real seconds): a rover stepped lately is in use.</summary>
    public long SeenStep;
    public double SeenStepReal = double.NegativeInfinity;
    public double WakeInputUntil = double.NegativeInfinity;

    /// <summary>
    /// Standing on its own wheels: a step had a wheel touching, and no step since has been without one for longer than
    /// <see cref="DriveRules.AirGrace"/> game seconds. Kept while parked on rails and in saves. Only such a rover takes
    /// the keys and keeps a set speed; a rover carried by a larger craft, or flying, leaves the craft its keys.
    /// </summary>
    public bool OnWheels;

    /// <summary>
    /// Has stood on its own wheels since its parts last changed. Unlike <see cref="OnWheels"/> no flight or reset ends it: the
    /// driving HUD stays on by it (<see cref="DriveRules.ShowsHud"/>).
    /// </summary>
    public bool Stood;

    /// <summary>
    /// Speed along the rover's nose over the ground, m/s, for display. The last solved step's while the ground is near or the
    /// rover is parked; above that nothing is solved, so the game's own velocity.
    /// A rover last solved on a floor in orbit keeps that speed: against the planet it would read orbital speed. Main thread, workers idle.
    /// </summary>
    public float ShownSpeed
    {
        get
        {
            float solved = Latest?.ForwardSpeed ?? 0;
            if (NearGround || Latest is { Aloft: true } || RigLayout is not { } layout || Vehicle.Situation.IsOnRails() || Vehicle.Parent is not Celestial) return solved;
            var nose = Vector3.Transform(Vector3.UnitZ, layout.Frame);
            double3 forward = new double3(nose.X, nose.Y, nose.Z).Transform(Vehicle.GetBody2Cci());
            return (float)double3.Dot(Vehicle.GetSurfaceVelocityCci(), forward);
        }
    }

    /// <summary>What A and D do (window, saved): steer, crab or turn on the spot.</summary>
    public SteerKeys SteerKeys;

    /// <summary>Driver aids on (window, saved); Shift still lifts the traction limit while held.</summary>
    public AidSettings Assists = AidSettings.Default;
    public DriveAids Aids => Assists.Enabled;

    /// <summary>Tipping angles at rest, degrees (side, along); NaN without a rig.</summary>
    public (float Side, float Along) TipAngles => _rigged is { } r ? Stability.TipAngles(r.Rig) : (float.NaN, float.NaN);

    internal string? PoseLayout => !_rigWanted && _rigged is { } r
        ? RoverPoseXml.LayoutKey(Layout.Parts, r.Layout, r.Rig) : null;

    /// <summary>Parked pose for the harness.</summary>
    public float[]? SavedJoints()
    {
        if (_rigged is not { } r) return null;
        RoverState s = r.Solver.State;
        return [.. s.Q, .. s.Steer];
    }

    /// <summary>Game time of the first step without a touching wheel since the last with one; NaN while touching.</summary>
    public double AirSince = double.NaN;

    /// <summary>The command the worker uses at universe time <paramref name="time"/>.</summary>
    public DriveCommand CommandAt(double time) => time < _commandEnds ? _command : Parked;

    /// <summary>
    /// A seated kitten's mass, kg: the game's own figure for a kitten (Content/Core/PartGameData.xml, KittenBackPackSubPart,
    /// <c>CustomMass</c> 50 kg). The game leaves seated crew out of a vehicle's mass; the rover counts them (item 2).
    /// </summary>
    public const float SeatedKittenKg = 50;

    private float _crewKg;
    private Matrix4x4 _crewInertia;

    /// <summary>Seated kittens, as point masses at their seats about the vehicle's centre of mass (assembly axes). Main thread.</summary>
    private void Crew(Vector3 com)
    {
        float kg = 0;
        Matrix4x4 inertia = default;
        foreach (IVASeat seat in Vehicle.Crew)
        {
            if (seat.AssignedKittenHash == default) continue;
            Vector3 d = seat.PositionAsmb.ToBepu() - com;
            float m = SeatedKittenKg, dd = d.LengthSquared();
            kg += m;
            inertia.M11 += m * (dd - d.X * d.X); inertia.M22 += m * (dd - d.Y * d.Y); inertia.M33 += m * (dd - d.Z * d.Z);
            inertia.M12 -= m * d.X * d.Y; inertia.M13 -= m * d.X * d.Z; inertia.M23 -= m * d.Y * d.Z;
        }
        inertia.M21 = inertia.M12; inertia.M31 = inertia.M13; inertia.M32 = inertia.M23;
        _crewKg = kg;
        _crewInertia = inertia;
    }

    /// <summary>Seated crew counted in the rig, kg.</summary>
    public float CrewKg => _crewKg;

    private void RigWanted()
    {
        _rigWanted = true;
    }

    /// <summary>
    /// Makes the rig and solver when the parts changed, the centre of mass moved or the rover came to another body
    /// (corner springs are set for its gravity), and gives the solver the body's soil. Main thread, no solver running.
    /// </summary>
    public void Prepare(PartCatalogue catalogue)
    {
        // A rover parked on rails is in no simulation yet (a loaded game): within a bubble it gets its rig from the vehicle's
        // own properties, so it can take keys and come off rails (review 4).
        VehicleUpdateState? state = UpdateState;
        if (state == null && !Vehicle.TryGetClutterStatics(out _, out _)) return;
        ref readonly VehicleProperties props = ref state != null ? ref state.GetReadOnlyProps() : ref Vehicle.Props;
        Celestial? body = Vehicle.Parent as Celestial;
        Vector3 com = props.CenterOfMassAsmb.ToBepu();
        Rigged? rigged = _rigged;
        Crew(com);
        // A moved centre of mass alone waits until the rover is near ground: away from it the rig is not used, and a craft
        // burning fuel would rebuild it every frame (review 8). Parts and body changes rebuild at once.
        // Crew boarding or leaving changes the mass even where the centre of mass hardly moves: 0.5 % rebuilds too.
        bool comMoved = rigged != null && NearGround && (Vector3.Distance(com, rigged.CentreOfMass) > 0.01f
            || MathF.Abs(props.TotalMass + _crewKg - rigged.Rig.TotalMass) > 0.005f * rigged.Rig.TotalMass);
        bool rebuild = _rigWanted || (rigged != null && (comMoved || rigged.Body != body));
        if (rebuild)
        {
            _rigWanted = false;
            Rigged? before = rigged;
            rigged = _rigged = Build(catalogue, props, com, body);
            if (before != null && rigged != null) HandOverFrom(before, rigged);
        }
        if (rigged == null) return;
        RefreshWheelControls(rigged);
        RefreshSolverMotors(rigged);
        if (body != null) rigged.Solver.SetSoil(Soils.ForBody(body.Id, body.GetAtmosphereReference() != null));
    }

    /// <summary>Distance driven, m, as the main thread sees the speed (window, saves, the rover service).</summary>
    public double Distance;

    /// <summary>Times a new rig took over its predecessor's wheel spin, travel and steering (physics.md, "Hand-over").</summary>
    public int HandOvers;

    /// <summary>
    /// A rebuilt rig goes on from the old one's state (docs/rovers/physics.md, "Hand-over (parts lost)"): surviving wheels
    /// keep their spin, steering and soil, surviving joints their travel, so losing a part or a moved centre of mass gives no jolt.
    /// </summary>
    private void HandOverFrom(Rigged old, Rigged next)
    {
        try
        {
            Span<int> wheelFrom = stackalloc int[next.Rig.WheelCount];
            Span<int> coordFrom = stackalloc int[next.Rig.CoordCount];
            HandOver.Map(old.Layout, old.Rig, old.Ids, next.Layout, next.Rig, next.Ids, wheelFrom, coordFrom);
            next.Solver.TakeOver(old.Solver, wheelFrom, coordFrom);
            HandOvers++;
        }
        catch (Exception ex)
        {
            RigFault = $"hand-over: {ex.GetType().Name}: {ex.Message}";
        }
    }

    private Rigged? Build(PartCatalogue catalogue, in VehicleProperties props, Vector3 com, Celestial? body)
    {
        RigFault = null;
        try
        {
            float mass = props.TotalMass + _crewKg;
            ref readonly Symmetric3x3 i = ref props.TotalMassPropsAsmb.Props.Inertia;
            Matrix4x4 inertia = HandOver.Symmetric(i.XX, i.YX, i.YY, i.ZX, i.ZY, i.ZZ) + _crewInertia;
            float gravity = body != null ? (float)(((IParentBody)body).Mu / (body.MeanRadius * body.MeanRadius)) : 9.81f;
            var warnings = new List<string>();
            RoverRig rig = RigBuilder.Build(catalogue, Layout.Parts, mass, inertia, com, gravity, warnings, out RigLayout layout, Layout.Core);
            if (rig.WheelCount == 0)
            {
                RigFault = "no wheel the rig can use" + (warnings.Count > 0 ? ": " + warnings[0] : "");
                return null;
            }
            SoilDef soil = body != null ? Soils.ForBody(body.Id, body.GetAtmosphereReference() != null) : Soils.Luna;
            var solver = new RoverSolver(rig, soil);
            _givenInverseMass = props.TotalMassInv;
            _givenInverseInertia = props.TotalMassPropsInvAsmb.Props.Inertia;
            Volatile.Write(ref _latest, null);
            return new Rigged(rig, layout, solver, com, body, [.. warnings], Layout.Ids);
        }
        catch (Exception ex)
        {
            RigFault = $"{ex.GetType().Name}: {ex.Message}";
            return null;
        }
    }

    /// <summary>
    /// One step of the prefix: sense, then solve and hand the velocity to the body (integration.md, "One step"). Worker
    /// thread: never throws, allocates nothing. Anything that goes wrong leaves the body as the game has it, so the
    /// game's own contact carries the rover for that step.
    /// </summary>
    public bool Step(ConstraintSim sim, VehicleUpdateState state, double dt, double time)
    {
        _solvedThisStep = _touchingThisStep = false;
        _hitCount = 0;
        long start = Stopwatch.GetTimestamp();
        _lastAloft = Math.Abs(time - _aloftUntil) < 1e-6 ? _stepDt : 0;
        bool near = Sense(sim, state, dt);
        Rigged? rigged = _rigged;
        if (!near || rigged == null || SwitchedOff) return near;
        long solveStart = Stopwatch.GetTimestamp();
        RoverSnapshot snapshot = rigged.Snapshots[rigged.Next];
        snapshot.Solved = false;
        snapshot.Fallback = StepFallback.None;
        snapshot.Substeps = 0;
        snapshot.ActiveAids = DriveAids.None;
        snapshot.HasForces = snapshot.ChassisContact = false;
        snapshot.Aloft = Aloft;
        try
        {
            Solve(sim, state, rigged, (float)dt, time, snapshot);
        }
        catch (Exception ex)
        {
            SolverThrows++;
            Fallbacks++;
            LastFallback = snapshot.Fallback = StepFallback.Threw;
            LastSolverException = ex;
        }
        if (!snapshot.Solved)
        {
            snapshot.WheelsTouching = 0;
            Vector3 moving = Aloft ? _velocity.Linear - _floor.Before : _velocity.Linear;
            snapshot.Velocity = moving;
            snapshot.ForwardSpeed = Vector3.Dot(moving, Vector3.Transform(Vector3.UnitZ, _pose.Orientation));
            snapshot.SideSpeed = Vector3.Dot(moving, Vector3.Transform(Vector3.UnitY, _pose.Orientation));
            snapshot.AngularSpeed = (Aloft ? _velocity.Angular - _floor.Spin : _velocity.Angular).Length();
            Array.Clear(snapshot.Wheels);
            Array.Clear(snapshot.Give);
            snapshot.CopyPose(rigged.Solver.State);
        }
        long end = Stopwatch.GetTimestamp();
        double solve = (end - solveStart) * 1e6 / Stopwatch.Frequency, whole = (end - start) * 1e6 / Stopwatch.Frequency;
        SolveMicros = solve;
        StepMicros = whole;
        SolveMicrosMax = Math.Max(SolveMicrosMax, solve);
        StepMicrosMax = Math.Max(StepMicrosMax, whole);
        SolveMicrosSum += solve;
        StepMicrosSum += whole;
        snapshot.Step = Steps;
        snapshot.SolveMicros = (float)solve;
        snapshot.SenseMicros = (float)(whole - solve);
        Volatile.Write(ref _latest, snapshot);
        rigged.Next ^= 1;
        return near;
    }

    private void Solve(ConstraintSim sim, VehicleUpdateState state, Rigged rigged, float dt, double time, RoverSnapshot snapshot)
    {
        BodyHandle handle = state.BepuHandles.Body;
        BodyReference body = sim.Simulation.Bodies[handle];
        RoverSolver solver = rigged.Solver;
        DriveCommand command = CommandAt(time);

        // The body's own mass and inertia: fuel burnt or a part dropped that is not part of the rig.
        // Waking the body below can return its sleeping set to Bepu's pool. Keep the mass by value across that move.
        BodyInertia inertia = body.LocalInertia;
        if (inertia.InverseMass != _givenInverseMass || !Same(inertia.InverseInertiaTensor, _givenInverseInertia))
        {
            ref Symmetric3x3 inv = ref inertia.InverseInertiaTensor;
            if (inertia.InverseMass > 0 && HandOver.InertiaFromInverse(HandOver.Symmetric(inv.XX, inv.YX, inv.YY, inv.ZX, inv.ZY, inv.ZZ), out Matrix4x4 own))
                solver.SetMass(1 / inertia.InverseMass + _crewKg, HandOver.ToRoverAxes(own + _crewInertia, rigged.Layout.Frame));
            _givenInverseMass = inertia.InverseMass;
            _givenInverseInertia = inertia.InverseInertiaTensor;
        }

        // What the game's own step adds: Disturbances[0] as its velocity callback applies them.
        ref Disturbances disturbances = ref state.Disturbances[0];
        ref Symmetric3x3 ii = ref inertia.InverseInertiaTensor;
        HandOver.Accelerations(disturbances.ForceBody.ToBepu(), disturbances.TorqueBody.ToBepu(), disturbances.AccelPhys.ToBepu(), inertia.InverseMass,
            HandOver.Symmetric(ii.XX, ii.YX, ii.YY, ii.ZX, ii.ZY, ii.ZZ), body.Pose.Orientation, out Vector3 acceleration, out Vector3 angularAcceleration);

        Quaternion orientation = HandOver.RoverToPhysics(_pose.Orientation, rigged.Layout.Frame);
        var input = new StepInput
        {
            Dt = dt,
            Velocity = _velocity.Linear,
            AngularVelocity = _velocity.Angular,
            Orientation = orientation,
            Acceleration = acceleration,
            AngularAcceleration = angularAcceleration,
            Up = _upPhys,
            Gravity = (float)disturbances.GravitationMagnitude,
            MeasureForces = ReferenceEquals(RoverControl.Showing?.Rover, this),
        };
        if (Aloft)
        {
            input.Gravity = _floor.Gravity(disturbances.AccelPhys.ToBepu(), _velocity.Linear, out input.Up);
            input.Velocity -= _floor.Before;
            input.Acceleration -= _floor.Acceleration;
        }
        StepReport report = rigged.Report;
        solver.Step(input, Patch, Obstacles, command, report);
#if RECOVERY_TEST
        RecoveryTestProbe.BeforeHandoff(Vehicle, report);
#endif
        _hitMass = inertia.InverseMass > 0 ? 1 / inertia.InverseMass : 0;
        int pushCount = 0;
        bool rejected = !report.Failed && (!HandOver.ValidNativeVelocity(report.Velocity, report.AngularVelocity)
            || !TryPreparePushes(sim, report, out pushCount));
        if (rejected)
        {
            solver.RejectHandoff(input, Obstacles, report);
            NativeHandoffRejections++;
            _hitCount = 0;
        }
        if (report.Failed)
        {
            snapshot.Substeps = report.Substeps;
            SolverFailures++;
            Fallbacks++;
            LastFallback = snapshot.Fallback = rejected ? StepFallback.NativeHandoff : StepFallback.SolverFailed;
            if (solver.State.FailedInRow >= FailuresToSwitchOff)
            {
                SwitchedOff = true;
                LastFallback = snapshot.Fallback = StepFallback.SwitchedOff;
            }
            return;
        }

        // The rover's own velocity is the handed-back one plus what the game's step adds (gravity, thrust): read without
        // it, a rover standing on the Moon seemed to move at g dt, 0.018 to 0.027 m/s, and never parked.
        Vector3 linear = report.Velocity + input.Acceleration * dt, angular = report.AngularVelocity + angularAcceleration * dt;
        var untouched = new BodyVelocity(linear, angular);
        var handed = new BodyVelocity(report.Velocity, report.AngularVelocity);
        if (Aloft)
        {
            handed.Linear += _floor.After;
            untouched.Linear = handed.Linear + acceleration * dt;
            angular -= _floor.Spin;
            AloftSteps++;
            _aloftUntil = time + dt;
        }
        snapshot.Velocity = linear;
        snapshot.ForwardSpeed = Vector3.Dot(linear, Vector3.Transform(Vector3.UnitZ, orientation));
        snapshot.SideSpeed = Vector3.Dot(linear, Vector3.Transform(Vector3.UnitY, orientation));
        snapshot.AngularSpeed = angular.Length();
        snapshot.CopyPose(solver.State);
        snapshot.CopyFrom(report);
        snapshot.ApparentGravity = input.Gravity;
        if (input.MeasureForces)
        {
            snapshot.HasForces = true;
            snapshot.WheelForce = report.WheelForce;
            snapshot.Forward = Vector3.Transform(Vector3.UnitZ, orientation);
            snapshot.Weight = report.Weight;
            snapshot.Gravity = -input.Up * snapshot.Weight;
            snapshot.DriveDemand = command.Brake > 0 || command.Spin != 0 ? 0
                : command.HasTargetSpeed ? command.TargetSpeed : command.Throttle;
        }
        SoftWheelLooks.Fill(snapshot, rigged.Rig, _pose.Orientation);

        body.Velocity = handed;
        if (!body.Awake) body.Awake = true;
        for (int i = 0; i < pushCount; i++)
        {
            ref readonly NativePush push = ref _nativePushes[i];
            BodyReference other = sim.Simulation.Bodies[push.Handle];
            other.Velocity = push.Velocity;
            if (!other.Awake) other.Awake = true;
        }
        snapshot.Solved = true;
        _speed = linear.Length();
        _angularSpeed = snapshot.AngularSpeed;
        _touching = report.WheelsTouching;
        _stepDt = dt;
        Solved++;
        _solvedThisStep = true;
        _touchingThisStep = report.WheelsTouching > 0;
        Pushes += pushCount;
        HearWheels(rigged, report, input.Gravity, dt, untouched);
    }

    // Verify every new velocity before changing any native body. The solver groups compound children by body and
    // produces one linear and one centre-of-mass angular impulse for each recipient.
    private bool TryPreparePushes(ConstraintSim sim, StepReport report, out int count)
    {
        count = 0;
        var bodies = sim.Simulation.Bodies;
        for (int o = 0; o < Obstacles.Count; o++)
        {
            Vector3 impulse = Obstacles.ImpulseOn(o);
            Vector3 torque = Obstacles.AngularImpulseOn(o);
            if (impulse == default && torque == default) continue;
            ref ConvexShape shape = ref Obstacles[o];
            ObstacleInfo info = Gather.Info[o];
            if (shape.InverseMass > 0 && info.Source is ObstacleSource.LooseBoulder or ObstacleSource.Vehicle or ObstacleSource.Body)
            {
                var handle = new BodyHandle(info.Handle);
                if (!bodies.BodyExists(handle)) return false;
                BodyReference other = bodies[handle];
                BodyInertia target = other.LocalInertia;
                // The current body must still be a valid dynamic recipient. No pooled body refs are retained.
                if (!(target.InverseMass > 0) || !float.IsFinite(target.InverseMass)) return false;
                Quaternion orientation = other.Pose.Orientation;
                float orientationSquared = orientation.LengthSquared();
                if (!(orientationSquared > 0) || !float.IsFinite(orientationSquared)) return false;
                if (Aloft && IsFloor(info)) torque = _floor.AboutCentre(impulse, torque);
                BodyVelocity next = other.Velocity;
                PoseIntegration.RotateInverseInertia(in target.InverseInertiaTensor, orientation, out var tensor);
                BodyReference.ApplyLinearImpulse(impulse, target.InverseMass, ref next.Linear);
                BodyReference.ApplyAngularImpulse(torque, in tensor, ref next.Angular);
                if (!HandOver.ValidNativeVelocity(next.Linear, next.Angular)) return false;
                _nativePushes[count++] = new NativePush(handle, next);
            }
            else if (info.Source == ObstacleSource.Boulder && _hitCount < _hitStatic.Length)
            {
                Vector3 offset = NearestContact(report, shape.Position);
                if (!HandOver.HitEnergy(impulse, offset, _velocity.Linear, _velocity.Angular, _hitMass, out float energy, out Vector3 separation)) continue;
                _hitStatic[_hitCount] = info.Handle;
                _hitEnergy[_hitCount] = energy;
                _hitOffset[_hitCount] = offset;
                _hitSeparation[_hitCount] = separation;
                _hitCount++;
            }
        }
        return true;
    }

    // The rock contact of the wheel nearest to the obstacle, relative to the centre of mass.
    private static Vector3 NearestContact(StepReport report, Vector3 obstacle)
    {
        Vector3 best = obstacle;
        float bestDistance = float.MaxValue;
        foreach (ref readonly WheelReport wheel in report.Wheels.AsSpan())
        {
            if (!wheel.TouchingRock) continue;
            float d = Vector3.DistanceSquared(wheel.ContactPoint, obstacle);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = wheel.ContactPoint;
            }
        }
        return best;
    }

    /// <summary>
    /// The postfix of the same step (integration.md, "One step", Postfix): unless the game's own contact touched the
    /// chassis, its contact friction is kept out and the wheels' contact is reported as terrain contact; boulder hits
    /// go to the game's clutter. Same worker as the prefix. True when a boulder hit was reported.
    /// </summary>
    public bool AfterStep(ConstraintSim sim, VehicleUpdateState state)
    {
        if (!_solvedThisStep) return false;
        _solvedThisStep = false;
        BodyHandle handle = state.BepuHandles.Body;
        bool reported = false, displacing = false;
        if (_hitCount > 0 && sim.ClutterStatics is { } clutter)
        {
            // A dislodged rock applies a reaction to us in ApplyPendingHits. A resting touch has no reaction.
            for (int k = 0; k < _hitCount; k++)
                displacing |= clutter.ReportHit(0, new StaticHandle(_hitStatic[k]), _hitEnergy[k], handle, _hitMass, _hitOffset[k], _hitSeparation[k]);
            BoulderHits += _hitCount;
            _hitCount = 0;
            reported = true;
        }
        Rigged? rigged = _rigged;
        BodyReference body = sim.Simulation.Bodies[handle];
        MotionState motion = body.MotionState;
        // On a floor in orbit nothing may sleep or go on rails by itself: the floor would leave it behind.
        if (Aloft)
        {
            if (rigged != null) Parking.Update(new ParkingInput(PowerOn, Driven, _speed, _angularSpeed, _touching, rigged.Rig.WheelCount, _stepDt));
        }
        else if (rigged != null && Parking.UpdateAfterStep(new ParkingInput(PowerOn, Driven, _speed, _angularSpeed, _touching, rigged.Rig.WheelCount, _stepDt),
                motion.Pose.Position, motion.Pose.Orientation, motion.Velocity.Linear, motion.Velocity.Angular)
            && !displacing && ContactImpulseGuard.CanSleepAlone(sim.Simulation.Solver, body))
        {
            // Bepu tests for sleep before adding gravity. At rest on Earth the hand-over velocity alone
            // exceeds its threshold. Only sleep this rover when no other body or pending hit depends on it.
            body.Awake = false;
            body.Velocity = default;
            // ReadBackFromSim leaves a sleeping body on rails. An awake body would reset MotionlessTime.
            ref VehicleProperties props = ref state.GetNewProps();
            MotionlessBefore = props.MotionlessTime;
            props.MotionlessTime = Math.Max(props.MotionlessTime, 1f);
            props.Situation = props.Situation.WithOnRails(isOnRails: true);
            ParkedSteps++;
        }
        bool chassis = sim.BodyHasFreshTerrainContact.Contains(handle.Value);
        if (rigged != null) HearChassis(rigged, motion, chassis);
        if (Volatile.Read(ref _latest) is { } latest)
        {
            latest.Park = Parking.State;
            latest.ChassisContact = chassis;
        }
        ChassisTouchedLastStep = chassis;
        if (chassis) ChassisContacts++;
        else if (!Aloft)
        {
            sim.BodyTerrainAccumulatedImpulse[handle] = 0;
            if (_touchingThisStep) sim.BodyHasFreshTerrainContact.Add(handle.Value, sim.BufferPool);
        }
        return reported;
    }

    private static bool Same(in Symmetric3x3 a, in Symmetric3x3 b) =>
        a.XX == b.XX && a.YX == b.YX && a.YY == b.YY && a.ZX == b.ZX && a.ZY == b.ZY && a.ZZ == b.ZZ;
}
