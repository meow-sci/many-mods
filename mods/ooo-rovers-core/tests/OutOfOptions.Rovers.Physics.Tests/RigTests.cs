using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>The mechanism alone: kinematics, Jacobians, mass matrix and the rig's checks of its input.</summary>
internal static class RigTests
{
    public static readonly (string, Action)[] All =
    [
        ("Jacobians_match_finite_differences", Jacobians_match_finite_differences),
        ("Tipping_angles_follow_track_and_height", Tipping_angles_follow_track_and_height),
        ("Mass_matrix_gives_energy_and_momentum", Mass_matrix_gives_energy_and_momentum),
        ("Hinge_bias_is_the_energy_gradient", Hinge_bias_is_the_energy_gradient),
        ("Clamped_mass_warns", Clamped_mass_warns),
        ("Unusable_rig_input_is_dropped_with_warnings", Unusable_rig_input_is_dropped_with_warnings),
    ];

    private static IEnumerable<(string Name, RoverRig Rig)> Rigs()
    {
        yield return ("hauler", TestRovers.Hauler());
        yield return ("dune", TestRovers.DuneRunner());
        yield return ("scout", TestRovers.Scout());
        yield return ("surveyor", TestRovers.Surveyor());
        yield return ("one wheel", TestRovers.Single(LabWheels.Mesh, 175));
    }

    /// <summary>A random pose, coordinates, steering and unknowns for the rig.</summary>
    private static (float[] Q, float[] Steer, Quaternion R, Vector3 X, double[] Y) RandomState(RoverRig rig, Random random)
    {
        var q = new float[rig.CoordCount];
        for (int c = 0; c < q.Length; c++)
            q[c] = rig.Coords[c].Locked ? 0 : rig.Coords[c].Min + (rig.Coords[c].Max - rig.Coords[c].Min) * random.NextSingle();
        var steer = new float[rig.WheelCount];
        for (int i = 0; i < steer.Length; i++) steer[i] = rig.Wheels[i].SteerLimit * (2 * random.NextSingle() - 1);
        var axis = Vector3.Normalize(new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f));
        var r = Quaternion.CreateFromAxisAngle(axis, 3 * random.NextSingle());
        var x = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) - new Vector3(0.5f);
        var y = new double[rig.Unknowns];
        for (int k = 0; k < y.Length; k++) y[k] = 2 * random.NextDouble() - 1;
        return (q, steer, r, x, y);
    }

    /// <summary>
    /// Every body's velocity from the analytic Jacobians against central differences of its place over a pose moved
    /// along y; and every wheel row against the velocity of its point.
    /// </summary>
    private static void Jacobians_match_finite_differences()
    {
        var random = new Random(7);
        const float eps = 1e-3f;
        double worst = 0;
        foreach (var (name, rig) in Rigs())
        {
            var kin = new Kinematics(rig);
            var plus = new Kinematics(rig);
            var minus = new Kinematics(rig);
            for (int trial = 0; trial < 20; trial++)
            {
                var (q, steer, r, x, y) = RandomState(rig, random);
                kin.Update(rig.Masses, q, steer, r, x);
                kin.ComputeVelocities(y);
                Move(rig, plus, q, steer, r, x, y, eps);
                Move(rig, minus, q, steer, r, x, y, -eps);
                for (int b = 0; b < kin.BodyCount; b++)
                {
                    Vector3 fd = (plus.Centre[b] - minus.Centre[b]) / (2 * eps);
                    worst = Math.Max(worst, Compare($"{name} body {b} velocity", kin.BodyVelocity[b], fd));
                    // Columns give the same velocity: v + w x r + sum lin y.
                    Vector3 fromColumns = new Vector3((float)y[0], (float)y[1], (float)y[2])
                        + Vector3.Cross(new Vector3((float)y[3], (float)y[4], (float)y[5]), kin.Centre[b] - kin.Origin);
                    for (int c = 0; c < kin.ColumnCount[b]; c++)
                        fromColumns += (float)y[kin.ColumnIndex[b * Kinematics.MaxColumns + c]] * kin.ColumnLinear[b * Kinematics.MaxColumns + c];
                    worst = Math.Max(worst, Compare($"{name} body {b} columns", kin.BodyVelocity[b], fromColumns));
                }
                for (int j = 0; j < rig.JointCount; j++)
                {
                    Vector3 fd = Rate(minus.FrameRot[j], plus.FrameRot[j], 2 * eps);
                    worst = Math.Max(worst, Compare($"{name} joint {j} turn rate", kin.FrameOmega[j], fd));
                }
                for (int i = 0; i < rig.WheelCount; i++)
                {
                    int b = kin.WheelBody(i);
                    float spin = (float)y[6 + rig.FreeCoords + i];
                    Vector3 fd = Rate(minus.UprightRot[i], plus.UprightRot[i], 2 * eps) + spin * kin.Axle[i];
                    worst = Math.Max(worst, Compare($"{name} wheel {i} turn rate", kin.BodyOmega[b], fd));
                    // A point on the tread: the wheel row for each axis gives its velocity and turn rate.
                    Vector3 point = kin.Hub[i] + 0.3f * Vector3.Normalize(Vector3.Cross(kin.Axle[i], Vector3.UnitZ + 0.3f * Vector3.UnitX));
                    Vector3 expected = kin.BodyVelocity[b] + Vector3.Cross(kin.BodyOmega[b], point - kin.Hub[i]);
                    var index = new int[6 + Kinematics.MaxColumns];
                    var value = new float[6 + Kinematics.MaxColumns];
                    Vector3 fromRow = default, omegaRow = default;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        Vector3 d = axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
                        int n = kin.WheelRow(i, point, d, default, index, value);
                        double s = 0;
                        for (int k = 0; k < n; k++) s += value[k] * y[index[k]];
                        fromRow += (float)s * d;
                        n = kin.WheelRow(i, point, default, d, index, value);
                        s = 0;
                        for (int k = 0; k < n; k++) s += value[k] * y[index[k]];
                        omegaRow += (float)s * d;
                    }
                    worst = Math.Max(worst, Compare($"{name} wheel {i} row velocity", expected, fromRow));
                    worst = Math.Max(worst, Compare($"{name} wheel {i} row turn rate", kin.BodyOmega[b], omegaRow));
                }
            }
        }
        Console.WriteLine($"     worst Jacobian difference {worst:E2} (relative to the speed, at least 1 m/s)");
    }

    /// <summary>The pose moved by eps along y: chassis by v and w, coordinates by qd; steering stays.</summary>
    private static void Move(RoverRig rig, Kinematics kin, float[] q, float[] steer, Quaternion r, Vector3 x, double[] y, float eps)
    {
        var moved = (float[])q.Clone();
        for (int c = 0; c < q.Length; c++)
        {
            int u = rig.CoordUnknown[c];
            if (u >= 0) moved[c] += eps * (float)y[u];
        }
        var w = new Vector3((float)y[3], (float)y[4], (float)y[5]);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(w), w.Length() * eps);
        kin.Update(rig.Masses, moved, steer, turn * r, x + eps * new Vector3((float)y[0], (float)y[1], (float)y[2]));
    }

    /// <summary>Angular velocity that turns <paramref name="from"/> into <paramref name="to"/> in <paramref name="time"/>.</summary>
    private static Vector3 Rate(Quaternion from, Quaternion to, float time)
    {
        var d = to * Quaternion.Conjugate(from);
        if (d.W < 0) d = -d;
        var axis = new Vector3(d.X, d.Y, d.Z);
        float s = axis.Length();
        if (s < 1e-9f) return default;
        float angle = 2 * MathF.Atan2(s, d.W);
        return axis / s * (angle / time);
    }

    private static double Compare(string what, Vector3 analytic, Vector3 numeric)
    {
        double scale = Math.Max(1, Math.Max(analytic.Length(), numeric.Length()));
        double error = (analytic - numeric).Length() / scale;
        Check.Below($"{what}: analytic {analytic} against {numeric}, relative difference", error, 1e-3);
        return error;
    }

    /// <summary>y^T M y / 2 is the kinetic energy of the bodies; M y's first rows are their momentum.</summary>
    private static void Mass_matrix_gives_energy_and_momentum()
    {
        var random = new Random(11);
        foreach (var (name, rig) in Rigs())
        {
            var kin = new Kinematics(rig);
            int n = rig.Unknowns;
            var m = new double[n * n];
            for (int trial = 0; trial < 10; trial++)
            {
                var (q, steer, r, x, y) = RandomState(rig, random);
                kin.Update(rig.Masses, q, steer, r, x);
                kin.BuildMass(m, n);
                kin.ComputeVelocities(y);
                double energy = 0;
                var p = new double[n];
                for (int i = 0; i < n; i++)
                for (int k = 0; k < n; k++)
                {
                    p[i] += m[i * n + k] * y[k];
                    Check.True(Math.Abs(m[i * n + k] - m[k * n + i]) <= 1e-9 * Math.Max(1, Math.Abs(m[i * n + k])), $"{name}: M symmetric");
                }
                for (int i = 0; i < n; i++) energy += 0.5 * y[i] * p[i];
                double armature = 0;
                for (int u = 6; u < 6 + rig.FreeCoords; u++) armature += 0.5 * RoverRig.Armature * y[u] * y[u];
                double kinetic = kin.KineticEnergy() + armature;
                Check.Near($"{name}: y^T M y / 2 against body energy", energy, kinetic, 1e-4 * kinetic);
                kin.Momentum(kin.Origin, out Vector3 linear, out Vector3 angular);
                Check.Near($"{name}: momentum x", p[0], linear.X, 1e-4 * Math.Max(1, linear.Length()));
                Check.Near($"{name}: momentum z", p[2], linear.Z, 1e-4 * Math.Max(1, linear.Length()));
                Check.Near($"{name}: angular momentum y", p[4], angular.Y, 1e-4 * Math.Max(1, angular.Length()));
            }
        }
    }

    /// <summary>The hinge rows' bias is dT/dq at fixed velocities: central differences of T over each coordinate.</summary>
    private static void Hinge_bias_is_the_energy_gradient()
    {
        var random = new Random(13);
        const float eps = 1e-3f;
        foreach (var (name, rig) in Rigs())
        {
            if (rig.FreeCoords == 0) continue;
            var kin = new Kinematics(rig);
            int n = rig.Unknowns;
            for (int trial = 0; trial < 10; trial++)
            {
                var (q, steer, r, x, y) = RandomState(rig, random);
                for (int k = 0; k < y.Length; k++) y[k] *= 3;   // spin and swing fast enough to matter
                kin.Update(rig.Masses, q, steer, r, x);
                kin.ComputeVelocities(y);
                var bias = new double[n];
                kin.AddHingeBias(bias);
                for (int c = 0; c < rig.CoordCount; c++)
                {
                    int u = rig.CoordUnknown[c];
                    if (u < 0) continue;
                    var qp = (float[])q.Clone();
                    var qm = (float[])q.Clone();
                    qp[c] += eps;
                    qm[c] -= eps;
                    kin.Update(rig.Masses, qp, steer, r, x);
                    kin.ComputeVelocities(y);
                    double tp = kin.KineticEnergy();
                    kin.Update(rig.Masses, qm, steer, r, x);
                    kin.ComputeVelocities(y);
                    double tm = kin.KineticEnergy();
                    double fd = (tp - tm) / (2 * eps);
                    Check.Near($"{name}: dT/dq of coordinate {c}", bias[u], fd, 2e-3 * Math.Max(1, Math.Abs(fd)) + 1e-3 * tp);
                }
            }
        }
    }

    private static void Clamped_mass_warns()
    {
        var warnings = new List<string>();
        var full = TestRovers.Hauler();
        // The same parts on a craft that claims to weigh less than its wheels and corners.
        var rig = RoverRig.Create(full.Joints.ToArray(), full.Coords.ToArray(), full.Wheels.ToArray(), 40, full.TotalInertia, warnings);
        Check.True(rig.MassClamped, "a 40 kg craft with 6 wheels and corners is clamped");
        Check.True(warnings.Count > 0, "and says so");
        Check.Near("sprung mass share", rig.Masses.ChassisMass / rig.TotalMass, RoverRig.MinSprungShare, 1e-5);
        warnings.Clear();
        var fine = RoverRig.Create(full.Joints.ToArray(), full.Coords.ToArray(), full.Wheels.ToArray(), full.TotalMass, full.TotalInertia, warnings);
        Check.True(!fine.MassClamped && warnings.Count == 0, $"the real craft is not clamped ({string.Join("; ", warnings)})");
    }

    private static void Unusable_rig_input_is_dropped_with_warnings()
    {
        var warnings = new List<string>();
        var wheel = LabWheels.Scout;
        var joints = new[]
        {
            new JointSpec(3, new Vector3(0, 0.2f, 0), Vector3.UnitZ, 0, 1, 1, new Vector3(0, 0.3f, 0)),   // parent after itself
            new JointSpec(-1, new Vector3(float.NaN, 0, 0), Vector3.UnitZ, 0, 1, 1, default),             // not finite
            new JointSpec(-1, default, Vector3.Zero, 0, 1, 1, default),                                   // no axis
        };
        var coords = new[] { new CoordSpec(-0.2f, 0.2f, 100, 0, 1, 1, 0, false), new CoordSpec(1, -1, 0, 0, 0, 0, 0, false) };
        var wheels = new[]
        {
            new WheelMount(0, new Vector3(-0.1f, 0.4f, 0.3f), Vector3.UnitY, false, new Vector3(-0.1f, 0.4f, 0.3f), 0, 0, wheel, null, 0),
            new WheelMount(9, new Vector3(-0.1f, -0.4f, 0.3f), -Vector3.UnitY, false, default, 0, 0, wheel, null, 0),
            new WheelMount(-1, new Vector3(-0.1f, 0.4f, -0.3f), Vector3.Zero, false, default, 0, 0, wheel, null, 0),
        };
        var rig = RoverRig.Create(joints, coords, wheels, float.NaN, new Matrix4x4(), warnings);
        Console.WriteLine($"     {warnings.Count} warnings: {string.Join(" | ", warnings)}");
        Check.True(rig.WheelCount == 2, "the wheel without an axle is left out");
        Check.True(rig.TotalMass > 0, "a mass is made");
        Check.True(warnings.Count >= 6, "each problem is named");
        var solver = new RoverSolver(rig, Soils.Earth);
        var run = new TestRun(solver, Ground.Flat, gravity: 9.81f);
        run.Settle(-0.5f);
        for (int s = 0; s < 120; s++) run.Step(default);
        Check.True(run.AllFinite, "it still steps");
    }

    // The window's tipping angles (docs/rovers/integration.md, "Window"): wider than tall tips later, a raised mass sooner.
    private static void Tipping_angles_follow_track_and_height()
    {
        RoverRig buggy = TestRovers.MoonBuggy();
        var (side, along) = Stability.TipAngles(buggy);
        Check.True(side > 20 && side < 80 && along > side, $"Moon Buggy tips at {side:F1} deg across, {along:F1} along (longer than wide)");
        RoverRig high = TestRovers.Corners(TestRovers.CornerL, LabWheels.Mesh, TestRovers.MotorL, 0.16f, [1.15f, -1.15f], 0.5f, -0.3f, 700, new Vector3(0.6f, 1.0f, 3.1f), 1.62f, 1.0f, 0.4f);
        var (highSide, _) = Stability.TipAngles(high);
        Check.True(highSide < side, $"a mass carried higher tips sooner: {highSide:F1} < {side:F1}");
    }
}

/// <summary>
/// The ready-made rovers of docs/rovers/parts.md, built by hand from the numbers of rover-parts.json, until the drive
/// layer builds them from parts. Rover frame: +X up, +Y right, +Z forward; positions relative to the centre of mass.
/// </summary>
internal static class TestRovers
{
    // The shipped motors (rover-parts.json), so the checks drive what the players get.
    public static readonly MotorSpec MotorS = LabParts.Catalogue.Motor(LabParts.Prefix + "MotorS")!;
    public static readonly MotorSpec MotorM = LabParts.Catalogue.Motor(LabParts.Prefix + "MotorM")!;
    public static readonly MotorSpec MotorL = LabParts.Catalogue.Motor(LabParts.Prefix + "MotorL")!;
    public static readonly MotorSpec MotorXL = LabParts.Catalogue.Motor(LabParts.Prefix + "MotorXL")!;

    /// <summary>A corner suspension's numbers (rover-parts.json), mirrored onto the left by the builder.</summary>
    public readonly record struct Corner(Vector2 Hub, Vector2 Pivot, Vector2 SteerPivot, float TravelUp, float TravelDown,
        float SteerMax, float SteerRate, float MassMoving, Vector2 MassCentreMoving);

    public static readonly Corner CornerL = new(new(-0.16f, 0.42f), new(0, -0.25f), new(-0.16f, 0.34f), 0.13f, 0.15f, 0.558505f, 1.047198f,
        5.5f, new(-0.123918f, 0.305067f));
    public static readonly Corner CornerXL = new(new(-0.28f, 0.62f), new(-0.06f, -0.12f), new(-0.28f, 0.52f), 0.28f, 0.28f, 0.523599f,
        1.570796f, 19, new(-0.162461f, 0.460684f));

    /// <summary>Hauler: Rover Frame L, six CornerL, six MotorL, six Mesh wheels, 330 kg, for the Moon.</summary>
    public static RoverRig Hauler(float mass = 330, float gravity = 1.62f) =>
        Corners(CornerL, LabWheels.Mesh, MotorL, 0.16f, [1.2f, 0, -1.2f], 0.5f, 0.02f, mass, new Vector3(0.35f, 1.0f, 3.1f), gravity, 1.0f, 0.4f);

    /// <summary>Moon Buggy: like the Hauler with four corners, 250 kg and two kittens.</summary>
    public static RoverRig MoonBuggy(float mass = 700, float gravity = 1.62f) =>
        Corners(CornerL, LabWheels.Mesh, MotorL, 0.16f, [1.15f, -1.15f], 0.5f, 0.02f, mass, new Vector3(0.6f, 1.0f, 3.1f), gravity, 1.0f, 0.4f);

    /// <summary>Dune Runner: Dune Frame, four CornerXL, four MotorXL, four Spring wheels, 570 kg and crew.</summary>
    public static RoverRig DuneRunner(float mass = 650, float gravity = 1.62f) =>
        Corners(CornerXL, LabWheels.Spring, MotorXL, 0.22f, [1.3f, -1.3f], 0.6f, 0.0f, mass, new Vector3(0.8f, 1.2f, 3.4f), gravity, 1.1f, 0.45f);

    /// <summary>
    /// A rover on corner suspensions. Each corner sits on a side of the chassis at <paramref name="sideY"/> and
    /// <paramref name="mountX"/>; springs are set so the arm rests at its drawn angle under the craft's weight at
    /// <paramref name="gravity"/>, with the ride frequency and damping ratio given.
    /// </summary>
    public static RoverRig Corners(Corner corner, WheelSpec wheel, MotorSpec motor, float motorLength, float[] stations, float sideY,
        float mountX, float mass, Vector3 box, float gravity, float frequency, float dampingRatio)
    {
        var joints = new List<JointSpec>();
        var coords = new List<CoordSpec>();
        var wheels = new List<WheelMount>();
        float offset = motorLength - 0.02f;   // the motor, then the wheel's own centre offset
        float lever = corner.SteerPivot.Y - corner.Pivot.Y;
        float arm = corner.Hub.Y - corner.Pivot.Y;
        int count = stations.Length * 2;
        float sprungShare = SprungShare(corner, wheel, motor, mass, count);
        foreach (float z in stations)
        foreach (int side in new[] { 1, -1 })
        {
            Vector3 At(Vector2 p, float extra = 0) => new(mountX + p.X, side * (sideY + p.Y + extra), z);
            int c = coords.Count;
            float rate = sprungShare * MathF.Pow(2 * MathF.PI * frequency, 2);   // wheel rate, N/m
            float k = rate * lever * lever;
            float preload = sprungShare * gravity * lever;
            float damping = 2 * dampingRatio * MathF.Sqrt(rate * sprungShare) * lever * lever;
            coords.Add(new CoordSpec(-corner.TravelDown / arm, corner.TravelUp / arm, k, -preload / k, damping * 0.8f, damping * 1.2f, 0, false));
            joints.Add(new JointSpec(-1, At(corner.Pivot), side > 0 ? -Vector3.UnitZ : Vector3.UnitZ, c, 1, corner.MassMoving,
                At(corner.MassCentreMoving)));
            wheels.Add(new WheelMount(joints.Count - 1, At(corner.Hub, offset), side * Vector3.UnitY, true, At(corner.SteerPivot),
                corner.SteerMax, corner.SteerRate, wheel, motor, MotorMass(motor)));
        }
        return Build(joints, coords, wheels, mass, box);
    }

    /// <summary>The craft's mass one corner carries on its spring: its share less the wheel, motor and moving pieces.</summary>
    public static float SprungShare(Corner corner, WheelSpec wheel, MotorSpec? motor, float mass, int corners) =>
        mass / corners - wheel.Mass - MotorMass(motor) - corner.MassMoving;

    public static float MotorMass(MotorSpec? motor) => motor?.Id.Replace(LabParts.Prefix, "") switch
    {
        "MotorS" => 1.2f,
        "MotorM" => 7,
        "MotorL" => 9,
        "MotorXL" => 24,
        _ => 0,
    };

    /// <summary>Scout: Rover Body S, two rocker-bogies S, six MotorS, six Scout wheels, 90 kg, on Mars.</summary>
    public static RoverRig Scout(float mass = 90) => RockerBogies(small: true, LabWheels.Scout, MotorS, 0.12f, mass, 0.23f, 0.15f,
        new Vector3(0.25f, 0.46f, 0.7f));

    /// <summary>Surveyor: Rover Body M, two rocker-bogies M, six MotorM, six Fine-Tread wheels, 430 kg.</summary>
    public static RoverRig Surveyor(float mass = 430) => RockerBogies(small: false, LabWheels.FineTread, MotorM, 0.20f, mass, 0.55f, 0.27f,
        new Vector3(0.5f, 1.1f, 1.8f));

    /// <summary>
    /// Two rocker-bogies sharing a differential: beta turns the left rocker one way and the right the other; each bogie
    /// has its own angle. The rocker pivots lie <paramref name="pivotAhead"/> ahead of the centre of mass.
    /// </summary>
    public static RoverRig RockerBogies(bool small, WheelSpec wheel, MotorSpec motor, float motorLength, float mass, float sideY,
        float pivotAhead, Vector3 box)
    {
        // rover-parts.json, right side; the left is mirrored.
        Vector3 pivot = small ? new(0, 0.05f, 0) : new(0, 0.1f, 0);
        Vector3 bogie = small ? new(-0.133f, 0.08f, -0.418f) : new(-0.24f, 0.18f, -0.754f);
        Vector3 front = small ? new(-0.355f, 0.17f, 0.486f) : new(-0.642f, 0.4f, 0.88f);
        Vector3 middle = small ? new(-0.355f, 0.21f, -0.169f) : new(-0.642f, 0.52f, -0.304f);
        Vector3 rear = small ? new(-0.355f, 0.17f, -0.764f) : new(-0.642f, 0.4f, -1.38f);
        Vector3 rockerCentre = small ? new(-0.162667f, 0.08f, 0.022667f) : new(-0.294f, 0.18f, 0.042f);
        Vector3 bogieCentre = small ? new(-0.281f, 0.08f, -0.450333f) : new(-0.508f, 0.18f, -0.812667f);
        float rockerMass = small ? 2.6f : 21, bogieMass = small ? 1.6f : 13;
        float rockerLimit = 0.436332f, bogieLimit = small ? 0.698132f : 0.785398f;
        float offset = motorLength - 0.02f;
        float friction = small ? 0.3f : 5f;

        var coords = new List<CoordSpec>
        {
            new(-rockerLimit, rockerLimit, 0, 0, 0, 0, friction, false),   // beta, the differential
            new(-bogieLimit, bogieLimit, 0, 0, 0, 0, friction, false),     // gamma right
            new(-bogieLimit, bogieLimit, 0, 0, 0, 0, friction, false),     // gamma left
        };
        var joints = new List<JointSpec>();
        var wheels = new List<WheelMount>();
        foreach (int side in new[] { 1, -1 })
        {
            Vector3 mount = new(0, side * sideY, pivotAhead);
            Vector3 At(Vector3 p, float extra = 0) => mount + new Vector3(p.X, side * (p.Y + extra), p.Z);
            // A rocker that turns nose up on one side turns nose down on the other.
            joints.Add(new JointSpec(-1, At(pivot), Vector3.UnitY, 0, side, rockerMass, At(rockerCentre)));
            int rocker = joints.Count - 1;
            joints.Add(new JointSpec(rocker, At(bogie), Vector3.UnitY, side > 0 ? 1 : 2, 1, bogieMass, At(bogieCentre)));
            int bogieJoint = joints.Count - 1;
            Vector3 axle = side * Vector3.UnitY;
            wheels.Add(new WheelMount(rocker, At(front, offset), axle, false, At(front, offset), 1.570796f, 0.785398f, wheel, motor, MotorMass(motor)));
            wheels.Add(new WheelMount(bogieJoint, At(middle, offset), axle, false, At(middle, offset), 0, 0, wheel, motor, MotorMass(motor)));
            wheels.Add(new WheelMount(bogieJoint, At(rear, offset), axle, false, At(rear, offset), 1.570796f, 0.785398f, wheel, motor, MotorMass(motor)));
        }
        return Build(joints, coords, wheels, mass, box);
    }

    /// <summary>One wheel straight on a body: the single-wheel cases.</summary>
    public static RoverRig Single(WheelSpec wheel, float mass, MotorSpec? motor = null)
    {
        // The body hangs below the axle, as in a monowheel, so the craft can stand on one wheel.
        var hub = new Vector3(0.4f * wheel.Radius, 0, 0);
        var wheels = new List<WheelMount> { new(-1, hub, Vector3.UnitY, false, hub, 0, 0, wheel, motor, MotorMass(motor)) };
        return Build([], [], wheels, mass, new Vector3(0.3f));
    }

    /// <summary>
    /// The craft's inertia is that of a box of the sprung mass around the centre plus every part at its place, so the
    /// solver's split gives the box back.
    /// </summary>
    public static RoverRig Build(List<JointSpec> joints, List<CoordSpec> coords, List<WheelMount> wheels, float mass, Vector3 box,
        bool allowWarnings = false)
    {
        float parts = 0;
        var inertia = new Matrix4x4();
        foreach (var j in joints)
        {
            parts += j.Mass;
            inertia = Add(inertia, PointInertia(j.Mass, j.MassCentre), RoverRig.PieceSpread * j.Mass);
        }
        foreach (var w in wheels)
        {
            float m = w.Wheel.Mass + w.MotorMass;
            parts += m;
            inertia = Add(inertia, PointInertia(m, w.Hub), RoverRig.PieceSpread * m);
            float t = 0.5f * w.Wheel.SpinInertia, d = w.Wheel.SpinInertia - t;
            var a = w.Axle;
            inertia = Add(inertia, new Matrix4x4(t + d * a.X * a.X, d * a.X * a.Y, d * a.X * a.Z, 0, d * a.X * a.Y, t + d * a.Y * a.Y,
                d * a.Y * a.Z, 0, d * a.X * a.Z, d * a.Y * a.Z, t + d * a.Z * a.Z, 0, 0, 0, 0, 0), 0);
        }
        float chassis = mass - parts;
        var boxInertia = new Matrix4x4(chassis / 12 * (box.Y * box.Y + box.Z * box.Z), 0, 0, 0,
            0, chassis / 12 * (box.X * box.X + box.Z * box.Z), 0, 0, 0, 0, chassis / 12 * (box.X * box.X + box.Y * box.Y), 0, 0, 0, 0, 0);
        inertia = Add(inertia, boxInertia, 0);
        // The chassis sits where it balances the parts; its own place adds m c c.
        Vector3 moment = default;
        foreach (var j in joints) moment += j.Mass * j.MassCentre;
        foreach (var w in wheels) moment += (w.Wheel.Mass + w.MotorMass) * w.Hub;
        inertia = Add(inertia, PointInertia(chassis, -moment / chassis), 0);
        inertia.M44 = 1;
        var warnings = new List<string>();
        var rig = RoverRig.Create([.. joints], [.. coords], [.. wheels], mass, inertia, warnings);
        if (warnings.Count > 0 && !allowWarnings) throw new CheckFailed("test rover: " + string.Join("; ", warnings));
        return rig;
    }

    private static Matrix4x4 PointInertia(float m, Vector3 r) => new(
        m * (r.Y * r.Y + r.Z * r.Z), -m * r.X * r.Y, -m * r.X * r.Z, 0,
        -m * r.X * r.Y, m * (r.X * r.X + r.Z * r.Z), -m * r.Y * r.Z, 0,
        -m * r.X * r.Z, -m * r.Y * r.Z, m * (r.X * r.X + r.Y * r.Y), 0, 0, 0, 0, 0);

    private static Matrix4x4 Add(Matrix4x4 a, Matrix4x4 b, float iso)
    {
        var s = a + b;
        s.M11 += iso;
        s.M22 += iso;
        s.M33 += iso;
        return s;
    }
}
