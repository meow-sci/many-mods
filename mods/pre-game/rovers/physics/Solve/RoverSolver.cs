using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.PreGame.Rovers.Physics;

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
    private const float NoLoadFall = 0.15f;         // the motor's torque falls to zero over this last share of its speed
    private const float Regeneration = 0.6f;        // share of braking power a motor gives back
    private const float FirstTouchShare = 0.5f;     // of the tread's rounding: slower hubs need no first-touch search
    private const float MinPiece = 0.1f;            // shortest piece of a substep cut at a first touch
    private const float SliverShare = 0.05f;        // of a substep: less left over than this goes into the piece before
    private const float ClearMargin = 0.02f;        // m above the reach of the tread that counts as clear of the ground
    private const float SweepMargin = 0.03f;        // m beyond a step's travel within which a shape is searched every substep

    private readonly RoverRig _rig;
    private readonly Kinematics _kin;
    private readonly RoverState _state, _saved;
    private readonly int _n, _wheels, _free;
    private SoilDef _soil;
    private PressureTable[] _tables;
    private MassModel _masses;

    // Linear algebra, n x n row-major, double for the wide range of masses and stiffnesses.
    private readonly double[] _mass, _system, _systemCopy, _y, _yNew, _momentum, _force;

    // One Jacobian row at a time.
    private readonly int[] _rowIndex = new int[6 + Kinematics.MaxColumns];
    private readonly float[] _rowValue = new float[6 + Kinematics.MaxColumns];

    // Per wheel.
    private readonly int[] _candidates, _candidateCount, _hitCount;
    private readonly WheelHit[] _hits;
    private readonly RockContact[] _rock;
    private readonly bool[] _treadTouching;
    private readonly TreadResult[] _tread;
    private readonly float[] _motorTorque, _brakeTorque, _brakeLimit, _rockLoad, _rockEnergy;

    // Obstacles as the adapter gave them; loose ones are moved inside the step and put back.
    private readonly Vector3[] _obstaclePosition = new Vector3[ObstacleSet.MaxObstacles];
    private readonly Vector3[] _obstacleVelocity = new Vector3[ObstacleSet.MaxObstacles];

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
        _saved = new RoverState(rig);
        _n = rig.Unknowns;
        _wheels = rig.WheelCount;
        _free = rig.FreeCoords;
        _masses = rig.Masses;
        _tables = MakeTables(rig, soil);
        _mass = new double[_n * _n];
        _system = new double[_n * _n];
        _systemCopy = new double[_n * _n];
        _y = new double[_n];
        _yNew = new double[_n];
        _momentum = new double[_n];
        _force = new double[_n];
        _candidates = new int[_wheels * ObstacleSet.MaxObstacles];
        _candidateCount = new int[_wheels];
        _hitCount = new int[_wheels];
        _hits = new WheelHit[_wheels * MaxHits];
        _rock = new RockContact[_wheels * MaxHits];
        _treadTouching = new bool[_wheels];
        _tread = new TreadResult[_wheels];
        _motorTorque = new float[_wheels];
        _brakeTorque = new float[_wheels];
        _brakeLimit = new float[_wheels];
        _rockLoad = new float[_wheels];
        _rockEnergy = new float[_wheels];
    }

    public RoverRig Rig => _rig;
    public RoverState State => _state;
    public SoilDef Soil => _soil;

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
    [SkipLocalsInit]
    public void Step(in StepInput input, GroundPatch ground, ObstacleSet obstacles, in DriveCommand command, StepReport report)
    {
        report.Failed = report.Regularised = report.Explicit = false;
        report.Substeps = report.WheelsTouching = 0;
        Array.Clear(report.Wheels);
        int obstacleCount = obstacles.Count;
        for (int o = 0; o < obstacleCount; o++)
        {
            obstacles.ImpulseOn(o) = default;
            obstacles.AngularImpulseOn(o) = default;
            _obstaclePosition[o] = obstacles[o].Position;
            _obstacleVelocity[o] = obstacles[o].Velocity;
        }
        if (!Usable(input))
        {
            Fail(input, report);
            return;
        }
        _state.CopyTo(_saved);

        float dt = input.Dt;
        Turn(command, dt);

        // Start: the host's chassis velocity, the state's rates and spins.
        Quaternion orientation = Quaternion.Normalize(input.Orientation);
        Vector3 origin = default;
        Span<double> y = _y, yNew = _yNew, p = _momentum, f = _force, m = _mass, a = _system;
        LoadUnknowns(input.Velocity, input.AngularVelocity, y);
        _kin.Update(_masses, _state.Q, _state.Steer, orientation, origin);
        _kin.ComputeVelocities(y);
        BroadPhase(obstacles, dt);
        int substeps = ForcedSubsteps > 0 ? ForcedSubsteps : CountSubsteps(ground, dt);
        float hBase = dt / substeps;

        _kin.BuildMass(m, _n);
        Multiply(m, y, p);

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
            AddSuspension(h);
            for (int i = 0; i < _wheels; i++)
            {
                AddWheel(i, ground, obstacles, command, input.Gravity, h, last);
            }

            // y' = A^-1 (p + h f).
            for (int k = 0; k < _n; k++) yNew[k] = p[k] + h * f[k];
            if (!SolveSystem(yNew, h, report))
            {
                Restore(input, report);
                return;
            }

            // Forces actually used, for impulses and the report: velocities of the solved state at this pose.
            _kin.ComputeVelocities(yNew);
            ApplyRockReactions(obstacles, h, last, report);

            Multiply(m, yNew, p);
            Advance(yNew, h, ref orientation, ref origin);
            if (ClampCoordinates(yNew)) Multiply(m, yNew, p);
            // The angular rows are about the reference point, which moved: carry them to its new place.
            var linear = new Vector3((float)p[0], (float)p[1], (float)p[2]);
            var moved = new Vector3((float)yNew[0], (float)yNew[1], (float)yNew[2]) * h;
            Vector3 shift = Vector3.Cross(moved, linear);
            p[3] -= shift.X;
            p[4] -= shift.Y;
            p[5] -= shift.Z;
            MoveObstacles(obstacles, h);
            yNew.Slice(0, _n).CopyTo(y);
            done = last ? dt : done + h;
        }
        report.Substeps = pieces;

        // The velocity handed back belongs to the pose the rover ends in: the momentum carried to there, over its mass
        // matrix there. (The last solve used the mass matrix of the substep's start; handing that velocity back made a
        // spinning rover's momentum drift by a few parts in a thousand per second.)
        _kin.Update(_masses, _state.Q, _state.Steer, orientation, origin);
        _kin.BuildMass(m, _n);
        m.Slice(0, _n * _n).CopyTo(a);
        if (LinearSolve.Factor(a, _n))
        {
            p.Slice(0, _n).CopyTo(y);
            LinearSolve.Solve(a, _n, y);
        }

        for (int o = 0; o < obstacleCount; o++)
        {
            obstacles[o].Position = _obstaclePosition[o];
            obstacles[o].Velocity = _obstacleVelocity[o];
        }

        StoreUnknowns(y);
        if (!AllFinite(y))
        {
            Restore(input, report);
            return;
        }
        _state.FailedInRow = 0;
        report.Velocity = new Vector3((float)y[0], (float)y[1], (float)y[2]) - input.Acceleration * dt;
        report.AngularVelocity = new Vector3((float)y[3], (float)y[4], (float)y[5]) - input.AngularAcceleration * dt;
        int touching = 0;
        for (int i = 0; i < _wheels; i++) if (report.Wheels[i].TouchingSoil || report.Wheels[i].TouchingRock) touching++;
        report.WheelsTouching = touching;
    }

    private static bool Usable(in StepInput input) =>
        input.Dt > 0 && input.Dt < 1 && Finite(input.Velocity) && Finite(input.AngularVelocity) && Finite(input.Acceleration)
        && Finite(input.AngularAcceleration) && float.IsFinite(input.Orientation.X + input.Orientation.Y + input.Orientation.Z + input.Orientation.W)
        && input.Orientation.LengthSquared() > 1e-6f && float.IsFinite(input.Gravity);

    private void Fail(in StepInput input, StepReport report)
    {
        report.Failed = true;
        report.Velocity = input.Velocity;
        report.AngularVelocity = input.AngularVelocity;
        _state.FailedInRow++;
    }

    /// <summary>A non-finite step is undone whole, the tread's and the rocks' state included; the host keeps its velocity.</summary>
    private void Restore(in StepInput input, StepReport report)
    {
        int failed = _state.FailedInRow;
        _saved.CopyTo(_state);
        // The contact memories only speed the search up; after a failed step nothing in them is trusted.
        foreach (var memory in _state.Contact) memory.Clear();
        _state.FailedInRow = failed;
        Fail(input, report);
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

    /// <summary>
    /// Solves A y' = b in place in <paramref name="b"/>. A pivot that is not positive gets 1e-3 trace / n on the
    /// diagonal and one more try; then the stiffness is dropped (explicit forces) and flagged.
    /// </summary>
    private bool SolveSystem(Span<double> b, float h, StepReport report)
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
            for (int c = 0; c < count; c++) a[row + _rowIndex[c]] += gr * _rowValue[c];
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
            float force = -spec.Spring * (q - spec.FreeAngle);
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
    private void AddWheel(int i, GroundPatch ground, ObstacleSet obstacles, in DriveCommand command, float gravity, float h, bool last)
    {
        var mount = _rig.Wheels[i];
        var spec = mount.Wheel;
        int body = _kin.WheelBody(i);
        Vector3 hub = _kin.Hub[i], axle = _kin.Axle[i];
        Vector3 hubVelocity = _kin.BodyVelocity[body], omega = _kin.BodyOmega[body];
        float unsprung = _rig.UnsprungMass[i];
        float load = 0;

        // Soil: evaluated once per substep with dt = h, which advances the tread's state by the slip of the velocity
        // the last substep solved; the solve then sees the force linearised in the new velocity.
        ref TreadResult tread = ref _tread[i];
        bool near = NearGround(ground, hub, spec, hubVelocity.Length() * h);
        if (near || _treadTouching[i])
        {
            TreadContact.Evaluate(spec, _soil, _tables[i], ground, _state.Ruts, hub, axle, hubVelocity, omega, gravity, h,
                ref _state.Shear[i], out tread);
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
        if (_candidateCount[i] > 0) rockLoad = AddRocks(i, obstacles, hub, axle, hubVelocity, omega, unsprung, h);
        else _hitCount[i] = 0;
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

        AddDrive(i, mount, command, spin, h);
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
        float h)
    {
        var spec = _rig.Wheels[i].Wheel;
        Span<WheelHit> hits = _hits.AsSpan(i * MaxHits, MaxHits);
        int count = WheelContact.Find(spec, hub, axle, obstacles, _candidates.AsSpan(i * ObstacleSet.MaxObstacles, _candidateCount[i]), hits,
            _state.Contact[i]);
        _hitCount[i] = count;
        Span<GripState> grips = _state.Grip.AsSpan(i * RoverState.GripSlots, RoverState.GripSlots);
        Span<GripState> before = stackalloc GripState[RoverState.GripSlots];
        grips.CopyTo(before);
        grips.Clear();
        float total = 0;
        for (int k = 0; k < count; k++)
        {
            _rock[i * MaxHits + k] = default;
            ref WheelHit hit = ref hits[k];
            ref ConvexShape shape = ref obstacles[hit.Obstacle];
            // Hits of one surface split one depth: the force law takes the whole and each its share.
            float whole = 0;
            int order = 0;
            for (int e = 0; e < count; e++)
            {
                if (Vector3.Dot(hits[e].Normal, hit.Normal) < 0.9998f) continue;
                whole += hits[e].Depth;
                if (e < k && hits[e].Obstacle == hit.Obstacle) order++;
            }
            if (!(hit.Depth > 0) || !(whole > 0)) continue;
            float share = hit.Depth / whole;
            float spring = RockForce(spec, whole, out float slope);
            float normalForce = spring * share;
            float k1 = slope * share;

            Vector3 n = hit.Normal, point = hit.Point;
            Vector3 wheelVelocity = hubVelocity + Vector3.Cross(omega, point - hub);
            Vector3 shapeVelocity = shape.Velocity + Vector3.Cross(shape.AngularVelocity, point - shape.Position);
            Vector3 relative = wheelVelocity - shapeVelocity;
            float closing = Vector3.Dot(n, relative);
            float c = 2 * RockDampingRatio * MathF.Sqrt(k1 * unsprung);
            // Past the inner stop the rim is on the rock: closing speed goes in one substep, so no speed drives a hub
            // into a rock (a 60 kg wheel at 40 m/s would otherwise need 0.3 m of the stop's spring to stop).
            float rim = spec.StopTravel > 0 ? spec.StopTravel : 0.3f * spec.Radius;
            if (whole > rim && closing < 0) c = MathF.Max(c, share * _kin.TotalMass / h);
            if (closing > 0) c = MathF.Min(c, normalForce / closing);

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
            Vector2 held = default;
            for (int s = 0; s < before.Length; s++)
            {
                if (!before[s].Used || before[s].Id != shape.Id || before[s].Order != order) continue;
                Vector3 kept = before[s].Held;
                held = new Vector2(Vector3.Dot(kept, t1), Vector3.Dot(kept, t2));
                // A grip that weakens lets go of what it held with it, so its stored energy never grows.
                if (stiffness < before[s].Stiffness && before[s].Stiffness > 0) held *= stiffness / before[s].Stiffness;
                break;
            }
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
            grips[k] = new GripState { Id = shape.Id, Order = order, Held = held.X * t1 + held.Y * t2, Stiffness = stiffness, Used = true };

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

    /// <summary>Work stored pressing the tread into rock by <paramref name="depth"/>: the integral of <see cref="RockForce"/>.</summary>
    private static float RockEnergy(WheelSpec spec, float depth)
    {
        if (!(depth > 0)) return 0;
        if (spec.StopTravel > 0 && depth > spec.StopTravel)
        {
            float past = depth - spec.StopTravel;
            return 0.5f * spec.RadialStiffness * spec.StopTravel * spec.StopTravel + spec.RadialStiffness * spec.StopTravel * past
                + 0.5f * spec.StopStiffness * past * past;
        }
        return 0.5f * spec.RadialStiffness * depth * depth;
    }

    /// <summary>The tread against rock: its radial stiffness, then the inner stop's past its travel.</summary>
    private static float RockForce(WheelSpec spec, float depth, out float slope)
    {
        if (spec.StopTravel > 0 && depth > spec.StopTravel)
        {
            slope = spec.StopStiffness;
            return spec.RadialStiffness * spec.StopTravel + spec.StopStiffness * (depth - spec.StopTravel);
        }
        slope = spec.RadialStiffness;
        return spec.RadialStiffness * depth;
    }

    /// <summary>
    /// After the solve: the forces each rock contact really used (at the solved velocity), pushed back on the shape as
    /// equal and opposite impulses, and loose shapes moved by them within the step.
    /// </summary>
    private void ApplyRockReactions(ObstacleSet obstacles, float h, bool last, StepReport report)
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
                if (last)
                {
                    float depth = rc.Whole - h * Vector3.Dot(rc.Normal, relative);
                    _rockEnergy[i] += rc.Share * RockEnergy(_rig.Wheels[i].Wheel, depth);
                    if (rc.GripStiffness > 0) _rockEnergy[i] += held.LengthSquared() / (2 * rc.GripStiffness);
                }
                Vector3 force = normal * rc.Normal + grip.X * rc.Tangent1 + grip.Y * rc.Tangent2;
                ref ConvexShape shape = ref obstacles[rc.Obstacle];
                Vector3 impulse = -force * h;
                obstacles.ImpulseOn(rc.Obstacle) += impulse;
                obstacles.AngularImpulseOn(rc.Obstacle) += Vector3.Cross(rc.Point - shape.Position, impulse);
                if (shape.InverseMass > 0) shape.Velocity += impulse * shape.InverseMass;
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
            float torque = _motorTorque[i] + _brakeTorque[i];
            wheel.Torque = torque;
            wheel.Power = MotorPower(_rig.Wheels[i].Motor, _motorTorque[i], spin);
        }
    }

    private void MoveObstacles(ObstacleSet obstacles, float h)
    {
        for (int o = 0; o < obstacles.Count; o++)
        {
            ref ConvexShape shape = ref obstacles[o];
            shape.Position += shape.Velocity * h;
        }
    }

    // ---- Drivetrain ----

    /// <summary>
    /// Motor torque within its stall torque, power and no-load speed, and the brake as a stiff angle spring up to its
    /// limit (so it holds at rest), both on the wheel's spin row (docs/rovers/physics.md, "Drivetrain").
    /// </summary>
    private void AddDrive(int i, in WheelMount mount, in DriveCommand command, float spin, float h)
    {
        _motorTorque[i] = _brakeTorque[i] = _brakeLimit[i] = 0;
        var motor = mount.Motor;
        if (motor is null) return;
        int row = SingleRow(6 + _free + i);
        float throttle = Math.Clamp(command.Throttle, -1, 1) * _rig.ForwardSpin[i];
        if (throttle != 0)
        {
            float topSpeed = motor.NoLoadSpeed;
            if (command.SpeedLimit > 0) topSpeed = MathF.Min(topSpeed, command.SpeedLimit / mount.Wheel.Radius);
            float power = motor.PeakPower * Math.Clamp(command.PowerShare, 0, 1);
            float torque = MotorTorque(motor, throttle, spin, topSpeed, power, out float slope);
            _motorTorque[i] = torque;
            Push(row, torque);
            if (slope < 0) Linearised(row, -slope, h);
        }

        float brake = Math.Clamp(command.Brake, 0, 1) * motor.BrakeTorque;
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

    /// <summary>
    /// Torque for a throttle in [-1, 1] (already turned so that positive spins the wheel its own positive way) and
    /// its slope against spin, which the solve takes implicitly.
    /// </summary>
    internal static float MotorTorque(MotorSpec motor, float throttle, float spin, float topSpeed, float power, out float slope)
    {
        slope = 0;
        float demand = throttle * motor.StallTorque;
        float sign = MathF.Sign(demand);
        float along = spin * sign;   // spin in the way the motor pushes
        if (along <= 0) return demand;   // starting or braking against the spin: up to stall torque
        float limit = MathF.Abs(demand);
        float fallStart = (1 - NoLoadFall) * topSpeed;
        if (along >= topSpeed) return 0;
        if (along > fallStart)
        {
            float share = (topSpeed - along) / (topSpeed - fallStart);
            float fall = motor.StallTorque * share;
            if (fall < limit)
            {
                limit = fall;
                slope = -motor.StallTorque / (topSpeed - fallStart);
            }
        }
        if (power >= 0 && along > 0 && power / along < limit)
        {
            limit = power / along;
            slope = -power / (along * along);
        }
        return sign * limit;
    }

    /// <summary>Electrical power: T s / efficiency + copper loss while driving, 0.6 of the power back while braking.</summary>
    internal static float MotorPower(MotorSpec? motor, float torque, float spin)
    {
        if (motor is null || torque == 0) return 0;
        float mechanical = torque * spin;
        float loss = motor.CopperLoss * torque * torque;
        return mechanical >= 0 ? mechanical / MathF.Max(motor.Efficiency, 0.05f) + loss : Regeneration * mechanical + loss;
    }

    /// <summary>
    /// Steering angles follow their targets at their rate. Until the drive layer gives targets from one turning
    /// centre, the front wheels turn against the rear ones by the steering command.
    /// </summary>
    private void Turn(in DriveCommand command, float dt)
    {
        var wheels = _rig.Wheels;
        float steer = Math.Clamp(command.Steer, -1, 1);
        for (int i = 0; i < _wheels; i++)
        {
            var w = wheels[i];
            if (w.SteerLimit <= 0 || w.Motor is null)
            {
                _state.Steer[i] = 0;
                continue;
            }
            float side = w.Hub.Z > 0.05f ? 1 : w.Hub.Z < -0.05f ? -1 : 0;
            float target = -steer * side * w.SteerLimit;
            float step = w.SteerRate * dt;
            _state.Steer[i] += Math.Clamp(target - _state.Steer[i], -step, step);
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
                if (y[u] > 0) { y[u] = 0; any = true; }
            }
            else if (q < coords[c].Min)
            {
                _state.Q[c] = coords[c].Min;
                if (y[u] < 0) { y[u] = 0; any = true; }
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
                float shapeTravel = shape.Velocity.Length() * dt;
                float size = BoundingRadius(obstacles, in shape) + shapeTravel;
                float distance = reach + size;
                if (Vector3.DistanceSquared(hub, shape.Position) > distance * distance) continue;
                // One exact distance per step spares the per-substep search for shapes the tread cannot reach in it.
                float gap = WheelContact.Distance(spec, hub, _kin.Axle[i], obstacles, o, out _, out _, out _);
                if (gap > SweepMargin + 1.5f * (travel + shapeTravel)) continue;
                _candidates[i * ObstacleSet.MaxObstacles + count++] = o;
            }
            _candidateCount[i] = count;
        }
    }

    private static float BoundingRadius(ObstacleSet obstacles, in ConvexShape shape)
    {
        switch (shape.Kind)
        {
            case ShapeKind.Sphere: return shape.HalfSize.X;
            case ShapeKind.Capsule: return shape.HalfSize.X + shape.HalfSize.Y;
            case ShapeKind.Cylinder: return MathF.Sqrt(shape.HalfSize.X * shape.HalfSize.X + shape.HalfSize.Y * shape.HalfSize.Y);
            case ShapeKind.Box: return shape.HalfSize.Length();
            default:
                float r = 0;
                foreach (var v in obstacles.VerticesOf(in shape)) r = MathF.Max(r, v.LengthSquared());
                return MathF.Sqrt(r);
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
    /// N = clamp(ceil(v_max dt / (0.12 R_min)), 4, 12), v_max the fastest hub or tread; 2 when every wheel is clear of
    /// the ground and of every shape for the whole step.
    /// </summary>
    private int CountSubsteps(GroundPatch ground, float dt)
    {
        float fastest = 0, smallest = float.MaxValue;
        bool clear = true;
        for (int i = 0; i < _wheels; i++)
        {
            var spec = _rig.Wheels[i].Wheel;
            int body = _kin.WheelBody(i);
            float speed = _kin.BodyVelocity[body].Length();
            float tread = MathF.Abs(_state.Spin[i]) * spec.Radius;
            fastest = MathF.Max(fastest, speed + tread);
            smallest = MathF.Min(smallest, spec.Radius);
            if (_candidateCount[i] > 0 || _treadTouching[i] || NearGround(ground, _kin.Hub[i], spec, speed * dt)) clear = false;
        }
        if (_wheels == 0) return ClearSubsteps;
        if (clear) return ClearSubsteps;
        float needed = MathF.Ceiling(fastest * dt / (SubstepTravel * smallest));
        return needed >= MaxSubsteps || !float.IsFinite(needed) ? MaxSubsteps : Math.Max(MinSubsteps, (int)needed);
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
            // A wheel already on a shape is held off it by the contact force; the search is for shapes not yet met.
            if (_candidateCount[i] == 0 || _hitCount[i] > 0) continue;
            var spec = _rig.Wheels[i].Wheel;
            Vector3 motion = _kin.BodyVelocity[_kin.WheelBody(i)] * h;
            float rounding = MathF.Min(0.25f * spec.Radius, 0.45f * spec.Width);
            if (motion.LengthSquared() < FirstTouchShare * FirstTouchShare * rounding * rounding) continue;
            float t = WheelContact.FirstTouch(spec, _kin.Hub[i], _kin.Axle[i], motion, obstacles,
                _candidates.AsSpan(i * ObstacleSet.MaxObstacles, _candidateCount[i]));
            first = MathF.Min(first, t);
        }
        return first;
    }

    // ---- For tests and tools ----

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
            sum += 0.5 * spec.Spring * (q - spec.FreeAngle) * (q - spec.FreeAngle);
            float zone = StopZone * (spec.Max - spec.Min);
            if (!(zone > 0)) continue;
            float into = MathF.Max(q - (spec.Max - zone), spec.Min + zone - q);
            if (into > 0) sum += _rig.StopStiffness[c] * into * into * into / (6 * zone);
        }
        return sum;
    }
}
