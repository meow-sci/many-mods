using System.Diagnostics;
using System.Numerics;
using BepuPhysics;
using BepuUtilities;
using KSA;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

internal sealed partial class RoverInstance
{
    /// <summary>Steps in a row the solver may fail before the rover is switched off (docs/rovers/physics.md, "Failed steps").</summary>
    public const int FailuresToSwitchOff = 10;

    /// <summary>What a rover does when nobody drives it: brakes held (docs/rovers/integration.md, "Parking": Off).</summary>
    public static readonly DriveCommand Parked = new(0, 1, 0, 0, 0, 0, 0, 1, DriveAids.All);

    // The rig and its solver, made together on the main thread; the worker reads the reference once a step.
    private sealed class Rigged(RoverRig rig, RigLayout layout, RoverSolver solver, Vector3 centreOfMass, Celestial? body, string[] warnings)
    {
        public readonly RoverRig Rig = rig;
        public readonly RigLayout Layout = layout;
        public readonly RoverSolver Solver = solver;
        public readonly StepReport Report = new(rig);
        public readonly RoverSnapshot[] Snapshots = [new(rig.WheelCount), new(rig.WheelCount)];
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

    /// <summary>The solver failed <see cref="FailuresToSwitchOff"/> steps in a row: the game's own contact carries the rover until its parts change.</summary>
    public bool SwitchedOff { get; private set; }

    /// <summary>Why no rig could be made from the parts, or null.</summary>
    public string? RigFault { get; private set; }

    public RoverRig? Rig => _rigged?.Rig;
    public RigLayout? RigLayout => _rigged?.Layout;
    public RoverSolver? Solver => _rigged?.Solver;
    public IReadOnlyList<string> RigWarnings => _rigged?.Warnings ?? (IReadOnlyList<string>)[];

    /// <summary>The last step's results, or null before the first solved step.</summary>
    public RoverSnapshot? Latest => Volatile.Read(ref _latest);

    /// <summary>A rig exists and the rover is not switched off.</summary>
    public bool CanSolve => _rigged != null && !SwitchedOff;

    /// <summary>The wheels touched something in the last solved step and the game's own contact did not carry the chassis.</summary>
    public bool ChassisTouchedLastStep { get; private set; }

    /// <summary>Drives with <paramref name="command"/> until <paramref name="until"/> (universe seconds), then parks. Main thread.</summary>
    public void Submit(in DriveCommand command, double until = double.PositiveInfinity)
    {
        _command = command;
        _commandEnds = until;
    }

    /// <summary>The command the worker uses at universe time <paramref name="time"/>.</summary>
    public DriveCommand CommandAt(double time) => time < _commandEnds ? _command : Parked;

    private void RigWanted()
    {
        _rigWanted = true;
        SwitchedOff = false;
    }

    /// <summary>
    /// Makes the rig and solver when the parts changed, the centre of mass moved or the rover came to another body
    /// (corner springs are set for its gravity), and gives the solver the body's soil. Main thread, no solver running.
    /// </summary>
    public void Prepare(PartCatalogue catalogue)
    {
        if (UpdateState is not { } state) return;
        ref readonly VehicleProperties props = ref state.GetReadOnlyProps();
        Celestial? body = Vehicle.Parent as Celestial;
        Vector3 com = props.CenterOfMassAsmb.ToBepu();
        Rigged? rigged = _rigged;
        bool rebuild = _rigWanted || (rigged != null && (Vector3.Distance(com, rigged.CentreOfMass) > 0.01f || rigged.Body != body));
        if (rebuild)
        {
            _rigWanted = false;
            rigged = _rigged = Build(catalogue, props, com, body);
        }
        if (rigged != null && body != null) rigged.Solver.SetSoil(Soils.ForBody(body.Id, body.GetAtmosphereReference() != null));
    }

    private Rigged? Build(PartCatalogue catalogue, in VehicleProperties props, Vector3 com, Celestial? body)
    {
        RigFault = null;
        SwitchedOff = false;
        try
        {
            float mass = props.TotalMass;
            ref readonly Symmetric3x3 i = ref props.TotalMassPropsAsmb.Props.Inertia;
            Matrix4x4 inertia = HandOver.Symmetric(i.XX, i.YX, i.YY, i.ZX, i.ZY, i.ZZ);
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
            return new Rigged(rig, layout, solver, com, body, [.. warnings]);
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
        bool near = Sense(sim, state, dt);
        Rigged? rigged = _rigged;
        if (!near || rigged == null || SwitchedOff) return near;
        long solveStart = Stopwatch.GetTimestamp();
        RoverSnapshot snapshot = rigged.Snapshots[rigged.Next];
        snapshot.Solved = false;
        snapshot.Fallback = StepFallback.None;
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
        ref BodyInertia inertia = ref body.LocalInertia;
        if (inertia.InverseMass != _givenInverseMass || !Same(inertia.InverseInertiaTensor, _givenInverseInertia))
        {
            ref Symmetric3x3 inv = ref inertia.InverseInertiaTensor;
            if (inertia.InverseMass > 0 && HandOver.InertiaFromInverse(HandOver.Symmetric(inv.XX, inv.YX, inv.YY, inv.ZX, inv.ZY, inv.ZZ), out Matrix4x4 own))
                solver.SetMass(1 / inertia.InverseMass, HandOver.ToRoverAxes(own, rigged.Layout.Frame));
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
        };
        StepReport report = rigged.Report;
        solver.Step(input, Patch, Obstacles, command, report);
        snapshot.CopyFrom(report);
        if (report.Failed)
        {
            SolverFailures++;
            Fallbacks++;
            LastFallback = snapshot.Fallback = StepFallback.SolverFailed;
            if (solver.State.FailedInRow >= FailuresToSwitchOff)
            {
                SwitchedOff = true;
                LastFallback = snapshot.Fallback = StepFallback.SwitchedOff;
            }
            return;
        }

        body.Velocity.Linear = report.Velocity;
        body.Velocity.Angular = report.AngularVelocity;
        if (!body.Awake) body.Awake = true;
        snapshot.Solved = true;
        snapshot.Velocity = report.Velocity;
        snapshot.ForwardSpeed = Vector3.Dot(report.Velocity, Vector3.Transform(Vector3.UnitZ, orientation));
        Solved++;
        _solvedThisStep = true;
        _touchingThisStep = report.WheelsTouching > 0;
        _hitMass = inertia.InverseMass > 0 ? 1 / inertia.InverseMass : 0;
        PushObstacles(sim, report);
    }

    // Loose bodies take the opposite impulse now; hits on fixed boulders wait for the postfix, where the game counts them.
    private void PushObstacles(ConstraintSim sim, StepReport report)
    {
        for (int o = 0; o < Obstacles.Count; o++)
        {
            Vector3 impulse = Obstacles.ImpulseOn(o);
            if (impulse == default) continue;
            ref ConvexShape shape = ref Obstacles[o];
            ObstacleInfo info = Gather.Info[o];
            if (shape.InverseMass > 0 && info.Source is ObstacleSource.LooseBoulder or ObstacleSource.Vehicle or ObstacleSource.Body)
            {
                BodyReference other = sim.Simulation.Bodies[new BodyHandle(info.Handle)];
                other.ApplyLinearImpulse(impulse);
                other.ApplyAngularImpulse(HandOver.AboutCentre(Obstacles.AngularImpulseOn(o), shape.Position + _pose.Position, info.BodyCentre, impulse));
                if (!other.Awake) other.Awake = true;
                Pushes++;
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
        bool chassis = sim.BodyHasFreshTerrainContact.Contains(handle.Value);
        ChassisTouchedLastStep = chassis;
        if (chassis) ChassisContacts++;
        else
        {
            sim.BodyTerrainAccumulatedImpulse[handle] = 0;
            if (_touchingThisStep) sim.BodyHasFreshTerrainContact.Add(handle.Value, sim.BufferPool);
        }
        if (_hitCount == 0 || sim.ClutterStatics is not { } clutter) return false;
        for (int k = 0; k < _hitCount; k++)
            clutter.ReportHit(0, new StaticHandle(_hitStatic[k]), _hitEnergy[k], handle, _hitMass, _hitOffset[k], _hitSeparation[k]);
        BoulderHits += _hitCount;
        _hitCount = 0;
        return true;
    }

    private static bool Same(in Symmetric3x3 a, in Symmetric3x3 b) =>
        a.XX == b.XX && a.YX == b.YX && a.YY == b.YY && a.ZX == b.ZX && a.ZY == b.ZY && a.ZZ == b.ZZ;
}
