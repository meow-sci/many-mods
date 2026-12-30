using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>Why a step failed, for checks.</summary>
internal enum StepFailure { None, Input, Solve, NotFinite, Implausible, Threw, Handoff }

/// <summary>
/// Advances one rover by one host step in short implicit substeps (docs/rovers/physics.md, "The implicit step"):
/// <c>(M + h C + h^2 K) y' = p + h (F0 + C y)</c> over <c>y = [v, w, qd, s]</c>, with the generalised momentum p carried
/// from substep to substep so that a rover in free flight keeps its momentum. Allocates nothing per step, throws
/// nothing, gives the same bits for the same input.
/// </summary>
public sealed class RoverSolver
{
    public const int MaxHits = RoverState.GripSlots;
    public const int MinSubsteps = 4, MaxSubsteps = 12, ClearSubsteps = 2;

    private const float SubstepTravel = 0.12f;      // of the smallest radius, per substep
    private const float SoilDampingRatio = 0.25f;   // of the tread's normal motion, against the wheel's own mass
    private const float RockDampingRatio = 0.25f;
    private const float GripTravel = 0.004f;        // m of slip at which rock grip is fully held
    private const float StopZone = 0.15f;           // of a coordinate's travel, at each end
    private const float FrictionSpeed = 0.05f;      // rad/s over which suspension friction builds up
    private const float RollingSpeed = 0.3f;        // rad/s over which rolling loss builds up
    private const float BrakeWindup = 0.01f;        // rad of wind-up at full brake torque
    private const float BrakeSlipRate = 0.05f;      // rad/s of slip at full brake torque, as a damper
    private const float FirstTouchShare = 0.5f;     // of the tread's rounding: slower hubs need no first-touch search
    private const float MinPiece = 0.1f;            // shortest piece of a substep cut at a first touch
    private const float SliverShare = 0.05f;        // of a substep: less left over than this goes into the piece before
    private const float ClearMargin = 0.02f;        // m above the reach of the tread that counts as clear of the ground
    private const float SweepMargin = 0.03f;        // m beyond a step's travel within which a shape is searched every substep

    private readonly RoverRig _rig;
    private readonly Kinematics _kin;
    private readonly RoverState _state;
    private readonly RoverState.Checkpoint _saved;
    private readonly int _n, _wheels, _free;
    private readonly float _rimStiffeningLoad;
    private SoilDef _soil;
    private PressureTable[] _tables;
    private MassModel _masses;
    private float _totalMass;
    private float _unsprungMassScale = 1;  // current moving-part mass scale relative to the rig's initial scale
    private double _metRockEnergy;   // rock contacts' energy at the step's first contact search
    private Sym3 _bodyInertia;   // the host body's inertia, rover axes, for its gyroscopic step
    private readonly DriveControl _drive;

    // Linear algebra, n x n row-major, double for the wide range of masses and stiffnesses.
    private readonly double[] _mass, _system, _systemCopy, _y, _yNew, _momentum, _force;
    private readonly bool[] _stopped;     // unknowns a stop just halted
    private readonly int[] _freeIndex;

    // One Jacobian row at a time.
    private readonly int[] _rowIndex = new int[6 + Kinematics.MaxColumns];
    private readonly float[] _rowValue = new float[6 + Kinematics.MaxColumns];

    // Per wheel.
    private readonly int[] _candidates, _candidateCount, _hitCount;
    private readonly WheelHit[] _hits;
    private readonly RockContact[] _rock;
    private readonly bool[] _treadTouching;
    private readonly TreadResult[] _tread, _savedTread;
    private readonly float[] _savedRockEnergy;
    private readonly float[] _motorTorque, _brakeTorque, _brakeLimit, _rockLoad, _rockEnergy;

    // Implicit motor terms: speed law toward the target, or a throttle's slope about the initial spin.
    private readonly float[] _motorGain, _motorTarget;
    private uint _tractionReducedLimits;   // per wheel: the unassisted torque limit would be higher in this substep

    // Obstacles as the adapter gave them; loose ones are moved inside the step and put back.
    private readonly Vector3[] _obstaclePosition = new Vector3[ObstacleSet.MaxObstacles];
    private readonly Vector3[] _obstacleOffset = new Vector3[ObstacleSet.MaxObstacles];
    private readonly Vector3[] _obstacleVelocity = new Vector3[ObstacleSet.MaxObstacles];
    private readonly Vector3[] _obstacleSpin = new Vector3[ObstacleSet.MaxObstacles];
    private readonly Quaternion[] _obstacleOrientation = new Quaternion[ObstacleSet.MaxObstacles];
    private readonly int[] _moving = new int[ObstacleSet.MaxObstacles];
    private int _movingCount, _obstacleCount;
    private bool _saving;         // the step's state has been saved, so a failure can put it back
    private ObstacleSet? _pendingObstacles;
    private StepReport? _pendingReport;

    /// <summary>What the solve needs of one rock contact to give the force it used, for the impulse and the report.</summary>
    private struct RockContact
    {
        public int Obstacle;
        public Vector3 Point, Normal, Tangent1, Tangent2, ObstacleVelocity;
        public float NormalBase, NormalRate;   // force = NormalBase - NormalRate * (normal speed of the wheel's point)
        public Vector2 Held, SlipAtStart;      // tangential force held, and relative slip it was linearised at
        public float GripRate;                 // d force / d slip speed
        public float GripLimit, GripStiffness; // mu N, and the held force's stiffness against slip travel
        public float Whole, Share;             // depth of the whole surface it shares, and its part of it
    }

    public RoverSolver(RoverRig rig, SoilDef soil)
    {
        _rig = rig;
        _soil = soil;
        _kin = new Kinematics(rig);
        _state = new RoverState(rig);
        _saved = new RoverState.Checkpoint(rig);
        _n = rig.Unknowns;
        _wheels = rig.WheelCount;
        _free = rig.FreeCoords;
        _rimStiffeningLoad = float.MaxValue;
        foreach (var wheel in rig.Wheels)
            _rimStiffeningLoad = MathF.Min(_rimStiffeningLoad, (float)WheelGive.Curve(wheel.Wheel, 1).AtOnset);
        _masses = rig.Masses;
        _totalMass = rig.TotalMass;
        _bodyInertia = Sym3.FromMatrix(rig.TotalInertia);
        _tables = MakeTables(rig, soil);
        _mass = new double[_n * _n];
        _system = new double[_n * _n];
        _systemCopy = new double[_n * _n];
        _y = new double[_n];
        _yNew = new double[_n];
        _momentum = new double[_n];
        _force = new double[_n];
        _stopped = new bool[_n];
        _freeIndex = new int[_n];
        _candidates = new int[_wheels * ObstacleSet.MaxObstacles];
        _candidateCount = new int[_wheels];
        _hitCount = new int[_wheels];
        _hits = new WheelHit[_wheels * MaxHits];
        _rock = new RockContact[_wheels * MaxHits];
        _treadTouching = new bool[_wheels];
        _tread = new TreadResult[_wheels];
        _savedTread = new TreadResult[_wheels];
        _savedRockEnergy = new float[_wheels];
        _motorTorque = new float[_wheels];
        _motorGain = new float[_wheels];
        _motorTarget = new float[_wheels];
        _brakeTorque = new float[_wheels];
        _brakeLimit = new float[_wheels];
        _rockLoad = new float[_wheels];
        _rockEnergy = new float[_wheels];
        _drive = new DriveControl(rig);
    }

    /// <summary>
    /// Hand-over after the craft lost parts (docs/rovers/physics.md, "Hand-over"): this solver, built for the new rig,
    /// starts where <paramref name="old"/> left off. <paramref name="wheelFrom"/>[i] is the old index of new wheel i and
    /// <paramref name="coordFrom"/>[c] the old index of new coordinate c (-1 for one that is new); the surviving wheels
    /// keep their controls, spin, steering, soil and rock memory and traction share, the surviving coordinates their angle and
    /// rate, and the rut field is taken whole. The body's pose and velocity stay with the host. Allocates nothing.
    /// </summary>
    public void TakeOver(RoverSolver old, ReadOnlySpan<int> wheelFrom, ReadOnlySpan<int> coordFrom)
    {
        _state.TakeOver(old._state, wheelFrom, coordFrom);
        _drive.TakeOver(old._drive, wheelFrom, coordFrom);
        for (int i = 0; i < _wheels && i < wheelFrom.Length; i++)
        {
            int k = wheelFrom[i];
            _treadTouching[i] = k >= 0 && k < old._wheels && old._treadTouching[k];
            _tread[i] = k >= 0 && k < old._wheels ? old._tread[k] : default;
        }
    }

    public RoverRig Rig => _rig;
    public RoverState State => _state;
    public SoilDef Soil => _soil;
    public RoverTuning Tuning { get; private set; } = RoverTuning.Default;
    private float _lateralGrip, _lateralResponse;

    /// <summary>Applies between steps, without rebuilding the wheel rig or changing its motion.</summary>
    public void SetTuning(RoverTuning tuning)
    {
        if (Tuning != tuning) Tuning = tuning.Clamped();
    }

    /// <summary>Steering, throttle and brakes per wheel as the drive layer planned them for the last step.</summary>
    public DriveControl Drive => _drive;

    /// <summary>The sprung part was clamped when the mass was last set (see <see cref="RoverRig.MassClamped"/>).</summary>
    public bool MassClamped => _masses.Clamped;

    internal Kinematics Kinematics => _kin;

    public void SetSoil(SoilDef soil)
    {
        if (ReferenceEquals(soil, _soil)) return;
        _soil = soil;
        _tables = MakeTables(_rig, soil);
    }

    /// <summary>New mass and inertia of the whole craft (fuel used, a part dropped that is not part of the rig).</summary>
    public void SetMass(float totalMass, Matrix4x4 totalInertia)
    {
        if (!(totalMass > 0) || !float.IsFinite(totalMass)) return;
        _masses = MassModel.Split(_rig, totalMass, totalInertia);
        _totalMass = totalMass;
        _unsprungMassScale = _masses.PartScale / _rig.Masses.PartScale;
        _bodyInertia = Sym3.FromMatrix(totalInertia);
    }

    private static PressureTable[] MakeTables(RoverRig rig, SoilDef soil)
    {
        var tables = new PressureTable[rig.WheelCount];
        for (int i = 0; i < tables.Length; i++)
        {
            for (int k = 0; k < i; k++)
                if (ReferenceEquals(rig.Wheels[k].Wheel, rig.Wheels[i].Wheel)) tables[i] = tables[k];
            tables[i] ??= new PressureTable(rig.Wheels[i].Wheel, soil);
        }
        return tables;
    }

    /// <summary>
    /// One host step. <paramref name="ground"/> and <paramref name="obstacles"/> are placed with the chassis reference
    /// point at the origin; the impulses the rover gave each obstacle are left in <paramref name="obstacles"/>.
    /// </summary>
    public void Step(in StepInput input, GroundPatch ground, ObstacleSet obstacles, in DriveCommand command, StepReport report)
    {
        // Whatever goes wrong inside (a contact model's bug included), the step fails whole and the state is put back:
        // a throw here would stop the physics of every vehicle near the rover. A try costs nothing until it catches.
        _saving = false;
        _pendingReport = null;
        _pendingObstacles = null;
        try
        {
            StepCore(input, ground, obstacles, command, report);
            if (!report.Failed)
            {
                _pendingReport = report;
                _pendingObstacles = obstacles;
            }
        }
        catch (Exception exception)
        {
            LastThrow = exception;
            LastFailure = StepFailure.Threw;
            if (_saving) Restore(input, obstacles, report);
            else Fail(input, report);
        }
    }

    /// <summary>
    /// The host could not apply all velocities and impulses safely. Undo the latest successful solve exactly once,
    /// before changing its obstacle set or starting another step.
    /// </summary>
    public void RejectHandoff(in StepInput input, ObstacleSet obstacles, StepReport report)
    {
        if (report != _pendingReport || obstacles != _pendingObstacles || report.Failed || obstacles.Count != _obstacleCount) return;
        _pendingReport = null;
        _pendingObstacles = null;
        LastFailure = StepFailure.Handoff;
        Restore(input, obstacles, report);
    }

    [SkipLocalsInit]
    private void StepCore(in StepInput input, GroundPatch ground, ObstacleSet obstacles, in DriveCommand command, StepReport report)
    {
        report.Failed = report.Regularised = report.Explicit = false;
        report.Substeps = report.WheelsTouching = 0;
        report.ActiveAids = DriveAids.None;
        report.WheelForce = default;
        report.Weight = input.MeasureForces ? _totalMass * input.Gravity : 0;
        Array.Clear(report.Wheels);
        int obstacleCount = _obstacleCount = obstacles.Count;
        _movingCount = 0;
        for (int o = 0; o < obstacleCount; o++)
        {
            obstacles.ImpulseOn(o) = default;
            obstacles.AngularImpulseOn(o) = default;
            ref readonly ConvexShape shape = ref obstacles[o];
            if (shape.InverseMass == 0 && shape.Velocity == default && shape.AngularVelocity == default) continue;
            _moving[_movingCount++] = o;
            _obstaclePosition[o] = shape.Position;
            _obstacleOffset[o] = shape.BodyOffset;
            _obstacleVelocity[o] = shape.Velocity;
            _obstacleSpin[o] = shape.AngularVelocity;
            _obstacleOrientation[o] = shape.Orientation;
        }
        if (!Usable(input))
        {
            LastFailure = StepFailure.Input;
            Fail(input, report);
            return;
        }
        _saved.Save(_state);
        _drive.Mark();
        _tread.CopyTo(_savedTread, 0);
        _rockEnergy.CopyTo(_savedRockEnergy, 0);
        _state.Ruts.Mark();
        _saving = true;

        float dt = input.Dt;
        Quaternion orientation = Quaternion.Normalize(input.Orientation);
        Vector3 localVelocity = Vector3.Transform(input.Velocity, Quaternion.Conjugate(orientation));
        // All wheels share the chassis speed, even when one spins freely or locks under braking.
        float planarSpeed = new Vector2(localVelocity.Y, localVelocity.Z).Length();
        float boost = Tuning.GripAtSpeed(planarSpeed, input.Gravity);
        // Too much peak side force trips the rover in a hard skid. Build force earlier instead.
        float strength = MathF.Min(1.5f, 1 + 0.25f * (boost - 1));
        _lateralGrip = Tuning.LateralGrip * strength;
        _lateralResponse = Tuning.LateralResponse * (boost / strength);
        _drive.Plan(command, localVelocity, input.Gravity, dt, _state.Steer,
            Vector3.Transform(input.AngularVelocity, Quaternion.Conjugate(orientation)).X, Tuning.SteeringAtSpeed,
            DriverAids.CorneringBudget(_soil.SteeringLimitG * MathF.Max(0, input.Gravity), boost, planarSpeed, localVelocity.Y));

        // Start: the host's chassis velocity, the state's rates and spins.
        Vector3 origin = default;
        Span<double> y = _y, yNew = _yNew, p = _momentum, f = _force, m = _mass, a = _system;
        LoadUnknowns(input.Velocity, input.AngularVelocity, y);
        _kin.Update(_masses, _state.Q, _state.Steer, orientation, origin);
        _kin.BuildMass(m, _n);
        Multiply(m, y, p);
        // A newly locked wheel gives its momentum to the rest of the rover before the tread meets the ground.
        if (_drive.AnyLocked && StopLockedWheels(y)) KeepMomentumAtStops(y);
        _kin.ComputeVelocities(y);
        BroadPhase(obstacles, dt);
        int substeps = ForcedSubsteps > 0 ? ForcedSubsteps : CountSubsteps(ground, obstacles, dt, input.Gravity);
        float hBase = dt / substeps;

        double startRock = 0;
        for (int i = 0; i < _wheels; i++) startRock += _rockEnergy[i];
        _metRockEnergy = 0;
        double startTread = TreadEnergy();
        double startEnergy = StartBudget(input, y, dt) + SpringEnergy() + startTread + ObstacleBudget(obstacles, input.Velocity);

        // The host moves the body through the whole dt whatever happens here, so the substeps always add up to dt:
        // one that would carry a fast wheel past its first touch of a shape is cut short there and the rest follows.
        float done = 0;
        int pieces = 0, maxPieces = 3 * substeps;
        for (int step = 0; done < dt; step++)
        {
            if (step > 0)
            {
                _kin.Update(_masses, _state.Q, _state.Steer, orientation, origin);
                _kin.BuildMass(m, _n);
                _kin.ComputeVelocities(y);
            }
            float h = MathF.Min(hBase, dt - done);
            if (pieces < maxPieces - 1) h *= MathF.Max(FirstTouch(obstacles, h), MinPiece);
            if (pieces >= maxPieces - 1 || dt - done - h < SliverShare * hBase) h = dt - done;
            bool last = done + h >= dt;
            pieces++;

            // A = M, f = F0: what the host adds (every mass accelerated alike), the hinges' centrifugal pull.
            m.Slice(0, _n * _n).CopyTo(a);
            f.Slice(0, _n).Clear();
            AddHostAcceleration(input.Acceleration, input.AngularAcceleration);
            _kin.AddHingeBias(f);
            // The first three momentum rows are total linear momentum. Take out the non-contact force already
            // assembled in those rows to recover what the wheel solve actually applied, including implicit grip.
            bool measure = last && input.MeasureForces;
            double baselineX = measure ? p[0] + h * f[0] : 0;
            double baselineY = measure ? p[1] + h * f[1] : 0;
            double baselineZ = measure ? p[2] + h * f[2] : 0;
            AddSuspension(h);
            _tractionReducedLimits = 0;
            for (int i = 0; i < _wheels; i++)
            {
                AddWheel(i, ground, obstacles, command, input.Gravity, h, step > 0, ref report.Wheels[i].MotorTorqueLimit);
            }

            // y' = A^-1 (p + h f).
            if (!SolveSystem(yNew, h, report))
            {
                LastFailure = StepFailure.Solve;
                Restore(input, obstacles, report);
                return;
            }

            // Forces actually used, for impulses and the report: velocities of the solved state at this pose.
            _kin.ComputeVelocities(yNew);
            ApplyRockReactions(obstacles, h, last, pieces == 1, report);

            Multiply(m, yNew, p);
            if (measure)
                report.WheelForce = new Vector3((float)((p[0] - baselineX) / h),
                    (float)((p[1] - baselineY) / h), (float)((p[2] - baselineZ) / h));
            Advance(yNew, h, ref orientation, ref origin);
            if (ClampCoordinates(yNew)) KeepMomentumAtStops(yNew);
            // The angular rows are about the reference point, which moved: carry them to its new place.
            var linear = new Vector3((float)p[0], (float)p[1], (float)p[2]);
            var moved = new Vector3((float)yNew[0], (float)yNew[1], (float)yNew[2]) * h;
            Vector3 shift = Vector3.Cross(moved, linear);
            p[3] -= shift.X;
            p[4] -= shift.Y;
            p[5] -= shift.Z;
            if (_movingCount != 0) MoveObstacles(obstacles, h);
            // A wheel that starts the step inside a rock holds the energy of that overlap, known once it is met.
            // So does a tread pressed into the ground on landing.
            if (pieces == 1) startEnergy += Math.Max(0, _metRockEnergy - startRock) + Math.Max(0, TreadEnergy() - startTread);
            yNew.Slice(0, _n).CopyTo(y);
            done = last ? dt : done + h;
        }
        if (ThrowMidStepForCheck) throw new InvalidOperationException("thrown for a check, after the state changed");
        report.Substeps = pieces;

        // The velocity handed back is the one that, after the host's own pose step, starts the next step with the
        // momentum this one ended with (docs/rovers/physics.md, "Handing the velocity back").
        _kin.Update(_masses, _state.Q, _state.Steer, orientation, origin);
        _kin.BuildMass(m, _n);
        m.Slice(0, _n * _n).CopyTo(a);
        if (_drive.AnyLocked) ConstrainWheelSpins(a, p);
        if (!LinearSolve.Factor(a, _n))
        {
            LastFailure = StepFailure.Solve;
            Restore(input, obstacles, report);
            return;
        }
        HandOver(input, orientation, origin, y, out Vector3 poseVelocity, out Vector3 poseRate);

        report.Velocity = poseVelocity - input.Acceleration * dt;
        report.AngularVelocity = poseRate - input.AngularAcceleration * dt;
        bool finite = AllFinite(y) && Finite(report.Velocity) && Finite(report.AngularVelocity) && double.IsFinite(startEnergy);
        for (int o = 0; o < obstacleCount; o++)
            finite &= Finite(obstacles.ImpulseOn(o)) && Finite(obstacles.AngularImpulseOn(o));
        if (!finite || !Plausible(input, y, startEnergy))
        {
            LastFailure = finite ? StepFailure.Implausible : StepFailure.NotFinite;
            Restore(input, obstacles, report);
            return;
        }
        PutBack(obstacles);
        StoreUnknowns(y);
        _state.FailedInRow = 0;
        ObserveDrive(y, dt);
        int touching = 0;
        for (int i = 0; i < _wheels; i++) if (report.Wheels[i].TouchingSoil || report.Wheels[i].TouchingRock) touching++;
        report.WheelsTouching = touching;
        report.ActiveAids = _drive.ActiveAids;
    }

    private static bool Usable(in StepInput input) =>
        input.Dt > 0 && input.Dt < 1 && Finite(input.Velocity) && Finite(input.AngularVelocity) && Finite(input.Acceleration)
        && Finite(input.AngularAcceleration) && input.Orientation.LengthSquared() is > 1e-6f and < float.PositiveInfinity
        && float.IsFinite(input.Gravity);

    private void Fail(in StepInput input, StepReport report)
    {
        report.Failed = true;
        report.ActiveAids = DriveAids.None;
        report.Velocity = input.Velocity;
        report.AngularVelocity = input.AngularVelocity;
        _state.FailedInRow++;
    }

    /// <summary>Undo a failed step, including the treads, drive and obstacles. The host keeps its velocity.</summary>
    private void Restore(in StepInput input, ObstacleSet obstacles, StepReport report)
    {
        ClearImpulses(obstacles, _obstacleCount);
        PutBack(obstacles);
        _saved.Restore(_state);
        _drive.Undo();
        _savedTread.CopyTo(_tread, 0);
        _savedRockEnergy.CopyTo(_rockEnergy, 0);
        for (int i = 0; i < _wheels; i++) _treadTouching[i] = _tread[i].Touching;
        _state.Ruts.Undo();
        // A failed step leaves no trustworthy separating directions or plate sweeps.
        Array.Clear(_hitCount);
        foreach (var memory in _state.Contact) memory.Clear();
        Fail(input, report);
    }

    // ---- Handing the velocity back ----

    /// <summary>
    /// Chassis velocity and rate for the host, and in <paramref name="y"/> the state the next step starts from: the
    /// rate is the one that, turned by the host and changed by its gyroscopic step (<see cref="HostPose"/>), leaves the
    /// chassis with this step's momentum at the pose it reaches. Newton on the six chassis unknowns, Jacobian by
    /// differences. <c>_system</c> holds the factor of the end pose's mass matrix about <paramref name="origin"/>.
    /// </summary>
    [SkipLocalsInit]
    private void HandOver(in StepInput input, Quaternion end, Vector3 origin, Span<double> y, out Vector3 velocity, out Vector3 rate)
    {
        Span<double> x = stackalloc double[6], r = stackalloc double[6], best = stackalloc double[6],
            trial = stackalloc double[6], rTrial = stackalloc double[6], jac = stackalloc double[36], work = stackalloc double[36];
        Quaternion start = Quaternion.Normalize(input.Orientation);
        Vector3 centre = _kin.CentreOfMass() - origin;

        // First guess: the velocity of the end pose itself.
        _momentum.AsSpan(0, _n).CopyTo(y);
        LinearSolve.Solve(_system, _n, y);
        for (int k = 0; k < 6; k++) x[k] = y[k];
        double norm = HandOverResidual(input.Dt, start, end, centre, x, r);
        x.CopyTo(best);
        double bestNorm = norm;
        double scale = 1;
        for (int k = 0; k < 6; k++) scale = Math.Max(scale, Math.Abs(x[k]));
        double tolerance = 1e-7 * scale;

        if (norm > tolerance)
        {
            // Columns of dr/dx by forward differences; the residual is nearly linear, so one Jacobian serves.
            for (int c = 0; c < 6; c++)
            {
                x.CopyTo(trial);
                double eps = 1e-3 * Math.Max(1, Math.Abs(x[c]));
                trial[c] += eps;
                HandOverResidual(input.Dt, start, end, centre, trial, rTrial);
                for (int k = 0; k < 6; k++) jac[k * 6 + c] = (rTrial[k] - r[k]) / eps;
            }
            for (int iteration = 0; iteration < 6 && norm > tolerance; iteration++)
            {
                jac.CopyTo(work);
                r.CopyTo(rTrial);
                if (!SolveSmall(work, rTrial, 6)) break;
                for (int k = 0; k < 6; k++) x[k] -= rTrial[k];
                norm = HandOverResidual(input.Dt, start, end, centre, x, r);
                if (!(norm < bestNorm)) continue;
                bestNorm = norm;
                x.CopyTo(best);
            }
        }

        HandOverError = bestNorm;
        // The state at the chosen velocity; _yNew keeps it in the end pose's axes for the plausibility check.
        HandOverResidual(input.Dt, start, end, centre, best, r);
        Quaternion turn = HostTurn(input.Dt, start, end, best);
        Span<double> b = _yNew;
        Vector3 vt = Vector3.Transform(new Vector3((float)b[0], (float)b[1], (float)b[2]), turn);
        Vector3 wt = Vector3.Transform(new Vector3((float)b[3], (float)b[4], (float)b[5]), turn);
        y[0] = vt.X; y[1] = vt.Y; y[2] = vt.Z;
        y[3] = wt.X; y[4] = wt.Y; y[5] = wt.Z;
        for (int k = 6; k < _n; k++) y[k] = b[k];
        velocity = new Vector3((float)best[0], (float)best[1], (float)best[2]);
        rate = new Vector3((float)best[3], (float)best[4], (float)best[5]);
    }

    /// <summary>The turn from the solver's end pose to the pose the host reaches with the rate in <paramref name="x"/>.</summary>
    private static Quaternion HostTurn(float dt, Quaternion start, Quaternion end, ReadOnlySpan<double> x)
    {
        Quaternion reached = HostPose.Turn(start, new Vector3((float)x[3], (float)x[4], (float)x[5]), dt);
        return Quaternion.Normalize(reached * Quaternion.Conjugate(end));
    }

    /// <summary>
    /// For chassis velocity and rate x as handed to the host: r = x - (what the host will start the next step with,
    /// computed back from it) against the momentum this step ended with. Leaves the solved state in end-pose axes in
    /// <c>_yNew</c>. Returns the largest |r|.
    /// </summary>
    private double HandOverResidual(float dt, Quaternion start, Quaternion end, Vector3 centre, ReadOnlySpan<double> x, Span<double> r)
    {
        var v = new Vector3((float)x[0], (float)x[1], (float)x[2]);
        var w = new Vector3((float)x[3], (float)x[4], (float)x[5]);
        Quaternion reached = HostPose.Turn(start, w, dt);
        Quaternion turn = Quaternion.Normalize(reached * Quaternion.Conjugate(end));
        Quaternion back = Quaternion.Conjugate(turn);
        ReadOnlySpan<double> p = _momentum;
        var linear = new Vector3((float)p[0], (float)p[1], (float)p[2]);
        // Kept about the centre of mass: the host puts the rover a little off the solver's own end pose (by order dt^2,
        // moved by v dt and turned about the reference point), and any such offset times the linear momentum would
        // otherwise show up as spin. So the spin about the centre is carried, and the reference point's share follows
        // the centre where the turn puts it.
        var angular = new Vector3((float)p[3], (float)p[4], (float)p[5])
            + Vector3.Cross(Vector3.Transform(centre, turn) - centre, linear);
        // The reached pose is the end pose turned by `turn` about the reference point: M there is T M_end T^T.
        Vector3 lb = Vector3.Transform(linear, back), ab = Vector3.Transform(angular, back);
        Span<double> b = _yNew;
        b[0] = lb.X; b[1] = lb.Y; b[2] = lb.Z;
        b[3] = ab.X; b[4] = ab.Y; b[5] = ab.Z;
        for (int k = 6; k < _n; k++) b[k] = p[k];
        LinearSolve.Solve(_system, _n, b);
        Vector3 vt = Vector3.Transform(new Vector3((float)b[0], (float)b[1], (float)b[2]), turn);
        Vector3 wt = Vector3.Transform(new Vector3((float)b[3], (float)b[4], (float)b[5]), turn);
        Vector3 after = HostPose.Gyro(reached, w, _bodyInertia, dt);
        Vector3 rv = v - vt, rw = after - wt;
        r[0] = rv.X; r[1] = rv.Y; r[2] = rv.Z;
        r[3] = rw.X; r[4] = rw.Y; r[5] = rw.Z;
        double largest = 0;
        for (int k = 0; k < 6; k++) largest = Math.Max(largest, Math.Abs(r[k]));
        return double.IsFinite(largest) ? largest : double.PositiveInfinity;
    }

    /// <summary>Gaussian elimination with partial pivoting; <paramref name="a"/> is destroyed, the answer is left in <paramref name="b"/>.</summary>
    private static bool SolveSmall(Span<double> a, Span<double> b, int n)
    {
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < n; row++) if (Math.Abs(a[row * n + col]) > Math.Abs(a[pivot * n + col])) pivot = row;
            double d = a[pivot * n + col];
            if (!(Math.Abs(d) > 1e-12)) return false;
            if (pivot != col)
            {
                for (int k = 0; k < n; k++) (a[col * n + k], a[pivot * n + k]) = (a[pivot * n + k], a[col * n + k]);
                (b[col], b[pivot]) = (b[pivot], b[col]);
            }
            for (int row = col + 1; row < n; row++)
            {
                double f = a[row * n + col] / d;
                if (f == 0) continue;
                for (int k = col; k < n; k++) a[row * n + k] -= f * a[col * n + k];
                b[row] -= f * b[col];
            }
        }
        for (int row = n - 1; row >= 0; row--)
        {
            double s = b[row];
            for (int k = row + 1; k < n; k++) s -= a[row * n + k] * b[k];
            b[row] = s / a[row * n + row];
        }
        return true;
    }

    // ---- Plausibility ----

    /// <summary>
    /// Most kinetic energy the step can end with, apart from the host's own acceleration and what the springs and rock
    /// contacts hold (added by the caller): what it starts with, what the motors can give at full power, and the work of
    /// the ground holding the craft against the host's acceleration.
    /// </summary>
    private double StartBudget(in StepInput input, ReadOnlySpan<double> y, float dt)
    {
        double kinetic = 0;
        for (int k = 0; k < _n; k++) kinetic += 0.5 * y[k] * _momentum[k];
        double motors = 0;
        foreach (var motor in _drive.Motors) if (motor is not null) motors += motor.PeakPower * dt * _masses.PartScale;
        double mass = _totalMass;
        double push = mass * input.Acceleration.Length() * dt;
        double speed = input.Velocity.Length() + input.Acceleration.Length() * dt;
        return kinetic + motors + push * speed;
    }

    /// <summary>
    /// Energy a moving shape can bring in: a loose one its own kinetic energy relative to the rover, a fixed one (a moving
    /// platform) what bouncing the whole rover off it at twice its relative speed would give.
    /// </summary>
    private double ObstacleBudget(ObstacleSet obstacles, Vector3 velocity)
    {
        double sum = 0;
        for (int o = 0; o < obstacles.Count; o++)
        {
            if (obstacles.BodyIndex(o) != o) continue;
            ref ConvexShape shape = ref obstacles[o];
            double speed = (shape.Velocity - velocity).Length() + shape.AngularVelocity.Length() * obstacles.BodyReach(o);
            if (!(speed > 0)) continue;
            sum += shape.InverseMass > 0 ? 0.5 * speed * speed / shape.InverseMass : 2 * _totalMass * speed * speed;
        }
        return sum;
    }

    /// <summary>A failed step hands no push to the shapes it touched.</summary>
    private static void ClearImpulses(ObstacleSet obstacles, int count)
    {
        for (int o = 0; o < count; o++)
        {
            obstacles.ImpulseOn(o) = default;
            obstacles.AngularImpulseOn(o) = default;
        }
    }

    /// <summary>Elastic energy of the treads pressed into the ground, N^2 / 2 k per wheel, from the last tread results.</summary>
    private double TreadEnergy()
    {
        double sum = 0;
        for (int i = 0; i < _wheels; i++)
        {
            ref readonly TreadResult t = ref _tread[i];
            if (!t.Touching || !(t.NormalForce > 0)) continue;
            float k = t.NormalStiffness > 0 ? t.NormalStiffness : _rig.Wheels[i].Wheel.RadialStiffness;
            sum += (double)t.NormalForce * t.NormalForce / (2 * k);
        }
        return sum;
    }

    /// <summary>
    /// A step that ends with more than twice the energy it could have, plus that of 1 m/s, is a failed step: a solve can
    /// be finite and still absurd (a 1 kg rover at 1/20 s once came back at 2e10 m/s).
    /// </summary>
    private bool Plausible(in StepInput input, ReadOnlySpan<double> y, double budget)
    {
        // The end state without the host's acceleration, in the end pose's axes (where _mass holds M; the host's pose
        // differs from it by a turn of order dt^2, which does not matter here).
        Vector3 a = input.Acceleration * input.Dt, alpha = input.AngularAcceleration * input.Dt;
        Span<double> u = _force;
        ReadOnlySpan<double> b = _yNew;
        for (int k = 0; k < _n; k++) u[k] = b[k];
        u[0] -= a.X; u[1] -= a.Y; u[2] -= a.Z;
        u[3] -= alpha.X; u[4] -= alpha.Y; u[5] -= alpha.Z;
        double kinetic = 0;
        int n = _n;
        ReadOnlySpan<double> m = _mass;
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            for (int k = 0; k < n; k++) s += m[i * n + k] * u[k];
            kinetic += 0.5 * u[i] * s;
        }
        double floor = 0.5 * _totalMass;   // 1 m/s
        return kinetic <= 2 * budget + floor;
    }

    private void LoadUnknowns(Vector3 v, Vector3 w, Span<double> y)
    {
        y[0] = v.X; y[1] = v.Y; y[2] = v.Z;
        y[3] = w.X; y[4] = w.Y; y[5] = w.Z;
        for (int c = 0; c < _rig.CoordCount; c++)
        {
            int u = _rig.CoordUnknown[c];
            if (u >= 0) y[u] = _state.Qd[c];
        }
        for (int i = 0; i < _wheels; i++) y[6 + _free + i] = _state.Spin[i];
    }

    private void StoreUnknowns(ReadOnlySpan<double> y)
    {
        for (int c = 0; c < _rig.CoordCount; c++)
        {
            int u = _rig.CoordUnknown[c];
            _state.Qd[c] = u >= 0 ? (float)y[u] : 0;
        }
        for (int i = 0; i < _wheels; i++) _state.Spin[i] = (float)y[6 + _free + i];
    }

    private void Multiply(ReadOnlySpan<double> matrix, ReadOnlySpan<double> x, Span<double> result)
    {
        int n = _n;
        for (int i = 0; i < n; i++)
        {
            double s = 0;
            var row = matrix.Slice(i * n, n);
            for (int k = 0; k < n; k++) s += row[k] * x[k];
            result[i] = s;
        }
    }

    // A locked wheel still contributes its mass, contact and axle inertia to the chassis. Replace only its
    // relative spin equation by s = 0, including in the final solve that maps momentum back to the host's pose.
    private void ConstrainWheelSpins(Span<double> a, Span<double> rhs)
    {
        for (int i = 0; i < _wheels; i++)
        {
            if (_drive.WheelControls[i].Mode != WheelMode.Locked) continue;
            int u = 6 + _free + i;
            for (int k = 0; k < _n; k++) a[k * _n + u] = a[u * _n + k] = 0;
            a[u * _n + u] = 1;
            rhs[u] = 0;
        }
    }

    private bool SolveSystem(Span<double> b, float h, StepReport report)
    {
        while (true)
        {
            for (int k = 0; k < _n; k++) b[k] = _momentum[k] + h * _force[k];
            if (_drive.AnyLocked) ConstrainWheelSpins(_system, b);
            if (!SolveLinearSystem(b, report)) return false;
            if (!SaturateMotors(b, h, report)) return true;
            _systemCopy.CopyTo(_system, 0);
        }
    }

    /// <summary>
    /// Solves A y' = b in place in <paramref name="b"/>. A pivot that is not positive gets 1e-3 trace / n on the
    /// diagonal and one more try; then the stiffness is dropped (explicit forces) and flagged.
    /// </summary>
    private bool SolveLinearSystem(Span<double> b, StepReport report)
    {
        Span<double> a = _system, copy = _systemCopy;
        int n = _n;
        a.Slice(0, n * n).CopyTo(copy);
        if (!LinearSolve.Factor(a, n))
        {
            report.Regularised = true;
            copy.Slice(0, n * n).CopyTo(a);
            double trace = 0;
            for (int i = 0; i < n; i++) trace += copy[i * n + i];
            double add = 1e-3 * trace / n;
            if (!(add > 0) || !double.IsFinite(add)) return false;
            for (int i = 0; i < n; i++) a[i * n + i] += add;
            if (!LinearSolve.Factor(a, n))
            {
                report.Explicit = true;
                _mass.AsSpan(0, n * n).CopyTo(a);
                if (_drive.AnyLocked) ConstrainWheelSpins(a, b);
                if (!LinearSolve.Factor(a, n)) return false;
            }
        }
        LinearSolve.Solve(a, n, b);
        return AllFinite(b);
    }

    private bool AllFinite(ReadOnlySpan<double> v)
    {
        for (int i = 0; i < _n; i++) if (!double.IsFinite(v[i])) return false;
        return true;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);

    // ---- Rows of the system ----

    /// <summary>A += h^2 k g g^T: a spring along the row.</summary>
    private void Stiff(int count, float k, float h) => AddOuter(count, (double)h * h * k);

    /// <summary>A damper along the row toward the row velocity <paramref name="target"/>: A += h c g g^T, f += c target g.</summary>
    private void Damp(int count, float c, float target, float h)
    {
        AddOuter(count, (double)h * c);
        Push(count, c * target);
    }

    /// <summary>A force linearised in the row velocity u: F(u') = F(u) - rate (u' - u), with F(u) pushed separately.</summary>
    private void Linearised(int count, float rate, float h) => Damp(count, rate, RowVelocity(count), h);

    /// <summary>f += F g.</summary>
    private void Push(int count, float force)
    {
        Span<double> f = _force;
        for (int k = 0; k < count; k++) f[_rowIndex[k]] += force * _rowValue[k];
    }

    private float RowVelocity(int count)
    {
        double s = 0;
        for (int k = 0; k < count; k++) s += _rowValue[k] * _y[_rowIndex[k]];
        return (float)s;
    }

    private void AddOuter(int count, double scale)
    {
        if (!(scale > 0)) return;
        Span<double> a = _system;
        int n = _n;
        for (int r = 0; r < count; r++)
        {
            double gr = scale * _rowValue[r];
            int row = _rowIndex[r] * n;
            // Factor reads only the lower triangle. A single-entry row updates its own diagonal.
            // A wheel row starts with chassis indices 0..5 in order. Joint indices may be
            // unsorted, so keep their full rows.
            int columns = r < 6 ? r + 1 : count;
            for (int c = 0; c < columns; c++) a[row + _rowIndex[c]] += gr * _rowValue[c];
        }
    }

    /// <summary>A row on one unknown alone (a coordinate or a wheel's spin).</summary>
    private int SingleRow(int unknown)
    {
        _rowIndex[0] = unknown;
        _rowValue[0] = 1;
        return 1;
    }

    private int WheelRow(int wheel, Vector3 point, Vector3 d, Vector3 e) => _kin.WheelRow(wheel, point, d, e, _rowIndex, _rowValue);

    // ---- Forces ----

    /// <summary>The host accelerates every mass alike (and turns the craft as one): F = M [a, alpha, 0].</summary>
    private void AddHostAcceleration(Vector3 acceleration, Vector3 angular)
    {
        Span<double> f = _force;
        ReadOnlySpan<double> m = _mass;
        int n = _n;
        for (int i = 0; i < n; i++)
        {
            var row = m.Slice(i * n, 6);
            f[i] += row[0] * acceleration.X + row[1] * acceleration.Y + row[2] * acceleration.Z
                + row[3] * angular.X + row[4] * angular.Y + row[5] * angular.Z;
        }
    }

    /// <summary>
    /// Spring toward the free angle, bump and rebound damping, progressive end stops over the last 15 % of travel,
    /// and dry friction (docs/rovers/physics.md, "Suspension forces").
    /// </summary>
    private void AddSuspension(float h)
    {
        var coords = _rig.Coords;
        for (int c = 0; c < coords.Length; c++)
        {
            int u = _rig.CoordUnknown[c];
            if (u < 0) continue;
            var spec = coords[c];
            float q = _state.Q[c], qd = (float)_y[u];
            int row = SingleRow(u);
            float force = -spec.Spring * (q - spec.FreeAngle - _drive.RideOffset[c]);
            float stiffness = spec.Spring;
            float damping = qd > 0 ? spec.BumpDamping : spec.ReboundDamping;

            float zone = StopZone * (spec.Max - spec.Min);
            if (zone > 0)
            {
                // Force k p^2 / (2 zone) into the stop: stiffness k p / zone, k at the end of travel.
                float into = q - (spec.Max - zone), sign = -1;
                if (q < spec.Min + zone)
                {
                    into = spec.Min + zone - q;
                    sign = 1;
                }
                if (into > 0)
                {
                    float k = _rig.StopStiffness[c];
                    force += sign * k * into * into / (2 * zone);
                    stiffness += k * into / zone;
                    // Damping into the stop only, growing with depth, so it never pulls the wheel back in.
                    if (qd * sign < 0) damping += _rig.StopDamping[c] * MathF.Min(1, into / zone);
                }
            }
            Push(row, force);
            Stiff(row, stiffness, h);
            Damp(row, damping, 0, h);
            if (spec.Friction > 0)
            {
                float t = MathF.Tanh(qd / FrictionSpeed);
                Push(row, -spec.Friction * t);
                Linearised(row, spec.Friction / FrictionSpeed * (1 - t * t), h);
            }
        }
    }

    /// <summary>Soil, rocks, motor, brake and rolling loss on one wheel.</summary>
    private void AddWheel(int i, GroundPatch ground, ObstacleSet obstacles, in DriveCommand command, float gravity, float h,
        bool integrated, ref float motorLimit)
    {
        var mount = _rig.Wheels[i];
        var spec = mount.Wheel;
        int body = _kin.WheelBody(i);
        Vector3 hub = _kin.Hub[i], axle = _kin.Axle[i];
        Vector3 hubVelocity = _kin.BodyVelocity[body], omega = _kin.BodyOmega[body];
        float unsprung = _rig.UnsprungMass[i] * _unsprungMassScale;
        float load = 0;

        // Soil: evaluated once per substep with dt = h, which advances the tread's state by the slip of the velocity
        // the last substep solved; the solve then sees the force linearised in the new velocity.
        ref TreadResult tread = ref _tread[i];
        // An existing contact always needs evaluation, including the first substep off the ground.
        if (_treadTouching[i] || NearGround(ground, hub, spec, hubVelocity.Length() * h))
        {
            TreadContact.Evaluate(spec, _soil, _tables[i], ground, _state.Ruts, hub, axle, hubVelocity, omega, gravity, h,
                ref _state.Shear[i], out tread, _lateralGrip, _lateralResponse);
            _treadTouching[i] = tread.Touching;
        }
        else tread = default;

        if (tread.Touching)
        {
            int row = WheelRow(i, hub, tread.Force, tread.TorqueAtHub);
            Push(row, 1);
            Vector3 n = tread.Normal;
            row = WheelRow(i, hub, n, default);
            Stiff(row, tread.NormalStiffness, h);
            // The tread has no damping of its own along the normal; the solver's never pulls.
            float c = 2 * SoilDampingRatio * MathF.Sqrt(MathF.Max(tread.NormalStiffness, 0) * unsprung);
            float approach = Vector3.Dot(n, hubVelocity);
            if (approach > 0) c = MathF.Min(c, tread.NormalForce / approach);
            Damp(row, c, 0, h);
            AddTreadShear(i, in tread, hub, axle, h);
            load += tread.NormalForce;
        }

        // Rocks.
        float rockLoad = 0;
        if (_candidateCount[i] > 0) rockLoad = AddRocks(i, obstacles, hub, axle, hubVelocity, omega, unsprung, h, integrated);
        else
        {
            _state.Contact[i].NextSample();
            _hitCount[i] = 0;
        }
        load += rockLoad;
        _rockLoad[i] = rockLoad;

        // Rolling loss, from the whole load.
        int spinRow = 6 + _free + i;
        float spin = (float)_y[spinRow];
        if (load > 0 && spec.RollingResistance > 0)
        {
            int row = SingleRow(spinRow);
            float scale = spec.RollingResistance * load * spec.Radius;
            float t = MathF.Tanh(spin / RollingSpeed);
            Push(row, -scale * t);
            Linearised(row, scale / RollingSpeed * (1 - t * t), h);
        }

        AddDrive(i, mount, command, spin, h, ref motorLimit);
    }

    /// <summary>
    /// The tread's shear, linearised in the slip of its contact centre along the tread and across it.
    /// </summary>
    private void AddTreadShear(int i, in TreadResult tread, Vector3 hub, Vector3 axle, float h)
    {
        Vector3 down = Vector3.Dot(tread.Normal, axle) * axle - tread.Normal;
        float length = down.Length();
        if (!(length > 1e-3f)) return;
        Vector3 forward = Vector3.Cross(axle, down / length);
        Vector2 rate = ShearRate(in tread, h);
        int row = WheelRow(i, tread.Centre, forward, default);
        Linearised(row, rate.X, h);
        row = WheelRow(i, tread.Centre, axle, default);
        Linearised(row, rate.Y, h);
    }

    /// <summary>
    /// -d(shear force) / d(slip speed), along and across, over a substep of length h: the tread's tangent stiffness times
    /// h plus its damping (the renewal of the shear state is already inside both).
    /// </summary>
    private static Vector2 ShearRate(in TreadResult tread, float h) =>
        Vector2.Max(tread.ShearStiffness * h + tread.ShearDamping, Vector2.Zero);

    /// <summary>
    /// Contacts with solid shapes (docs/rovers/physics.md, "Obstacles"): normal force k depth with damping that never
    /// pulls, grip held as a tangential force up to mu N. Hits that split one depth (a wheel flat on a face) share the
    /// force law of the whole depth. Returns the normal load.
    /// </summary>
    private float AddRocks(int i, ObstacleSet obstacles, Vector3 hub, Vector3 axle, Vector3 hubVelocity, Vector3 omega, float unsprung,
        float h, bool integrated)
    {
        var spec = _rig.Wheels[i].Wheel;
        Span<WheelHit> hits = _hits.AsSpan(i * MaxHits, MaxHits);
        ContactQueries += _candidateCount[i];
        int count = WheelContact.Find(spec, hub, axle, obstacles, _candidates.AsSpan(i * ObstacleSet.MaxObstacles, _candidateCount[i]), hits,
            _state.Contact[i], hubVelocity, h, integrated);
        _hitCount[i] = count;
        Span<GripState> grips = _state.Grip.AsSpan(i * RoverState.GripSlots, RoverState.GripSlots);
        Span<GripState> before = stackalloc GripState[RoverState.GripSlots];
        grips.CopyTo(before);
        grips.Clear();
        Span<int> previousOf = stackalloc int[MaxHits], nextOf = stackalloc int[RoverState.GripSlots];
        Span<float> claimedDepth = stackalloc float[RoverState.GripSlots];
        MatchGrips(obstacles, hits.Slice(0, count), before, previousOf, nextOf, claimedDepth);
        float total = 0;
        for (int k = 0; k < count; k++)
        {
            _rock[i * MaxHits + k] = default;
            ref WheelHit hit = ref hits[k];
            ref ConvexShape shape = ref obstacles[hit.Obstacle];
            // Hits of one surface split one depth: the force law takes the whole and each its share.
            float whole = 0;
            for (int e = 0; e < count; e++)
                if (Vector3.Dot(hits[e].Normal, hit.Normal) >= 0.9998f) whole += hits[e].Depth;
            if (!(hit.Depth > 0) || !(whole > 0)) continue;
            float share = hit.Depth / whole;
            float spring = WheelGive.Force(spec, whole, out float slope);
            float normalForce = spring * share;
            float k1 = slope * share;

            Vector3 n = hit.Normal, point = hit.Point;
            Vector3 wheelVelocity = hubVelocity + Vector3.Cross(omega, point - hub);
            Vector3 shapeVelocity = shape.VelocityAt(point);
            Vector3 relative = wheelVelocity - shapeVelocity;
            float closing = Vector3.Dot(n, relative);
            float c = 2 * RockDampingRatio * MathF.Sqrt(k1 * unsprung);
            // Past the inner stop the rim is on the rock: closing speed goes in one substep, so no speed drives a hub
            // into a rock (a 60 kg wheel at 40 m/s would otherwise need 0.3 m of the stop's spring to stop).
            float rim = spec.StopTravel > 0 ? spec.StopTravel : 0.3f * spec.Radius;
            if (whole > rim && closing < 0) c = MathF.Max(c, share * _kin.TotalMass / h);
            if (closing > 0) c = MathF.Min(c, normalForce / closing);

            // A loose rock gives way within the substep: its velocity after it, u + F h / m (m its mass along n at the
            // point, inertia included), solved together with the wheel's, scales the whole row by 1 / (1 + h B / m).
            float looseNormal = LooseInverseMass(in shape, point, n);
            if (looseNormal > 0)
            {
                float give = 1 / (1 + h * (c + h * k1) * looseNormal);
                normalForce *= give;
                k1 *= give;
                c *= give;
            }

            int row = WheelRow(i, point, n, default);
            Push(row, normalForce);
            Stiff(row, k1, h);
            float shapeNormalSpeed = Vector3.Dot(n, shapeVelocity);
            Damp(row, c, shapeNormalSpeed, h);

            // Grip: tangent axes along the rolling direction and across it.
            Vector3 t1 = Vector3.Cross(n, axle);
            if (t1.LengthSquared() < 1e-6f) t1 = Vector3.Cross(n, MathF.Abs(n.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY);
            t1 = Vector3.Normalize(t1);
            Vector3 t2 = Vector3.Cross(n, t1);
            var slip = new Vector2(Vector3.Dot(t1, relative), Vector3.Dot(t2, relative));
            float mu = spec.RockGrip * (shape.Grip > 0 ? shape.Grip : 1);
            float limit = mu * normalForce;
            float stiffness = limit / GripTravel;
            // What the previous contacts held passes to the contacts that follow them: a contact that became two shares
            // it by load, two that became one add up. Scaled by the stiffness it came from, so a weakening grip lets go
            // with it and no split or merge stores more energy than came in.
            Vector3 kept = default;
            float keptStiffness = 0;
            for (int s = 0; s < before.Length; s++)
            {
                float part = previousOf[k] == s ? hit.Depth / claimedDepth[s] : claimedDepth[s] == 0 && nextOf[s] == k ? 1 : 0;
                if (!(part > 0)) continue;
                kept += part * before[s].Held;
                keptStiffness += part * before[s].Stiffness;
            }
            Vector2 held = new(Vector3.Dot(kept, t1), Vector3.Dot(kept, t2));
            if (stiffness < keptStiffness) held *= stiffness / keptStiffness;
            Vector2 trial = held + stiffness * h * slip;
            float rate = stiffness * h;
            float size = trial.Length();
            if (size > limit)
            {
                trial *= size > 0 ? limit / size : 0;
                float speed = slip.Length();
                rate = speed > 1e-4f ? MathF.Min(rate, limit / speed) : rate;
            }
            held = trial;
            if (shape.InverseMass > 0)
            {
                // The same for grip: the rock is dragged along as it holds.
                float give = 1 / (1 + h * rate * MathF.Max(LooseInverseMass(in shape, point, t1), LooseInverseMass(in shape, point, t2)));
                held *= give;
                rate *= give;
            }
            grips[k] = new GripState
            {
                Id = shape.Id, LocalPoint = Vector3.Transform(point - shape.Position, Quaternion.Conjugate(shape.Orientation)),
                Held = held.X * t1 + held.Y * t2, Stiffness = stiffness, Used = true,
            };

            row = WheelRow(i, point, t1, default);
            Push(row, -held.X);
            Linearised(row, rate, h);
            row = WheelRow(i, point, t2, default);
            Push(row, -held.Y);
            Linearised(row, rate, h);

            _rock[i * MaxHits + k] = new RockContact
            {
                Obstacle = hit.Obstacle, Point = point, Normal = n, Tangent1 = t1, Tangent2 = t2, ObstacleVelocity = shapeVelocity,
                NormalBase = normalForce + c * shapeNormalSpeed,
                NormalRate = c + h * k1, Held = held, SlipAtStart = slip, GripRate = rate, GripLimit = limit,
                GripStiffness = stiffness, Whole = whole, Share = share,
            };
            total += normalForce;
        }
        return total;
    }

    /// <summary>
    /// Pairs this step's contacts with the last step's on the same shape, by the nearest point in the shape's own axes,
    /// so a contact that slides along a rock, splits or merges keeps its grip. Each contact takes on its nearest
    /// previous one (<paramref name="previousOf"/>; several share it by depth); a previous contact none took on goes
    /// whole to its nearest new one (<paramref name="nextOf"/>).
    /// </summary>
    internal static void MatchGrips(ObstacleSet obstacles, ReadOnlySpan<WheelHit> hits, ReadOnlySpan<GripState> before,
        Span<int> previousOf, Span<int> nextOf, Span<float> claimedDepth)
    {
        nextOf.Fill(-1);
        claimedDepth.Clear();
        for (int k = 0; k < hits.Length; k++)
        {
            previousOf[k] = -1;
            ref ConvexShape shape = ref obstacles[hits[k].Obstacle];
            if (!(hits[k].Depth > 0)) continue;
            Vector3 local = Vector3.Transform(hits[k].Point - shape.Position, Quaternion.Conjugate(shape.Orientation));
            float nearest = float.MaxValue;
            for (int s = 0; s < before.Length; s++)
            {
                if (!before[s].Used || before[s].Id != shape.Id) continue;
                float distance = Vector3.DistanceSquared(local, before[s].LocalPoint);
                if (distance < nearest) { nearest = distance; previousOf[k] = s; }
            }
            if (previousOf[k] >= 0) claimedDepth[previousOf[k]] += hits[k].Depth;
        }
        for (int s = 0; s < before.Length; s++)
        {
            if (!before[s].Used || claimedDepth[s] > 0) continue;
            float nearest = float.MaxValue;
            for (int k = 0; k < hits.Length; k++)
            {
                ref ConvexShape shape = ref obstacles[hits[k].Obstacle];
                if (shape.Id != before[s].Id || !(hits[k].Depth > 0)) continue;
                Vector3 local = Vector3.Transform(hits[k].Point - shape.Position, Quaternion.Conjugate(shape.Orientation));
                float distance = Vector3.DistanceSquared(local, before[s].LocalPoint);
                if (distance < nearest) { nearest = distance; nextOf[s] = k; }
            }
        }
    }

    /// <summary>1 / mass of a loose shape along <paramref name="direction"/> at <paramref name="point"/>, its turning included; 0 if fixed.</summary>
    internal static float LooseInverseMass(in ConvexShape shape, Vector3 point, Vector3 direction)
    {
        if (!(shape.InverseMass > 0)) return 0;
        Vector3 arm = Vector3.Cross(point - shape.BodyCentre, direction);
        return shape.InverseMass + Vector3.Dot(arm, Vector3.TransformNormal(arm, shape.InverseInertia));
    }

    /// <summary>
    /// After the solve: the forces each rock contact really used (at the solved velocity), pushed back on the shape as
    /// equal and opposite impulses, and loose shapes moved by them within the step.
    /// </summary>
    private void ApplyRockReactions(ObstacleSet obstacles, float h, bool last, bool first, StepReport report)
    {
        for (int i = 0; i < _wheels; i++)
        {
            int body = _kin.WheelBody(i);
            Vector3 hub = _kin.Hub[i], hubVelocity = _kin.BodyVelocity[body], omega = _kin.BodyOmega[body];
            float strongest = 0;
            ref var wheel = ref report.Wheels[i];
            if (last) _rockEnergy[i] = 0;
            for (int k = 0; k < _hitCount[i]; k++)
            {
                ref RockContact rc = ref _rock[i * MaxHits + k];
                if (rc.NormalRate == 0 && rc.NormalBase == 0) continue;
                Vector3 velocity = hubVelocity + Vector3.Cross(omega, rc.Point - hub);
                Vector3 relative = velocity - rc.ObstacleVelocity;
                float normal = rc.NormalBase - rc.NormalRate * Vector3.Dot(rc.Normal, velocity);
                var slip = new Vector2(Vector3.Dot(rc.Tangent1, relative), Vector3.Dot(rc.Tangent2, relative));
                Vector2 grip = -rc.Held - rc.GripRate * (slip - rc.SlipAtStart);
                // The grip state ends where the solve put it (implicit), not where the start velocity would have.
                Vector2 held = -grip;
                float size = held.Length();
                if (size > rc.GripLimit) held *= rc.GripLimit / size;
                if (k < RoverState.GripSlots) _state.Grip[i * RoverState.GripSlots + k].Held = held.X * rc.Tangent1 + held.Y * rc.Tangent2;
                if (first)
                {
                    _metRockEnergy += rc.Share * WheelGive.Energy(_rig.Wheels[i].Wheel, rc.Whole);
                    if (rc.GripStiffness > 0) _metRockEnergy += rc.Held.LengthSquared() / (2 * rc.GripStiffness);
                }
                if (last)
                {
                    float depth = rc.Whole - h * Vector3.Dot(rc.Normal, relative);
                    _rockEnergy[i] += rc.Share * WheelGive.Energy(_rig.Wheels[i].Wheel, depth);
                    if (rc.GripStiffness > 0) _rockEnergy[i] += held.LengthSquared() / (2 * rc.GripStiffness);
                }
                Vector3 force = normal * rc.Normal + grip.X * rc.Tangent1 + grip.Y * rc.Tangent2;
                int owner = obstacles.BodyIndex(rc.Obstacle);
                ref ConvexShape shape = ref obstacles[owner];
                Vector3 impulse = -force * h;
                obstacles.ImpulseOn(owner) += impulse;
                obstacles.AngularImpulseOn(owner) += Vector3.Cross(rc.Point - shape.BodyCentre, impulse);
                if (shape.InverseMass > 0)
                {
                    // A loose shape turns as well as moves, so a later substep meets it where it has gone.
                    PushLoose(ref shape, rc.Point, impulse);
                }
                if (last && normal > strongest)
                {
                    strongest = normal;
                    wheel.TouchingRock = true;
                    wheel.ContactPoint = rc.Point;
                    wheel.ContactNormal = rc.Normal;
                }
            }
            if (!last) continue;
            ref TreadResult tread = ref _tread[i];
            wheel.Load = _rockLoad[i] + (tread.Touching ? tread.NormalForce : 0);
            wheel.TouchingSoil = tread.Touching;
            if (tread.Touching)
            {
                wheel.Slip = tread.Slip;
                wheel.TreadSpeed = tread.TreadSpeed;
                wheel.AlongSpeed = tread.AlongSpeed;
                wheel.SideSlipSpeed = tread.SideSlipSpeed;
                wheel.Sinkage = tread.Sinkage;
                if (tread.NormalForce >= strongest)
                {
                    wheel.ContactPoint = tread.Centre;
                    wheel.ContactNormal = tread.Normal;
                }
            }
            wheel.Hub = hub;
            wheel.Axle = _kin.Axle[i];
            float spin = (float)_yNew[6 + _free + i];
            if (_motorGain[i] > 0) _motorTorque[i] = ImplicitTorque(i, spin);
            wheel.MotorTorque = _motorTorque[i];
            float torque = _motorTorque[i] + _brakeTorque[i];
            wheel.Torque = torque;
            wheel.Power = MotorModel.Power(_drive.Motors[i], _motorTorque[i], spin);
        }
    }

    private void MoveObstacles(ObstacleSet obstacles, float h)
    {
        for (int j = 0; j < _movingCount; j++)
        {
            int o = _moving[j];
            ref ConvexShape shape = ref obstacles[o];
            int owner = obstacles.BodyIndex(o);
            if (owner != o)
            {
                shape.Velocity = obstacles[owner].Velocity;
                shape.AngularVelocity = obstacles[owner].AngularVelocity;
            }
            shape.Position += shape.Travel(h, out Quaternion turn, out Vector3 offset);
            shape.BodyOffset = offset;
            shape.Orientation = turn;
        }
    }

    /// <summary>Puts an obstacle the step moved back where the host has it: the host moves it by the returned impulse.</summary>
    private void PutBack(ObstacleSet obstacles)
    {
        for (int j = 0; j < _movingCount; j++)
        {
            int o = _moving[j];
            ref ConvexShape shape = ref obstacles[o];
            shape.Position = _obstaclePosition[o];
            shape.BodyOffset = _obstacleOffset[o];
            shape.Velocity = _obstacleVelocity[o];
            shape.AngularVelocity = _obstacleSpin[o];
            shape.Orientation = _obstacleOrientation[o];
        }
    }

    // ---- Drivetrain ----

    /// <summary>
    /// Motor torque within its stall torque, power and no-load speed, and the brake as a stiff angle spring up to its
    /// limit (so it holds at rest), both on the wheel's spin row (docs/rovers/physics.md, "Drivetrain").
    /// </summary>
    /// <summary>Set speed: the speed off its target, as a share of the no-load speed, at which a motor gives its stall torque.</summary>
    public const float SpeedBand = 0.02f;

    private void AddDrive(int i, in WheelMount mount, in DriveCommand command, float spin, float h, ref float motorLimit)
    {
        _motorTorque[i] = _brakeTorque[i] = _brakeLimit[i] = _motorGain[i] = 0;
        motorLimit = 0;
        var motor = _drive.Motors[i];
        if (motor is null) return;
        int row = SingleRow(6 + _free + i);
        // An inconsistent host mass can require scaling the simulated moving parts down to fit the craft.
        // Scale actuator effort with them so the reduced inertia is not driven by full-size motors.
        float partScale = _masses.PartScale;
        float throttle = _drive.Throttle[i];
        float unassistedThrottle = _drive.UnassistedThrottle[i];
        float power = motor.PeakPower * Math.Clamp(command.PowerShare, 0, 1);
        float target = _drive.SpinTarget[i];
        if (!float.IsNaN(target))
        {
            // Set speed: a stiff speed law, torque = gain (target - spin), full stall torque for 2 % of the no-load
            // speed off, solved implicitly (a damper toward the target spin); past the motor's limits that way, the
            // limit's torque. No memory, so a rover held back returns to its speed without overshoot.
            float gain = motor.StallTorque / (SpeedBand * motor.NoLoadSpeed) * partScale;
            float want = gain * (target - spin);
            float limit = MotorModel.Torque(motor, MathF.Sign(want) * throttle, spin, motor.NoLoadSpeed, power, out float slope) * partScale;
            slope *= partScale;
            // While the rover is short of its set speed no wheel holds back (in a turn that slides wider than steered,
            // the inner wheels would otherwise brake): it rolls free.
            if (_drive.Behind && want * target < 0) limit = 0;
            else if ((_drive.ActiveAids & DriveAids.TractionLimit) == 0 && unassistedThrottle > throttle && want != 0)
            {
                float unassisted = MotorModel.Torque(motor, MathF.Sign(want) * unassistedThrottle, spin,
                    motor.NoLoadSpeed, power, out _) * partScale;
                if (MathF.Abs(unassisted) > MathF.Abs(limit))
                {
                    _tractionReducedLimits |= 1u << i;
                    if (MathF.Abs(want) > MathF.Abs(limit)) _drive.NoteTractionLimit();
                }
            }
            motorLimit = MathF.Abs(limit);
            if (want != 0 && MathF.Abs(want) < MathF.Abs(limit))
            {
                Damp(row, gain, target, h);
                _motorGain[i] = gain;
                _motorTarget[i] = target;
                _motorTorque[i] = want;
            }
            else if (limit != 0 && want * limit > 0)
            {
                // Short of the target by more than the limit gives: the limit's torque now, as a damper toward the target
                // solved implicitly, so a light wheel is not carried past its target spin in one step and back the next
                // (a chatter that spins the tread); a wheel held back keeps the full limit.
                float c = limit / (target - spin);
                Damp(row, c, target, h);
                _motorGain[i] = c;
                _motorTarget[i] = target;
                _motorTorque[i] = limit;
            }
            else if (limit != 0)
            {
                _motorTorque[i] = limit;
                Push(row, limit);
                if (slope < 0) Linearised(row, -slope, h);
            }
        }
        else if (throttle != 0 || unassistedThrottle != 0)
        {
            float topSpeed = motor.NoLoadSpeed;
            if (command.SpeedLimit > 0) topSpeed = MathF.Min(topSpeed, command.SpeedLimit / mount.Wheel.Radius);
            float torque = MotorModel.Torque(motor, throttle, spin, topSpeed, power, out float slope) * partScale;
            slope *= partScale;
            if ((_drive.ActiveAids & DriveAids.TractionLimit) == 0 && unassistedThrottle != throttle)
            {
                float unassisted = MotorModel.Torque(motor, unassistedThrottle, spin, topSpeed, power, out _) * partScale;
                if (MathF.Abs(unassisted) > MathF.Abs(torque)) _drive.NoteTractionLimit();
            }
            if (throttle != 0)
            {
                motorLimit = MathF.Abs(torque);
                _motorTorque[i] = torque;
                Push(row, torque);
                if (slope < 0)
                {
                    Linearised(row, -slope, h);
                    _motorGain[i] = -slope;
                    _motorTarget[i] = spin;
                }
            }
        }

        float brake = _drive.Brake[i] * motor.BrakeTorque * partScale;
        _brakeLimit[i] = brake;
        float angle = _state.SpinAngle[i];
        if (brake > 0)
        {
            float k = brake / BrakeWindup, c = brake / BrakeSlipRate;
            float windup = angle - _state.BrakeAnchor[i];
            float holding = -(k * windup + c * spin);
            if (MathF.Abs(holding) <= brake)
            {
                Push(row, -k * windup);
                Stiff(row, k, h);
                Damp(row, c, 0, h);
                _brakeTorque[i] = holding;
            }
            else
            {
                // Slipping: a damper that gives the brake's torque at the present spin.
                float speed = MathF.Abs(spin);
                Damp(row, speed > 1e-4f ? MathF.Min(c, brake / speed) : c, 0, h);
                _brakeTorque[i] = -MathF.Sign(spin) * brake;
            }
        }
    }

    private float ImplicitTorque(int i, float spin)
    {
        float torque = _motorGain[i] * (_motorTarget[i] - spin);
        return float.IsNaN(_drive.SpinTarget[i]) ? _motorTorque[i] + torque : torque;
    }

    // The speed law's damper can pull harder than its initial torque if a contact pushes the wheel away from
    // its target. Replace an over-limit motor by its constant bounded torque and solve the coupled system again.
    // Each retry removes at least one damper. Contacts and their history are evaluated only once.
    private bool SaturateMotors(ReadOnlySpan<double> y, float h, StepReport report)
    {
        bool changed = false;
        for (int i = 0; i < _wheels; i++)
        {
            float gain = _motorGain[i];
            if (gain <= 0) continue;
            int u = 6 + _free + i;
            float torque = ImplicitTorque(i, (float)y[u]);
            float limit = report.Wheels[i].MotorTorqueLimit;
            if (MathF.Abs(torque) <= limit) continue;
            if ((_tractionReducedLimits & (1u << i)) != 0) _drive.NoteTractionLimit();
            _systemCopy[u * _n + u] -= (double)h * gain;
            _force[u] -= gain * _motorTarget[i];
            if (float.IsNaN(_drive.SpinTarget[i])) _force[u] -= _motorTorque[i];
            _motorTorque[i] = MathF.CopySign(limit, torque);
            _force[u] += _motorTorque[i];
            _motorGain[i] = 0;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Each wheel's slip at the end of the step, for the traction limit: from its spin and its hub's motion along its
    /// contact with soil or rock.
    /// </summary>
    private void ObserveDrive(ReadOnlySpan<double> y, float dt)
    {
        _kin.ComputeVelocities(y);
        for (int i = 0; i < _wheels; i++)
        {
            bool soil = _tread[i].Touching, rock = _hitCount[i] > 0;
            float slip = 0;
            if (soil || rock)
                slip = DriverAids.Slip((float)y[6 + _free + i], _rig.Wheels[i].Wheel.Radius, _kin.Axle[i],
                    soil ? _tread[i].Normal : _rock[i * MaxHits].Normal, _kin.BodyVelocity[_kin.WheelBody(i)]);
            _drive.Observe(i, soil || rock, slip, dt);
        }
    }

    // ---- Moving on ----

    /// <summary>Chassis pose, coordinates and wheel angles move with the solved velocities.</summary>
    private void Advance(ReadOnlySpan<double> y, float h, ref Quaternion orientation, ref Vector3 origin)
    {
        var v = new Vector3((float)y[0], (float)y[1], (float)y[2]);
        var w = new Vector3((float)y[3], (float)y[4], (float)y[5]);
        origin += v * h;
        float angle = w.Length() * h;
        if (angle > 1e-12f) orientation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(w / w.Length(), angle) * orientation);
        for (int c = 0; c < _rig.CoordCount; c++)
        {
            int u = _rig.CoordUnknown[c];
            if (u >= 0) _state.Q[c] += (float)y[u] * h;
        }
        for (int i = 0; i < _wheels; i++)
        {
            float spin = (float)y[6 + _free + i];
            float angleNow = _state.SpinAngle[i] + spin * h;
            // Keep the angle small so float keeps its digits; the brake's anchor moves with it.
            if (angleNow > MathF.PI * 64 || angleNow < -MathF.PI * 64)
            {
                float wrap = MathF.Round(angleNow / (2 * MathF.PI)) * 2 * MathF.PI;
                angleNow -= wrap;
                _state.BrakeAnchor[i] -= wrap;
            }
            _state.SpinAngle[i] = angleNow;
            // The brake's anchor slips once the wind-up passes its limit, and follows the wheel while it is off.
            float windup = angleNow - _state.BrakeAnchor[i];
            if (!(_brakeLimit[i] > 0)) _state.BrakeAnchor[i] = angleNow;
            else if (MathF.Abs(windup) > BrakeWindup) _state.BrakeAnchor[i] = angleNow - MathF.Sign(windup) * BrakeWindup;
        }
    }

    private bool StopLockedWheels(Span<double> y)
    {
        bool moving = false;
        for (int i = 0; i < _wheels; i++)
        {
            if (_drive.WheelControls[i].Mode != WheelMode.Locked) continue;
            int u = 6 + _free + i;
            moving |= y[u] != 0;
            y[u] = 0;
        }
        return moving;
    }

    /// <summary>
    /// A suspension stop or wheel lock is internal, so every other row keeps its momentum and the
    /// rest of the rover takes the stopped link's: y_F = M_FF^-1 (p_F - M_FC y_C). Only the stopped rows' momentum changes.
    /// </summary>
    private void KeepMomentumAtStops(Span<double> y)
    {
        int n = _n, free = 0;
        Span<double> reduced = _systemCopy, rhs = _force, m = _mass, p = _momentum;
        Span<int> index = _freeIndex;
        if (_drive.AnyLocked)
            for (int i = 0; i < _wheels; i++) _stopped[6 + _free + i] = _drive.WheelControls[i].Mode == WheelMode.Locked;
        for (int i = 0; i < n; i++) if (!_stopped[i]) index[free++] = i;
        for (int r = 0; r < free; r++)
        {
            int i = index[r];
            double s = p[i];
            for (int k = 0; k < n; k++) if (_stopped[k]) s -= m[i * n + k] * y[k];
            rhs[r] = s;
            for (int c = 0; c < free; c++) reduced[r * free + c] = m[i * n + index[c]];
        }
        if (LinearSolve.Factor(reduced, free))
        {
            LinearSolve.Solve(reduced, free, rhs);
            for (int r = 0; r < free; r++) y[index[r]] = rhs[r];
        }
        Multiply(m, y, p);
        for (int i = 0; i < n; i++) _stopped[i] = false;
    }

    /// <summary>Coordinates past their limits are put back and stop moving outward. True if any was.</summary>
    private bool ClampCoordinates(Span<double> y)
    {
        bool any = false;
        var coords = _rig.Coords;
        for (int c = 0; c < coords.Length; c++)
        {
            int u = _rig.CoordUnknown[c];
            if (u < 0) continue;
            float q = _state.Q[c];
            if (q > coords[c].Max)
            {
                _state.Q[c] = coords[c].Max;
                if (y[u] > 0) { y[u] = 0; any = _stopped[u] = true; }
            }
            else if (q < coords[c].Min)
            {
                _state.Q[c] = coords[c].Min;
                if (y[u] < 0) { y[u] = 0; any = _stopped[u] = true; }
            }
        }
        return any;
    }

    // ---- Where to look ----

    /// <summary>
    /// Shapes each wheel could reach within the step: its tread around the hub, grown by its travel and the shape's.
    /// </summary>
    private void BroadPhase(ObstacleSet obstacles, float dt)
    {
        for (int i = 0; i < _wheels; i++)
        {
            var spec = _rig.Wheels[i].Wheel;
            int body = _kin.WheelBody(i);
            float reach = spec.Radius + 0.5f * spec.Width + _kin.BodyVelocity[body].Length() * dt + 0.05f;
            Vector3 hub = _kin.Hub[i];
            int count = 0;
            float travel = _kin.BodyVelocity[body].Length() * dt;
            for (int o = 0; o < obstacles.Count && count < ObstacleSet.MaxObstacles; o++)
            {
                ref ConvexShape shape = ref obstacles[o];
                float bound = obstacles.Radius(o);
                float shapeTravel = (shape.Velocity.Length() + shape.AngularVelocity.Length() * obstacles.BodyReach(o)) * dt;
                float size = bound + shapeTravel;
                float distance = reach + size;
                if (Vector3.DistanceSquared(hub, shape.Position) > distance * distance) continue;
                // One exact distance per step spares the per-substep search for shapes the tread cannot reach in it.
                ContactQueries++;
                float gap = WheelContact.Distance(spec, hub, _kin.Axle[i], obstacles, o, out _, out _, out _);
                if (gap > SweepMargin + 1.5f * (travel + shapeTravel)) continue;
                _candidates[i * ObstacleSet.MaxObstacles + count++] = o;
            }
            _candidateCount[i] = count;
        }
    }

    /// <summary>True when the tread could reach the ground within <paramref name="travel"/>.</summary>
    private static bool NearGround(GroundPatch ground, Vector3 hub, WheelSpec spec, float travel)
    {
        float reach = spec.Radius + 0.36f * spec.Width + travel;
        float highest = ground.HighestNear(hub, reach);
        return ground.HeightOf(hub) - highest <= spec.Radius + travel + ClearMargin;
    }

    /// <summary>
    /// N = clamp(ceil(v_max dt / (0.12 R_min)), 4 k, 12 k), v_max the fastest hub or tread, k = ceil(dt * 60) the step's
    /// length in game frames. The minimum is 8 k for a longer host step, 12 k when the estimated wheel load reaches the
    /// onset of rim stiffening, and 2 k when every wheel is clear of contact.
    /// </summary>
    private int CountSubsteps(GroundPatch ground, ObstacleSet obstacles, float dt, float gravity)
    {
        float fastest = 0, smallest = float.MaxValue;
        bool clear = true;
        for (int i = 0; i < _wheels; i++)
        {
            var spec = _rig.Wheels[i].Wheel;
            int body = _kin.WheelBody(i);
            float speed = _kin.BodyVelocity[body].Length();
            float tread = MathF.Abs(_state.Spin[i]) * spec.Radius;
            // A shape coming at the wheel closes the gap as fast as the wheel itself.
            float shapeSpeed = 0;
            for (int k = 0; k < _candidateCount[i]; k++)
            {
                int o = _candidates[i * ObstacleSet.MaxObstacles + k];
                ref ConvexShape shape = ref obstacles[o];
                shapeSpeed = MathF.Max(shapeSpeed, shape.Velocity.Length() + shape.AngularVelocity.Length() * obstacles.BodyReach(o));
            }
            fastest = MathF.Max(fastest, speed + tread + shapeSpeed);
            smallest = MathF.Min(smallest, spec.Radius);
            if (_candidateCount[i] > 0 || _treadTouching[i] || NearGround(ground, _kin.Hub[i], spec, speed * dt)) clear = false;
        }
        // The counts are per 1/60 s: a longer step gets as many substeps per second, so a substep never grows longer
        // than at the game's own rate (at 4 for 1/20 s, 12.5 ms ones, a heavy rover's tread ran into its stiff rim
        // within one and was thrown off it).
        int perStep = Math.Max(1, (int)MathF.Ceiling(dt * 60 - 1e-3f));
        if (_wheels == 0 || clear) return ClearSubsteps * perStep;
        float needed = MathF.Ceiling(fastest * dt / (SubstepTravel * smallest));
        // A longer host step advances the chassis pose less frequently. At rim-stiffening loads the contact
        // force rises much faster; use the existing finest resolution to avoid deep compression and rebound.
        bool overloaded = _totalMass * MathF.Max(gravity, 0) / _wheels > _rimStiffeningLoad;
        int least = (overloaded ? MaxSubsteps : perStep > 1 ? 2 * MinSubsteps : MinSubsteps) * perStep;
        int most = MaxSubsteps * perStep;
        return needed >= most || !float.IsFinite(needed) ? most : Math.Max(least, (int)needed);
    }

    /// <summary>
    /// Share of the substep the rover can move before a fast wheel first touches a shape it was not touching
    /// (conservative advancement); 1 when nothing is in the way.
    /// </summary>
    private float FirstTouch(ObstacleSet obstacles, float h)
    {
        float first = 1;
        for (int i = 0; i < _wheels; i++)
        {
            int count = _candidateCount[i];
            if (count == 0) continue;
            var spec = _rig.Wheels[i].Wheel;
            Vector3 hub = _kin.Hub[i], wheelVelocity = _kin.BodyVelocity[_kin.WheelBody(i)];
            float rounding = MathF.Min(0.25f * spec.Radius, 0.45f * spec.Width);
            float skip = FirstTouchShare * rounding;
            // For fixed obstacles the relative sweep is identical for all candidates.
            Vector3 wheelMotion = wheelVelocity * h;
            if (_movingCount == 0 && wheelMotion.Length() < skip) continue;
            ReadOnlySpan<int> candidates = _candidates.AsSpan(i * ObstacleSet.MaxObstacles, count);
            for (int c = 0; c < count; c++)
            {
                int o = candidates[c];
                // A shape the wheel already touches is held off by the contact force; the search is for shapes not yet met.
                if (Touches(i, o)) continue;
                Vector3 motion = wheelMotion;
                if (_movingCount != 0)
                {
                    // Less than half the rounding can only reach the tread's skin, where force grows from zero.
                    ref ConvexShape shape = ref obstacles[o];
                    motion = (wheelVelocity - shape.VelocityAt(hub)) * h;
                    float spinTravel = shape.AngularVelocity.Length() * obstacles.BodyReach(o) * h;
                    if (motion.Length() + spinTravel < skip) continue;
                }
                ContactQueries++;
                first = MathF.Min(first, WheelContact.FirstTouch(spec, hub, _kin.Axle[i], motion, obstacles, candidates.Slice(c, 1)));
            }
        }
        return first;
    }

    private bool Touches(int wheel, int obstacle)
    {
        for (int k = 0; k < _hitCount[wheel]; k++)
            if (_hits[wheel * MaxHits + k].Obstacle == obstacle) return true;
        return false;
    }

    /// <summary>
    /// A loose shape takes the wheel's push at <paramref name="point"/>: <see cref="ConvexShape.InverseInertia"/> is in
    /// the solver's (world) axes, as the adapter fills it.
    /// </summary>
    internal static void PushLoose(ref ConvexShape shape, Vector3 point, Vector3 impulse)
    {
        shape.Velocity += impulse * shape.InverseMass;
        shape.AngularVelocity += Vector3.TransformNormal(Vector3.Cross(point - shape.BodyCentre, impulse), shape.InverseInertia);
    }

    // ---- For tests and tools ----

    /// <summary>Contact queries (one shape against one tread: search, distance or first touch) since made, for the benchmark.</summary>
    internal long ContactQueries { get; set; }

    /// <summary>Throws inside the step once the state has changed, to check that a throw is undone whole.</summary>
    internal bool ThrowMidStepForCheck { get; set; }

    /// <summary>Why the last failed step failed.</summary>
    internal StepFailure LastFailure { get; private set; }

    /// <summary>What the last step that threw threw, kept for checks and the adapter's error count.</summary>
    internal Exception? LastThrow { get; private set; }

    /// <summary>Largest |r| the last hand-over was left with (chassis velocity and rate, m/s and rad/s).</summary>
    internal double HandOverError { get; private set; }

    /// <summary>Substeps per step instead of the rule, for checks that compare them; 0 for the rule.</summary>
    internal int ForcedSubsteps { get; set; }

    /// <summary>The soil's answer to wheel <paramref name="i"/> in the last substep.</summary>
    internal TreadResult LastTread(int i) => _tread[i];

    /// <summary>
    /// Momentum (linear, and angular about the reference point), kinetic energy and the mass-weighted centre of all
    /// parts relative to the reference point, for the present state and the chassis motion given.
    /// </summary>
    public void Measure(Vector3 velocity, Vector3 angularVelocity, Quaternion orientation, out Vector3 linear, out Vector3 angular,
        out double kinetic, out Vector3 centreOfMass)
    {
        Span<double> y = _yNew;
        LoadUnknowns(velocity, angularVelocity, y);
        _kin.Update(_masses, _state.Q, _state.Steer, orientation, default);
        _kin.ComputeVelocities(y);
        _kin.Momentum(default, out linear, out angular);
        kinetic = _kin.KineticEnergy();
        centreOfMass = _kin.CentreOfMass();
    }

    /// <summary>
    /// Energy stored in the suspension's springs and end stops and in the rock contacts (tread pressed in, grip held)
    /// at the end of the last step, J. The soil's is not included.
    /// </summary>
    public double SpringEnergy()
    {
        double sum = 0;
        for (int i = 0; i < _wheels; i++) sum += _rockEnergy[i];
        var coords = _rig.Coords;
        for (int c = 0; c < coords.Length; c++)
        {
            if (_rig.CoordUnknown[c] < 0) continue;
            var spec = coords[c];
            float q = _state.Q[c];
            float stretch = q - spec.FreeAngle - _drive.RideOffset[c];
            sum += 0.5 * spec.Spring * stretch * stretch;
            float zone = StopZone * (spec.Max - spec.Min);
            if (!(zone > 0)) continue;
            float into = MathF.Max(q - (spec.Max - zone), spec.Min + zone - q);
            if (into > 0) sum += _rig.StopStiffness[c] * into * into * into / (6 * zone);
        }
        return sum;
    }
}
