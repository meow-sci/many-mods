using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>Whole rovers through the implicit step: the rover rows of docs/rovers/physics.md "Checks".</summary>
internal static class SolverTests
{
    private const float MoonG = 1.62f, MarsG = 3.71f, EarthG = 9.81f;
    private const float Deg = MathF.PI / 180f;

    public static readonly (string, Action)[] All =
    [
        ("Host_pose_step_is_Bepus", Host_pose_step_is_Bepus),
        ("Cholesky_reads_only_the_lower_triangle", Cholesky_reads_only_the_lower_triangle),
        ("Free_flight_keeps_momentum", Free_flight_keeps_momentum),
        ("Full_throttle_in_the_air_pitches_nose_up", Full_throttle_in_the_air_pitches_nose_up),
        ("Drop_from_2_m_lands_and_settles", Drop_from_2_m_lands_and_settles),
        ("Corner_frequency_and_damping", Corner_frequency_and_damping),
        ("Rocker_bogie_shares_the_load", Rocker_bogie_shares_the_load),
        ("Parked_on_a_slope", Parked_on_a_slope),
        ("Parked_wheels_sink_as_Bekker_says", Parked_wheels_sink_as_Bekker_says),
        ("Substeps_agree", Substeps_agree),
        ("One_three_and_eight_wheels_settle", One_three_and_eight_wheels_settle),
        ("Wheel_mounted_upside_down_stays_finite", Wheel_mounted_upside_down_stays_finite),
        ("Zero_gravity_stays_finite", Zero_gravity_stays_finite),
        ("Moon_buggy_drives_in_Pan_gravity", () => Moon_buggy_drives_in_Pan_gravity(false)),
        ("Moon_buggy_overdrive_drives_in_Pan_gravity", () => Moon_buggy_drives_in_Pan_gravity(true)),
        ("Every_rover_drives_and_lands_on_every_soil", Every_rover_drives_and_lands_on_every_soil),
        ("Absurd_mass_and_long_steps_stay_sane", Absurd_mass_and_long_steps_stay_sane),
        ("Grip_follows_the_nearest_contact", Grip_follows_the_nearest_contact),
        ("Loose_long_box_turns_about_its_own_axes", Loose_long_box_turns_about_its_own_axes),
        ("Compound_contact_uses_parent_mass_and_spin", Compound_contact_uses_parent_mass_and_spin),
        ("Compound_children_share_one_reaction", Compound_children_share_one_reaction),
        ("Rejected_handoff_undoes_only_the_latest_step", Rejected_handoff_undoes_only_the_latest_step),
        ("Failed_step_restores_everything", Failed_step_restores_everything),
        ("Tread_torque_is_the_work_of_turning", Tread_torque_is_the_work_of_turning),
        ("Energy_never_rises_on_a_coasting_rover", Energy_never_rises_on_a_coasting_rover),
        ("Same_input_same_bits", Same_input_same_bits),
        ("Step_allocates_nothing", Step_allocates_nothing),
        ("Benchmark", Benchmark),
    ];

    private static DriveCommand Drive(float throttle = 0, float brake = 0, float speedLimit = 0, float steer = 0) =>
        new(throttle, brake, steer, 0, 0, 0, speedLimit, 1, DriveAids.None);

    private static void Cholesky_reads_only_the_lower_triangle()
    {
        // AddOuter leaves upper entries stale. Poison them so any use during either pass is visible.
        double[] matrix = [4, double.NaN, -2, 5];
        double[] rhs = [2, 11];
        Check.True(LinearSolve.Factor(matrix, 2), "factor using only the lower triangle");
        LinearSolve.Solve(matrix, 2, rhs);
        Check.True(rhs[0] == 2 && rhs[1] == 3, "solve using only the lower triangle");
    }

    /// <summary>The solver's prediction of the host (<see cref="HostPose"/>) against the line-by-line copy of Bepu.</summary>
    private static void Host_pose_step_is_Bepus()
    {
        var random = new Random(5);
        var rig = TestRovers.Hauler();
        double worstTurn = 0, worstRate = 0;
        for (int k = 0; k < 2000; k++)
        {
            var q = Quaternion.Normalize(new Quaternion(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f));
            var w = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 40;
            float dt = k % 2 == 0 ? 1 / 60f : 1 / 20f;
            Quaternion a = HostPose.Turn(q, w, dt), b = BepuHost.Integrate(q, w, dt);
            worstTurn = Math.Max(worstTurn, 1 - Math.Abs(Quaternion.Dot(a, b)));
            Vector3 ra = HostPose.Gyro(a, w, rig.TotalInertia, dt), rb = BepuHost.GyroscopicStep(b, rig.TotalInertia, w, dt);
            worstRate = Math.Max(worstRate, (ra - rb).Length() / w.Length());
        }
        Console.WriteLine($"     2000 random poses and rates up to 35 rad/s: turn differs by {worstTurn:E1}, rate by {worstRate:E1} of itself");
        Check.Below("turn difference (1 - |dot|)", worstTurn, 1e-6);
        Check.Below("rate difference", worstRate, 1e-5);
    }

    /// <summary>
    /// Tumbling through the host's own pose step (<see cref="BepuHost"/>) for 10 s at 1/60 s: angular momentum about
    /// the centre of mass, where no orbital share hides the spin, and energy. Jumps and tumbles are where fast rovers live.
    /// </summary>
    private static void Free_flight_keeps_momentum()
    {
        foreach (string kind in new[] { "one wheel", "Hauler", "Hauler, wheels spinning" })
        foreach (float rate in new[] { 0.6f, 2, 4, 6 })
        {
            var rig = kind == "one wheel" ? TestRovers.Single(LabWheels.Mesh, 60) : TestRovers.Hauler();
            var solver = new RoverSolver(rig, Soils.Luna);
            var run = new TestRun(solver, Ground.Level(-500), gravity: 0);
            run.Velocity = new Vector3(1, 2, 3);
            run.AngularVelocity = Vector3.Normalize(new Vector3(0.3f, 1, 0.6f)) * rate;
            if (kind.EndsWith("spinning"))
            {
                var random = new Random(3);
                for (int i = 0; i < rig.WheelCount; i++) solver.State.Spin[i] = 40 * (random.NextSingle() - 0.5f);
            }
            run.MomentumAboutCentre(out Vector3 p0, out Vector3 l0);
            double e0 = run.Energy(), highest = e0;
            for (int s = 0; s < 600; s++)
            {
                run.Step(default);
                highest = Math.Max(highest, run.Energy());
            }
            run.MomentumAboutCentre(out Vector3 p1, out Vector3 l1);
            double e1 = run.Energy();
            double linear = (p1 - p0).Length() / p0.Length(), angular = (l1 - l0).Length() / l0.Length();
            double gained = (highest - e0) / e0, lost = (e0 - e1) / e0;
            Console.WriteLine($"     {kind}, {rate} rad/s: linear momentum off by {linear:P4}, spin by {angular:P4}, " +
                $"energy at most {gained:+0.000%;-0.000%} and at the end {-lost:+0.000%;-0.000%}");
            Check.True(run.Failures == 0, "no failed steps");
            Check.Below("linear momentum change", linear, 0.0005);
            Check.Below("spin momentum change", angular, 0.005);
            Check.Below("energy gained", gained, 0.01);
            // A tumble swings the Hauler's links against their dampers (and the implicit step damps springs a little):
            // at 4 and 6 rad/s it loses 15 to 21 % at 1/60 s and nearly as much at 1/240 s. The rigid one-wheeler
            // has nothing to take energy but the host's own pose step.
            if (kind == "one wheel") Check.Below("energy lost", lost, 0.01);
        }
    }

    private static void Full_throttle_in_the_air_pitches_nose_up()
    {
        var rig = TestRovers.Hauler();
        var solver = new RoverSolver(rig, Soils.Luna);
        var run = new TestRun(solver, Ground.Flat, gravity: 0) { Position = new Vector3(500, 0, 0) };
        for (int s = 0; s < 60; s++) run.Step(Drive(throttle: 1));
        run.Momentum(out _, out Vector3 l);
        float spinMomentum = 0;
        for (int i = 0; i < rig.WheelCount; i++) spinMomentum += rig.Wheels[i].Wheel.SpinInertia * solver.State.Spin[i] * rig.Wheels[i].Axle.Y;
        float pitch = run.AngularVelocity.Y;
        // Nose up is a turn about +Y (forward toward up). The chassis takes what the wheels gained the other way.
        float pitchInertia = rig.TotalInertia.M22;
        Console.WriteLine($"     after 1 s at full throttle: pitch rate {pitch:F4} rad/s, wheels' spin momentum {spinMomentum:F2} N m s, " +
            $"expected about {-spinMomentum / pitchInertia:F4} rad/s, total angular momentum {l.Length():E2}");
        Check.Above("pitch rate (nose up)", pitch, 0);
        Check.Near("pitch rate", pitch, -spinMomentum / pitchInertia, 0.15 * MathF.Abs(spinMomentum / pitchInertia));
    }

    private static void Drop_from_2_m_lands_and_settles()
    {
        var rig = TestRovers.DuneRunner();
        var solver = new RoverSolver(rig, Soils.Luna);
        var run = new TestRun(solver, Ground.Flat, gravity: MoonG);
        run.Settle(2);
        float landed = -1;
        float worstOut = 0;
        for (int s = 0; s < 60 * 12; s++)
        {
            run.Step(Drive(brake: 1));
            if (landed < 0 && run.Report.WheelsTouching > 0) landed = run.Time;
            for (int c = 0; c < rig.CoordCount; c++)
                worstOut = MathF.Max(worstOut, MathF.Max(solver.State.Q[c] - rig.Coords[c].Max, rig.Coords[c].Min - solver.State.Q[c]));
            if (landed >= 0 && run.Time > landed + 3) break;
        }
        Console.WriteLine($"     Dune Runner dropped 2 m on the Moon: touched at {landed:F2} s, 3 s later speed {run.Velocity.Length() * 1000:F1} mm/s, " +
            $"turn {run.AngularVelocity.Length():F4} rad/s");
        Check.True(landed > 0, "it lands");
        Check.True(run.Failures == 0, "no failed steps");
        Check.True(run.Report.WheelsTouching == 4, "on all four wheels");
        Check.Below("speed 3 s after landing (m/s)", run.Velocity.Length(), 0.02);
        Check.Below("suspension past its limits (rad)", worstOut, 1e-6);
    }

    /// <summary>
    /// A heave of the Dune Runner on firm ground: frequency and damping against the springs, dampers and tread in
    /// series, from the measured tread stiffness.
    /// </summary>
    private static void Corner_frequency_and_damping()
    {
        const float frequency = 1.1f, ratio = 0.2f;
        // The arm's pivot level with the kingpin, so the wheel moves straight up and down: a pivot above it swings the
        // tread sideways too, and the soil's grip across then stiffens the heave (as it does on a real swing axle).
        var corner = TestRovers.CornerXL with { Pivot = new Vector2(TestRovers.CornerXL.SteerPivot.X, TestRovers.CornerXL.Pivot.Y) };
        var rig = TestRovers.Corners(corner, LabWheels.Spring, TestRovers.MotorXL, 0.22f, [1.3f, -1.3f], 0.6f, 0, 650,
            new Vector3(0.8f, 1.2f, 3.4f), EarthG, frequency, ratio);
        var solver = new RoverSolver(rig, Soils.Earth);
        var run = new TestRun(solver, Ground.Flat, gravity: EarthG);
        run.Settle(0.0f);
        for (int s = 0; s < 600; s++) run.Step(Drive(brake: 1));
        float rest = run.Position.X;
        // Wheel rate, sprung mass and tread stiffness of one corner, as the builder set them.
        var spec = rig.Coords[0];
        float lever = corner.SteerPivot.Y - corner.Pivot.Y;
        float rate = spec.Spring / (lever * lever);
        float design = TestRovers.SprungShare(corner, LabWheels.Spring, TestRovers.MotorXL, 650, 4);
        // What really rides on the spring: the arm's pieces swing with the wheel by their lever squared.
        float swing = (corner.MassCentreMoving.Y - corner.Pivot.Y) / lever;
        float sprung = design + corner.MassMoving * (1 - swing * swing);
        float tread = solver.LastTread(0).NormalStiffness;
        float ride = rate * tread / (rate + tread);
        double expected = Math.Sqrt(ride / sprung) / (2 * Math.PI);
        double expectedRatio = ratio * Math.Sqrt(rate * design) / Math.Sqrt(ride * sprung);
        run.Velocity += new Vector3(0.1f, 0, 0);
        var heights = new List<(float T, float X)>();
        float start = run.Time;
        for (int s = 0; s < 60 * 4; s++)
        {
            run.Step(Drive(brake: 1));
            heights.Add((run.Time - start, run.Position.X - rest));
        }
        // Peaks of the swing about rest: their spacing is the period, their ratio the damping.
        var peaks = new List<(float T, float A)>();
        for (int k = 1; k + 1 < heights.Count; k++)
        {
            float a = MathF.Abs(heights[k].X);
            if (a > MathF.Abs(heights[k - 1].X) && a >= MathF.Abs(heights[k + 1].X) && a > 1e-4f) peaks.Add((heights[k].T, heights[k].X));
        }
        Check.True(peaks.Count >= 3, $"at least three half swings ({peaks.Count})");
        // Peaks alternate in sign: every second one is a period later.
        double measured = 1 / (peaks[2].T - peaks[0].T);
        double decrement = Math.Log(Math.Abs(peaks[0].A / peaks[2].A));
        double zeta = decrement / Math.Sqrt(4 * Math.PI * Math.PI + decrement * decrement);
        double damped = expected * Math.Sqrt(1 - expectedRatio * expectedRatio);
        Console.WriteLine($"     wheel rate {rate:F0} N/m, tread {tread:F0} N/m, sprung {sprung:F0} kg: expected {damped:F3} Hz damped, " +
            $"ratio {expectedRatio:F3}; measured {measured:F3} Hz, ratio {zeta:F3}");
        Check.Near("damped frequency (Hz)", measured, damped, 0.1 * damped);
        Check.Near("damping ratio", zeta, expectedRatio, 0.1 * expectedRatio);
    }

    private static void Rocker_bogie_shares_the_load()
    {
        foreach (bool raised in new[] { false, true })
        {
            var rig = TestRovers.Scout();
            var solver = new RoverSolver(rig, Soils.Mars);
            Ground ground = raised ? Ground.Plateau(rig.Wheels[0].Hub.Z, rig.Wheels[0].Hub.Y, 0.1f) : Ground.Flat;
            var run = new TestRun(solver, ground, gravity: MarsG, spacing: 0.1f);
            run.Settle(raised ? 0.12f : 0.01f);
            for (int s = 0; s < 60 * 6; s++) run.Step(Drive(brake: 1));
            float weight = 90 * MarsG;
            float worst = 0;
            var loads = new List<string>();
            for (int i = 0; i < rig.WheelCount; i++)
            {
                float share = run.Report.Wheels[i].Load / (weight / 6);
                worst = MathF.Max(worst, MathF.Abs(share - 1));
                loads.Add($"{share:F2}");
            }
            Console.WriteLine($"     Scout on {(raised ? "level ground, front right wheel 0.1 m up" : "level ground")}: loads over a sixth " +
                $"{string.Join(" ", loads)}, beta {solver.State.Q[0] / Deg:F1} deg");
            Check.Below($"largest load off a sixth ({(raised ? "raised" : "level")})", worst, raised ? 0.40 : 0.25);
        }
    }

    private static void Parked_on_a_slope()
    {
        foreach (var (name, rig, soil, g) in new (string, RoverRig, SoilDef, float)[]
                 {
                     ("Moon Buggy", TestRovers.MoonBuggy(), Soils.Luna, MoonG), ("Hauler", TestRovers.Hauler(), Soils.Luna, MoonG),
                     ("Scout", TestRovers.Scout(), Soils.Luna, MoonG), ("Surveyor", TestRovers.Surveyor(), Soils.Luna, MoonG),
                     ("Dune Runner", TestRovers.DuneRunner(gravity: MarsG), Soils.Mars, MarsG),
                 })
        foreach (float slope in new[] { 8f, 15f })
        {
            var run = new TestRun(new RoverSolver(rig, soil), Ground.Slope(slope * Deg), gravity: g);
            run.Settle(0.01f);
            for (int s = 0; s < 60 * 10; s++) run.Step(Drive(brake: 1));
            Vector3 start = run.Position;
            for (int s = 0; s < 60 * 60; s++) run.Step(Drive(brake: 1));
            float creep = (run.Position - start).Length();
            Console.WriteLine($"     {name} braked on {slope} deg of {soil.Id}: creeps {creep * 1000:F2} mm in the minute after 10 s");
            Check.True(run.Failures == 0, $"{name} on {slope} deg: no failed steps");
            Check.Below($"{name} on {slope} deg: creep in a minute (m)", creep, 0.001);
        }
    }

    /// <summary>
    /// Braked rovers placed on flat ground, on a 4.3 degree slope, dropped 2 cm and sliding sideways at 0.3 m/s: after
    /// 10 minutes at rest each wheel sinks as deep as Bekker says for the largest load it has carried since it came to
    /// rest, 5 s on (a fresh wheel pressed into fresh soil, <see cref="WheelRig.Settle"/>), plus what its slip dug, within 25 %,
    /// and no deeper than after the first minute. Jitter of a parked wheel once ratcheted it to three times that.
    /// </summary>
    private static void Parked_wheels_sink_as_Bekker_says()
    {
        var cases = new List<(string Name, Func<RoverRig> Rig, float Slope, float Gap, Vector3 Push)>();
        foreach (var (rover, make) in new (string, Func<RoverRig>)[] { ("Surveyor", () => TestRovers.Surveyor()), ("Hauler", () => TestRovers.Hauler()) })
        {
            cases.Add(($"{rover} on flat", make, 0, 0, default));
            cases.Add(($"{rover} on 4.3 deg", make, 4.3f, 0, default));
            cases.Add(($"{rover} dropped 2 cm", make, 0, 0.02f, default));
            cases.Add(($"{rover} slid sideways", make, 0, 0, new Vector3(0, 0.3f, 0)));
        }
        var lines = new string[cases.Count];
        var failures = new string?[cases.Count];
        Parallel.For(0, cases.Count, n =>
        {
            var (name, make, slope, gap, push) = cases[n];
            var rig = make();
            var solver = new RoverSolver(rig, Soils.Luna);
            var run = new TestRun(solver, slope > 0 ? Ground.Slope(slope * Deg) : Ground.Flat, gravity: MoonG);
            // Parked along the slope (rising forward), every wheel on the ground: set level, the low wheels fell 10 cm.
            run.Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, slope * Deg);
            run.Settle(gap);
            run.Velocity = push;
            int wheels = rig.WheelCount;
            var peak = new float[wheels];
            var atMinute = new float[wheels];
            for (int s = 0; s < 60 * 600; s++)
            {
                run.Step(Drive(brake: 1));
                // The load that pressed the soil: the largest once the landing or slide is over (its impact presses
                // deeper, as it should, and is not what Bekker's static sinkage is for).
                if (s >= 60 * 5)
                    for (int w = 0; w < wheels; w++) peak[w] = MathF.Max(peak[w], run.Report.Wheels[w].Load);
                if (s == 60 * 60 - 1)
                    for (int w = 0; w < wheels; w++) atMinute[w] = run.Report.Wheels[w].Sinkage;
            }
            string line = $"{name}:";
            string? failed = null;
            for (int w = 0; w < wheels; w++)
            {
                var wheel = rig.Wheels[w].Wheel;
                float bekker = new WheelRig(wheel, Soils.Luna, MoonG, peak[w]).Settle().Sinkage;
                float dug = solver.State.Shear[w].Dig;
                float expected = bekker + dug, sunk = run.Report.Wheels[w].Sinkage;
                line += $" [{sunk * 1000:F1} mm, 1 min {atMinute[w] * 1000:F1}, Bekker {bekker * 1000:F1} at {peak[w]:F0} N + dug {dug * 1000:F1}]";
                if (failed is null && !(MathF.Abs(sunk - expected) <= 0.25f * expected))
                    failed = $"{name}, wheel {w}: sinkage {sunk * 1000:F1} mm against Bekker {expected * 1000:F1} mm";
                else if (failed is null && !(sunk - atMinute[w] <= 0.05f * expected))
                    failed = $"{name}, wheel {w}: sank from {atMinute[w] * 1000:F1} mm after a minute to {sunk * 1000:F1} mm";
            }
            if (run.Failures > 0) failed ??= $"{name}: {run.Failures} failed steps";
            lines[n] = line;
            failures[n] = failed;
        });
        foreach (string line in lines) Console.WriteLine("     " + line);
        foreach (string? failed in failures) Check.True(failed is null, failed ?? "");
    }

    /// <summary>A 10 s drive over bumps with 2, 4, 8 and 12 substeps ends in the same place.</summary>
    private static void Substeps_agree()
    {
        var ends = new List<Vector3>();
        foreach (int substeps in new[] { 12, 8, 4, 2 })
        {
            var rig = TestRovers.Hauler();
            var solver = new RoverSolver(rig, Soils.Luna) { ForcedSubsteps = substeps };
            var run = new TestRun(solver, Ground.Bumps(0.08f, 2.5f), gravity: MoonG);
            run.Settle(0.01f);
            for (int s = 0; s < 600; s++) run.Step(Drive(throttle: 0.5f, speedLimit: 2));
            ends.Add(run.Position);
            Console.WriteLine($"     {substeps,2} substeps: end at {run.Position.Z:F3} m forward, {run.Position.Y:F3} m aside, failures {run.Failures}");
        }
        float travel = ends[0].Z;
        Check.Above("distance driven (m)", travel, 5);
        for (int k = 1; k < ends.Count; k++) Check.Below($"end place against 12 substeps, case {k}", (ends[k] - ends[0]).Length(), 0.05 * travel);
    }

    private static void One_three_and_eight_wheels_settle()
    {
        var wheel = LabWheels.FineTread;
        var cases = new List<(string, RoverRig)>
        {
            ("one wheel", TestRovers.Single(wheel, 40)),
            ("three wheels", Rigid(wheel, [new(0, 0.5f, 0.6f), new(0, -0.5f, 0.6f), new(0, 0, -0.6f)], 120)),
            ("eight wheels", TestRovers.Corners(TestRovers.CornerL, wheel, TestRovers.MotorL, 0.16f, [1.5f, 0.5f, -0.5f, -1.5f], 0.5f, 0,
                600, new Vector3(0.4f, 1, 3.5f), MarsG, 1.2f, 0.4f)),
        };
        foreach (var (name, rig) in cases)
        {
            var solver = new RoverSolver(rig, Soils.Mars);
            var run = new TestRun(solver, Ground.Flat, gravity: MarsG);
            run.Settle(0.05f);
            for (int s = 0; s < 60 * 5; s++) run.Step(Drive(brake: 1));
            Console.WriteLine($"     {name}: after 5 s speed {run.Velocity.Length() * 1000:F2} mm/s, wheels touching {run.Report.WheelsTouching}");
            Check.True(run.AllFinite && run.Failures == 0, $"{name}: finite");
            Check.Below($"{name}: speed after 5 s (m/s)", run.Velocity.Length(), 0.01);
            Check.True(run.Report.WheelsTouching == rig.WheelCount, $"{name}: all wheels down");
        }
    }

    /// <summary>Wheels straight on a body, no suspension.</summary>
    private static RoverRig Rigid(WheelSpec wheel, Vector3[] hubs, float mass)
    {
        var wheels = new List<WheelMount>();
        foreach (var hub in hubs)
            wheels.Add(new WheelMount(-1, hub, hub.Y >= 0 ? Vector3.UnitY : -Vector3.UnitY, false, hub, 0, 0, wheel, TestRovers.MotorM, 7));
        return TestRovers.Build([], [], wheels, mass, new Vector3(0.3f, 1, 1.4f));
    }

    private static void Wheel_mounted_upside_down_stays_finite()
    {
        var wheel = LabWheels.Chevron;
        var wheels = new List<WheelMount>
        {
            new(-1, new(-0.4f, 0.6f, 0.7f), Vector3.UnitY, false, new(-0.4f, 0.6f, 0.7f), 0, 0, wheel, TestRovers.MotorM, 7),
            new(-1, new(-0.4f, -0.6f, 0.7f), -Vector3.UnitY, false, new(-0.4f, -0.6f, 0.7f), 0, 0, wheel, TestRovers.MotorM, 7),
            new(-1, new(-0.4f, 0.6f, -0.7f), Vector3.UnitY, false, new(-0.4f, 0.6f, -0.7f), 0, 0, wheel, TestRovers.MotorM, 7),
            new(-1, new(-0.4f, -0.6f, -0.7f), -Vector3.UnitY, false, new(-0.4f, -0.6f, -0.7f), 0, 0, wheel, TestRovers.MotorM, 7),
            new(-1, new(0.5f, 0, 0), Vector3.UnitY, false, new(0.5f, 0, 0), 0, 0, wheel, TestRovers.MotorM, 7),          // on the roof
            new(-1, new(-0.4f, 0, 0), Vector3.UnitX, false, new(-0.4f, 0, 0), 0, 0, wheel, TestRovers.MotorM, 7),        // lying flat
        };
        var rig = TestRovers.Build([], [], wheels, 300, new Vector3(0.4f, 1.2f, 1.6f), allowWarnings: true);
        var solver = new RoverSolver(rig, Soils.Earth);
        var run = new TestRun(solver, Ground.Bumps(0.05f, 1.5f), gravity: EarthG);
        run.Settle(0.3f);
        for (int s = 0; s < 60 * 4; s++) run.Step(Drive(throttle: 1, steer: 0.5f));
        // Upside down: the roof wheel and the flat one on the ground.
        run.Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI);
        run.Settle(0.2f);
        for (int s = 0; s < 60 * 4; s++) run.Step(Drive(throttle: 1));
        Console.WriteLine($"     odd wheels: finite {run.AllFinite}, failures {run.Failures}, wheels touching upside down {run.Report.WheelsTouching}");
        Check.True(run.AllFinite && run.Failures == 0, "finite and never failed");
    }

    private static void Zero_gravity_stays_finite()
    {
        var rig = TestRovers.Surveyor();
        var solver = new RoverSolver(rig, Soils.Mars);
        var run = new TestRun(solver, Ground.Bumps(0.1f, 2), gravity: MarsG);
        run.Settle(0.01f);
        for (int s = 0; s < 120; s++) run.Step(Drive(brake: 1));
        run.Gravity = 0;
        for (int s = 0; s < 600; s++) run.Step(Drive(throttle: 1));
        Console.WriteLine($"     no gravity, driving: speed {run.Velocity.Length():F3} m/s, height {run.Position.X:F2} m, failures {run.Failures}");
        Check.True(run.AllFinite && run.Failures == 0, "finite");
    }

    private static void Moon_buggy_drives_in_Pan_gravity(bool boosted)
    {
        const float panGravity = 0.00153f;
        var rig = TestRovers.MoonBuggy(mass: 750, gravity: panGravity);
        foreach (var command in new[] { Drive(throttle: 0.25f) with { Aids = DriveAids.All },
                     Drive() with { Aids = DriveAids.All, TargetSpeed = 0.025f },
                     Drive() with { Aids = DriveAids.All, TargetSpeed = 0.005f } })
        {
            var solver = new RoverSolver(rig, Soils.Luna);
            if (boosted) solver.Drive.SetMotors(rig.Wheels.ToArray().Select(w => w.Motor?.Overdrive(float.MaxValue, float.MaxValue)).ToArray());
            var run = new TestRun(solver, Ground.Flat, gravity: panGravity);
            run.Settle(0.01f);
            for (int step = 0; step < 40 * 60; step++) run.Step(Drive(brake: 1));
            int settled = run.Report.WheelsTouching, leastTouching = settled;
            float start = run.Position.Z;
            for (int step = 0; step < 25 * 60; step++)
            {
                run.Step(command);
                leastTouching = Math.Min(leastTouching, run.Report.WheelsTouching);
            }
            float distance = run.Position.Z - start, speed = run.Velocity.Length();
            for (int step = 0; step < 50 * 60; step++) run.Step(Drive(brake: 1) with { Aids = DriveAids.All });
            Console.WriteLine($"     Pan gravity ({(command.HasTargetSpeed ? $"set speed {command.TargetSpeed:F3}" : "throttle")}): {settled} wheels settled, " +
                $"{leastTouching} minimum while driving; travelled {distance:F4} m at {speed:F4} m/s; " +
                $"braked to {run.Velocity.Length():F4} m/s with {run.Report.WheelsTouching} wheels, failures {run.Failures}");
            Check.True(run.AllFinite && run.Failures == 0, "finite, no failed step");
            Check.True(settled >= 3 && leastTouching >= 3, "at least three wheels support the assisted buggy");
            Check.True(distance >= 0.025f * panGravity * 25 * 25, "measurable forward motion against Pan gravity");
            Check.True(run.Report.WheelsTouching >= 3, "the brakes regain support on at least three wheels");
            Check.Below("speed after braking (m/s)", run.Velocity.Length(), Math.Max(0.003f, 0.6f * speed + 0.003f));
        }

        // Disabling the aid still permits the original wheel reaction, useful when the driver wants it in flight.
        if (boosted) return;
        var manual = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: panGravity);
        manual.Settle(0.01f);
        manual.Step(Drive(throttle: 0.25f));
        Check.Near("manual total motor torque (N m)", manual.Report.Wheels.Sum(w => Math.Abs(w.MotorTorque)),
            0.25f * rig.Wheels.ToArray().Sum(w => w.Motor!.StallTorque), 0.1);
    }

    /// <summary>
    /// Every ready-made rover on every soil at its own gravity (1 g on earth): full throttle for 5 s, and dropped onto
    /// flat ground at 5, 10, 20 and 30 m/s. No step throws or fails, everything stays finite, and nothing comes out of
    /// a landing faster than it went in.
    /// </summary>
    private static void Every_rover_drives_and_lands_on_every_soil()
    {
        foreach (var (soil, g) in new[] { (Soils.Earth, EarthG), (Soils.Mars, MarsG), (Soils.Luna, MoonG) })
        foreach (var (name, make) in new (string, Func<RoverRig>)[]
                 {
                     ("Hauler", () => TestRovers.Hauler(gravity: g)), ("Moon Buggy", () => TestRovers.MoonBuggy(gravity: g)),
                     ("Dune Runner", () => TestRovers.DuneRunner(gravity: g)), ("Scout", () => TestRovers.Scout()),
                     ("Surveyor", () => TestRovers.Surveyor()),
                 })
        {
            var rig = make();
            {
                var solver = new RoverSolver(rig, soil);
                var run = new TestRun(solver, Ground.Flat, gravity: g);
                run.Settle(0.01f);
                for (int s = 0; s < 300; s++) run.Step(Drive(throttle: 1));
                Check.True(solver.LastThrow is null, $"{name} on {soil.Id}, full throttle: no step threw ({solver.LastThrow?.Message})");
                Check.True(run.AllFinite && run.Failures == 0, $"{name} on {soil.Id}, full throttle: finite, no failed step ({run.Failures})");
            }
            float fastest = 0, sunk = float.MaxValue;
            foreach (float speed in new[] { 5f, 10, 20, 30 })
            {
                var solver = new RoverSolver(rig, soil);
                var run = new TestRun(solver, Ground.Flat, gravity: g);
                run.Settle(0.3f);
                run.Velocity = -speed * run.Up;
                float after = 0, deepest = float.MaxValue;
                for (int s = 0; s < 180; s++)
                {
                    run.Step(Drive());
                    if (s > 30) after = MathF.Max(after, run.Velocity.Length());
                    for (int i = 0; i < rig.WheelCount; i++) deepest = MathF.Min(deepest, run.Hub(i).X);
                }
                sunk = MathF.Min(sunk, deepest);
                fastest = MathF.Max(fastest, after / speed);
                Check.True(solver.LastThrow is null, $"{name} on {soil.Id} dropped at {speed} m/s: no step threw ({solver.LastThrow?.Message})");
                Check.True(run.AllFinite && run.Failures == 0, $"{name} on {soil.Id} dropped at {speed} m/s: finite, no failed step ({run.Failures})");
                Check.Below($"{name} on {soil.Id} dropped at {speed} m/s: speed after the landing over the speed before", after / speed, 1);
            }
            // How deep the soil lets a hard landing sink the hubs is the soil's matter (reported, not checked here).
            Console.WriteLine($"     {name} on {soil.Id}: drove 5 s, landed at 5 to 30 m/s, fastest after a landing {fastest:P0} of the speed in, " +
                $"lowest hub {sunk:F2} m from the surface");
        }
    }

    /// <summary>
    /// A Hauler's parts on a craft of 1 kg, 30 kg or 50 t, at 1/60 and 1/20 s, driving and steering over bumps at 1 g
    /// for 10 s. A solve can be finite and absurd (1 kg at 1/20 s once came back at 2e10 m/s): such a step must fail,
    /// so speeds stay sane and failures stay rare.
    /// </summary>
    private static void Absurd_mass_and_long_steps_stay_sane()
    {
        foreach (float mass in new[] { 1f, 30, 50000 })
        foreach (float dt in new[] { 1 / 60f, 1 / 20f })
        {
            var rig = TestRovers.Hauler();
            var solver = new RoverSolver(rig, Soils.Earth);
            var inertia = new Matrix4x4(mass, 0, 0, 0, 0, mass, 0, 0, 0, 0, mass, 0, 0, 0, 0, 1);
            solver.SetMass(mass, inertia);
            var run = new TestRun(solver, Ground.Bumps(0.1f, 2), gravity: EarthG) { Dt = dt, BodyInertia = inertia };
            run.Settle(0.05f);
            float fastest = 0, spin = 0;
            int steps = (int)(10 / dt);
            for (int s = 0; s < steps; s++)
            {
                run.Step(Drive(throttle: s * dt < 6 ? 1 : 0, steer: s * dt > 3 ? 1 : 0));
                fastest = MathF.Max(fastest, run.Velocity.Length());
                spin = MathF.Max(spin, run.AngularVelocity.Length());
            }
            Console.WriteLine($"     {mass} kg at 1/{1 / dt:F0} s: fastest {fastest:F1} m/s, {spin:F1} rad/s, {run.Failures} failed steps of {steps}");
            Check.True(run.AllFinite && solver.LastThrow is null, $"{mass} kg at 1/{1 / dt:F0} s: finite, nothing thrown");
            // 50 t on wheels made for a few hundred kg bottoms them over the bumps and bounces off the rims: 21 m/s.
            Check.Below($"{mass} kg at 1/{1 / dt:F0} s: fastest (m/s)", fastest, mass > 1000 ? 25 : 20);
            Check.Below($"{mass} kg at 1/{1 / dt:F0} s: turn rate (rad/s)", spin, 20);
            Check.Below($"{mass} kg at 1/{1 / dt:F0} s: failed steps", run.Failures, steps / 100 + 1);
        }
    }

    /// <summary>
    /// A 4 m pole lying along world Z (its own X), pushed sideways at one end, turns as a pole does: easily about its
    /// short axes, the world-axes inverse inertia given as the adapter builds it from the shape's own.
    /// </summary>
    private static void Loose_long_box_turns_about_its_own_axes()
    {
        const float mass = 10;
        var half = new Vector3(2, 0.1f, 0.1f);
        var local = new Vector3(
            3 / (mass * (half.Y * half.Y + half.Z * half.Z)),
            3 / (mass * (half.X * half.X + half.Z * half.Z)),
            3 / (mass * (half.X * half.X + half.Y * half.Y)));
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.4f);
        var r = Matrix4x4.CreateFromQuaternion(turn);
        var world = Matrix4x4.Transpose(r) * Matrix4x4.CreateScale(local) * r;   // as ObstacleGather does
        var pole = new ConvexShape { Kind = ShapeKind.Box, HalfSize = half, Orientation = turn, Position = new Vector3(0, 0, 5), InverseMass = 1 / mass, InverseInertia = world };
        Vector3 end = pole.Position + Vector3.Transform(new Vector3(half.X, 0, 0), turn);
        var impulse = new Vector3(0, 3, 0);
        RoverSolver.PushLoose(ref pole, end, impulse);

        Vector3 moment = Vector3.Cross(end - pole.Position, impulse);
        Vector3 expected = Vector3.Transform(Vector3.Transform(moment, Quaternion.Conjugate(turn)) * local, turn);
        Console.WriteLine($"     pole pushed at its end: turns at {pole.AngularVelocity.Length():F3} rad/s, expected {expected.Length():F3}");
        Check.Below("turn rate against its own axes (rad/s)", (pole.AngularVelocity - expected).Length(), 1e-4 * expected.Length());
        Check.Below("speed against impulse over mass (m/s)", (pole.Velocity - impulse / mass).Length(), 1e-6);
    }

    // A 10 kg body with 0.5 kg m² about X, struck along Z two metres from its centre. Treating the child
    // as a separate body gives 0.1 / kg instead of 8.1 / kg and misses the 4 m/s due to the parent's spin.
    private static void Compound_contact_uses_parent_mass_and_spin()
    {
        var child = Boulder(4, new Vector3(10, 2, 0), 0.1f);
        child.BodyId = 1;
        child.BodyOffset = 2 * Vector3.UnitY;
        child.Velocity = -Vector3.UnitZ;
        child.AngularVelocity = 2 * Vector3.UnitX;
        child.InverseMass = 0.1f;
        child.InverseInertia = Matrix4x4.CreateScale(2, 0.5f, 0.4f);
        Vector3 point = child.Position;
        Check.Near("point speed (m/s)", child.VelocityAt(point).Z, 3, 1e-6);
        Check.Near("effective inverse mass (1/kg)", RoverSolver.LooseInverseMass(child, point, Vector3.UnitZ), 8.1, 1e-6);
        float dt = MathF.PI / 4;
        Vector3 travel = child.Travel(dt, out _, out Vector3 offset);
        Check.Below("arm after a quarter turn (m)", (offset - 2 * Vector3.UnitZ).Length(), 1e-5);
        Check.Below("centre follows linear motion (m)", (child.Position + travel - offset - (child.BodyCentre + dt * child.Velocity)).Length(), 1e-5);
        RoverSolver.PushLoose(ref child, point, 3 * Vector3.UnitZ);
        Check.Near("spin after 6 N m s (rad/s)", child.AngularVelocity.X, 14, 1e-6);
        Check.Near("contact speed after push (m/s)", child.VelocityAt(point).Z, 3 + 3 * 8.1, 1e-5);

        var obstacles = new ObstacleSet();
        Check.True(obstacles.TryAdd(child), "valid dynamic shape");
        Check.True(!obstacles.TryAdd(child with { AngularVelocity = new Vector3(float.NaN) }), "reject invalid spin");
        Check.True(!obstacles.TryAdd(child with { BodyOffset = new Vector3(float.PositiveInfinity) }), "reject invalid lever arm");
        Check.True(!obstacles.TryAdd(child with { InverseMass = float.NaN }), "reject invalid mass");
        Check.True(!obstacles.TryAdd(child with { InverseInertia = Matrix4x4.CreateScale(float.NaN) }), "reject invalid inertia");
    }

    // The same front face on both wheels, first a single box, then two boxes carried by one rigid body.
    // A third piece away from the wheels is first in the set, so it has to receive both wheels' impulses.
    private static void Compound_children_share_one_reaction()
    {
        var rig = TestRovers.Hauler();
        var front = rig.Wheels[0];
        float side = front.Hub.Y;
        var input = new StepInput { Dt = 1 / 60f, Orientation = Quaternion.Identity, Up = Vector3.UnitX };
        foreach (float mass in new[] { 5f, 50f, 500f })
        foreach (float speed in new[] { 2f, 10f, 30f })
        foreach (float spin in new[] { -0.5f, 0.5f })
        {
            input.Velocity = speed * Vector3.UnitZ;
            var box = new ConvexShape
            {
                Kind = ShapeKind.Box, HalfSize = new Vector3(1, 2 * side, 0.2f), Orientation = Quaternion.Identity,
                Position = new Vector3(front.Hub.X, 0, front.Hub.Z + front.Wheel.Radius + 0.19f),
                InverseMass = 1 / mass, InverseInertia = Matrix4x4.CreateScale(1 / mass), AngularVelocity = spin * Vector3.UnitX,
                Grip = 1, Id = 1,
            };
            var single = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Level(-5), 0);
            var split = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Level(-5), 0);
            single.Prepare();
            split.Prepare();
            Check.True(single.Obstacles.TryAdd(box), "single box");
            foreach (float y in new[] { 0.25f * side, side, -side })
            {
                var offset = Vector3.UnitY * y;
                Check.True(split.Obstacles.TryAdd(box with
                {
                    BodyId = 1, BodyOffset = offset, Position = box.Position + offset,
                    HalfSize = new Vector3(1, split.Obstacles.Count == 0 ? 0.1f : 0.5f * side, 0.2f), Id = split.Obstacles.Count + 1
                }), "compound child");
            }
            single.Solver.Step(input, single.Patch, single.Obstacles, default, single.Report);
            split.Solver.Step(input, split.Patch, split.Obstacles, default, split.Report);
            Check.True(!single.Report.Failed && !split.Report.Failed, "both steps solved");
            float impulse = single.Obstacles.ImpulseOn(0).Length();
            Check.Above("contact impulse (N s)", impulse, 0.1);
            Check.Below("linear impulse difference (share)", (split.Obstacles.ImpulseOn(0) - single.Obstacles.ImpulseOn(0)).Length() / impulse, 0.002);
            Check.Below("angular impulse difference per linear impulse (m)", (split.Obstacles.AngularImpulseOn(0) - single.Obstacles.AngularImpulseOn(0)).Length() / impulse, 0.002);
            for (int i = 1; i <= 2; i++)
            {
                ref var child = ref split.Obstacles[i];
                Check.True(split.Obstacles.ImpulseOn(i) == default && split.Obstacles.AngularImpulseOn(i) == default, "one push per body");
                Check.True(child.BodyOffset == Vector3.UnitY * (i == 1 ? side : -side) && child.BodyCentre == box.Position
                    && child.AngularVelocity == box.AngularVelocity && child.Velocity == box.Velocity && child.Orientation == box.Orientation,
                    "each child's pose and motion are restored");
            }
        }
    }

    private static void Rejected_handoff_undoes_only_the_latest_step()
    {
        var rig = TestRovers.Hauler();
        var solver = new RoverSolver(rig, Soils.Luna);
        var run = new TestRun(solver, Ground.Level(-5), 0);
        var front = rig.Wheels[0];
        var rock = Boulder(1, front.Hub + (front.Wheel.Radius + 0.13f) * Vector3.UnitZ, 0.15f) with
        {
            BodyId = 3, BodyOffset = Vector3.UnitY, AngularVelocity = 0.1f * Vector3.UnitX,
            InverseMass = 0.01f, InverseInertia = Matrix4x4.CreateScale(0.01f)
        };
        run.AddShape(rock);
        run.Prepare();
        var input = new StepInput { Dt = run.Dt, Velocity = Vector3.UnitZ, Orientation = Quaternion.Identity, Up = run.Up };
        var command = Drive(1, steer: 0.2f) with { RideHeight = 1, Aids = DriveAids.All };
        string before = Snapshot(solver.State);
        double stored = solver.SpringEnergy();
        Vector3 first = default;
        for (int i = 1; i <= 10; i++)
        {
            solver.Step(input, run.Patch, run.Obstacles, command, run.Report);
            Check.True(!run.Report.Failed && run.Obstacles.ImpulseOn(0) != default, "a solved step with a reaction");
            if (i == 1) first = run.Report.Velocity;
            Check.True(first == run.Report.Velocity, "retry starts with the same drive and wheel state");
            solver.RejectHandoff(input, run.Obstacles, new StepReport(rig));
            Check.True(!run.Report.Failed, "unrelated report cannot undo this step");
            solver.RejectHandoff(input, run.Obstacles, run.Report);
            solver.RejectHandoff(input, run.Obstacles, run.Report);
            Check.True(run.Report.Failed && solver.LastFailure == StepFailure.Handoff && solver.State.FailedInRow == i, "counted exactly once");
            Check.True(run.Report.Velocity == input.Velocity && run.Report.AngularVelocity == input.AngularVelocity, "no host motion changed");
            Check.True(run.Obstacles.ImpulseOn(0) == default && run.Obstacles.AngularImpulseOn(0) == default, "no reaction survives");
            Check.True(Snapshot(solver.State) == before && solver.SpringEnergy() == stored && solver.Drive.Curvature == 0, "wheel, drive and spring state restored");
        }
        solver.Step(input, run.Patch, run.Obstacles, command, run.Report);
        Check.True(!run.Report.Failed && solver.State.FailedInRow == 0, "accepted solve resets failure streak");

        solver.ThrowMidStepForCheck = true;
        solver.Step(input, run.Patch, run.Obstacles, command, run.Report);
        Check.True(run.Report.Failed && solver.LastFailure == StepFailure.Threw, "injected failure after moving obstacle");
        ref var restored = ref run.Obstacles[0];
        Check.True(restored.Position == rock.Position && restored.Orientation == rock.Orientation && restored.BodyOffset == rock.BodyOffset
            && restored.Velocity == rock.Velocity && restored.AngularVelocity == rock.AngularVelocity, "restore moving obstacle after throw");
        Check.True(run.Obstacles.ImpulseOn(0) == default && run.Obstacles.AngularImpulseOn(0) == default, "no impulse after throw");
    }

    /// <summary>
    /// Grip memory goes by place on the shape, not by the order of hits: swapped hits keep their own grip, a contact
    /// that becomes two shares its grip by depth, two that become one hand it all on, and another shape's grip never
    /// passes over. The shape is turned, so the match is in its own axes.
    /// </summary>
    private static void Grip_follows_the_nearest_contact()
    {
        var obstacles = new ObstacleSet();
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.7f);
        obstacles.TryAdd(new ConvexShape { Kind = ShapeKind.Box, HalfSize = Vector3.One, Position = new Vector3(0, 0, 2), Orientation = turn, Id = 7 });
        obstacles.TryAdd(new ConvexShape { Kind = ShapeKind.Box, HalfSize = Vector3.One, Position = new Vector3(0, 0, -2), Orientation = Quaternion.Identity, Id = 8 });
        Vector3 OnFirst(float y) => new Vector3(0, 0, 2) + Vector3.Transform(new Vector3(1, y, 0), turn);
        GripState Held(int id, Vector3 local, float force) => new() { Id = id, LocalPoint = local, Held = new Vector3(0, 0, force), Stiffness = 1000, Used = true };
        WheelHit Hit(Vector3 point, float depth, int obstacle = 0) => new() { Obstacle = obstacle, Point = point, Depth = depth, Normal = Vector3.UnitX };
        Span<int> previousOf = stackalloc int[RoverState.GripSlots], nextOf = stackalloc int[RoverState.GripSlots];
        Span<float> claimed = stackalloc float[RoverState.GripSlots];

        // Two contacts listed in the other order than last time keep their own grip.
        var before = new GripState[RoverState.GripSlots];
        before[0] = Held(7, new Vector3(1, -0.3f, 0), 10);
        before[1] = Held(7, new Vector3(1, 0.3f, 0), 20);
        RoverSolver.MatchGrips(obstacles, [Hit(OnFirst(0.29f), 0.01f), Hit(OnFirst(-0.31f), 0.01f)], before, previousOf, nextOf, claimed);
        Check.True(previousOf[0] == 1 && previousOf[1] == 0, "swapped hits keep their own grip");

        // One contact becomes two: both take it on, shared by depth.
        Array.Clear(before);
        before[0] = Held(7, new Vector3(1, 0, 0), 10);
        RoverSolver.MatchGrips(obstacles, [Hit(OnFirst(-0.2f), 0.01f), Hit(OnFirst(0.2f), 0.03f)], before, previousOf, nextOf, claimed);
        Check.True(previousOf[0] == 0 && previousOf[1] == 0, "a split contact's halves both take it on");
        Check.Below("shares by depth add to one (off by)", MathF.Abs(0.01f / claimed[0] + 0.03f / claimed[0] - 1), 1e-6);

        // Two become one: the nearer is taken on, the other passes to it whole.
        before[1] = Held(7, new Vector3(1, 0.5f, 0), 20);
        before[0] = Held(7, new Vector3(1, -0.5f, 0), 10);
        RoverSolver.MatchGrips(obstacles, [Hit(OnFirst(0.1f), 0.02f)], before, previousOf, nextOf, claimed);
        Check.True(previousOf[0] == 1 && nextOf[0] == 0 && claimed[0] == 0, "merged contacts both pass on");

        // Another shape's grip never passes over, however near.
        Array.Clear(before);
        before[0] = Held(8, new Vector3(1, 0, 0), 10);
        RoverSolver.MatchGrips(obstacles, [Hit(OnFirst(0), 0.02f)], before, previousOf, nextOf, claimed);
        Check.True(previousOf[0] == -1 && nextOf[0] == -1, "no grip from another shape");
    }

    /// <summary>A step given NaN is undone whole: the state after equals the state before, the tread's included.</summary>
    private static void Failed_step_restores_everything()
    {
        var rig = TestRovers.Hauler();
        var solver = new RoverSolver(rig, Soils.Luna);
        var run = new TestRun(solver, Ground.Flat, gravity: MoonG);
        run.Settle(0.01f);
        for (int s = 0; s < 120; s++) run.Step(Drive(throttle: 0.5f));
        var before = Snapshot(solver.State);
        var (position, velocityBefore) = (run.Position, run.Velocity);
        run.Velocity = new Vector3(float.NaN, 0, 0);
        run.Step(Drive(throttle: 0.5f));
        Check.True(run.Report.Failed, "reported as failed");
        Check.True(Snapshot(solver.State) == before, "state unchanged");
        Check.True(solver.State.FailedInRow == 1, "counted");

        // A throw from deep inside the step, after the state has moved: a failed step, undone whole. The test's own
        // host moved by the NaN: put it back.
        (run.Position, run.Velocity) = (position, velocityBefore);
        run.Step(Drive(throttle: 0.5f));
        before = Snapshot(solver.State);
        Vector3 velocity = run.Velocity;
        solver.ThrowMidStepForCheck = true;
        run.Prepare();
        var input = new StepInput { Dt = run.Dt, Velocity = velocity, Orientation = run.Orientation, Acceleration = -MoonG * run.Up, Up = run.Up, Gravity = MoonG };
        solver.Step(input, run.Patch, run.Obstacles, Drive(throttle: 0.5f), run.Report);
        solver.ThrowMidStepForCheck = false;
        Check.True(run.Report.Failed && solver.LastFailure == StepFailure.Threw, "a throw is a failed step");
        Check.True(run.Report.Velocity == velocity, "the body keeps its velocity");
        Check.True(Snapshot(solver.State) == before, "state unchanged after a throw");

        // The ruts too: each step is first thrown, which must press nothing, then done, until one presses new ruts.
        bool kept = true, pressed = false;
        Vector3 centre = run.Position;
        for (int s = 0; s < 60 && !pressed; s++)
        {
            string ruts = Ruts(run, solver, centre);
            solver.ThrowMidStepForCheck = true;
            run.Step(Drive(throttle: 0.5f));
            solver.ThrowMidStepForCheck = false;
            kept &= Ruts(run, solver, centre) == ruts;
            run.Step(Drive(throttle: 0.5f));
            pressed = Ruts(run, solver, centre) != ruts;
        }
        Check.True(kept, "ruts unchanged after a throw");
        Check.True(pressed, "a step that goes through presses new ruts (the check can see them)");
    }

    /// <summary>The rut field's depths on a 5 m square of the ground around <paramref name="centre"/>, every 4 cm.</summary>
    private static string Ruts(TestRun run, RoverSolver solver, Vector3 centre)
    {
        run.Prepare();
        Vector3 offset = centre - run.Position;
        var text = new System.Text.StringBuilder();
        for (float y = -2.5f; y <= 2.5f; y += 0.04f)
        for (float z = -2.5f; z <= 2.5f; z += 0.04f)
            text.Append(BitConverter.SingleToInt32Bits(solver.State.Ruts.Deepest(run.Patch.MapPoint(offset + new Vector3(0, y, z))))).Append(',');
        return text.ToString();
    }

    private static string Snapshot(RoverState s)
    {
        // Check every copied array bit for bit. The failure counter advances and is checked separately.
        static string Bits<T>(T[] values) where T : unmanaged => Convert.ToHexString(MemoryMarshal.AsBytes(values.AsSpan()));
        return Bits(s.Q) + Bits(s.Qd) + Bits(s.Spin) + Bits(s.SpinAngle) + Bits(s.Steer)
            + Bits(s.Shear) + Bits(s.Grip) + Bits(s.BrakeAnchor);
    }

    /// <summary>
    /// The tread's torque across the axle was derived by hand: it must be the work of turning the wheel. With the
    /// pressure on its loading curve the soil is elastic, so the torque about an axis e equals -dU/d(angle) where U is
    /// the work of pressing the wheel in from above at that angle.
    /// </summary>
    private static void Tread_torque_is_the_work_of_turning()
    {
        var ground = new GroundPatch();
        var up = Vector3.UnitX;
        ground.Reset(new Vector3(0, -6, -6), Vector3.UnitZ, Vector3.UnitY, up, 0.5f, 25, 25);
        var heights = ground.Heights;
        for (int r = 0; r < 25; r++)
        for (int c = 0; c < 25; c++)
            heights[c + r * 25] = 0.12f * c * 0.5f + 0.05f * r * 0.5f;   // a slope both ways
        float worst = 0, worstForce = 0;
        foreach (var wheel in new[] { LabWheels.Mesh, LabWheels.Chevron, LabWheels.Scout })
        foreach (var soil in new[] { Soils.Luna, Soils.Earth })
        {
            var table = new PressureTable(wheel, soil);
            float groundAt = 0.12f * 6 + 0.05f * 6;
            Vector3 place = new(0, 0, 0);
            // Tilted and steered: camber 8 degrees, steer 20 degrees.
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 8 * Deg) * Quaternion.CreateFromAxisAngle(up, 20 * Deg);
            float sink = 0.04f * wheel.Radius;
            Vector3 hub = place + (groundAt + wheel.Radius - sink) * up;
            foreach (Vector3 axis in new[] { Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY })
            {
                const float delta = 0.01f;
                Vector3 axle = Vector3.Transform(Vector3.UnitY, turn);
                Probe(wheel, soil, table, ground, hub, axle, out Vector3 torque);
                float uPlus = Work(wheel, soil, table, ground, hub, Vector3.Transform(axle, Quaternion.CreateFromAxisAngle(axis, delta)));
                float uMinus = Work(wheel, soil, table, ground, hub, Vector3.Transform(axle, Quaternion.CreateFromAxisAngle(axis, -delta)));
                float fromWork = -(uPlus - uMinus) / (2 * delta);
                float analytic = Vector3.Dot(torque, axis);
                float scale = MathF.Max(1, torque.Length());
                worst = MathF.Max(worst, MathF.Abs(analytic - fromWork) / scale);
                // The same for moving the hub sideways: how far Bekker's radial pressure is from a potential at all.
                float xPlus = Work(wheel, soil, table, ground, hub + 0.0005f * axis, axle);
                float xMinus = Work(wheel, soil, table, ground, hub - 0.0005f * axis, axle);
                float force = Vector3.Dot(Probe(wheel, soil, table, ground, hub, axle, out _).Force, axis);
                float forceScale = MathF.Max(1, MathF.Abs(force));
                worstForce = MathF.Max(worstForce, MathF.Abs(force + (xPlus - xMinus) / 0.001f) / forceScale);
                Check.Near($"{wheel.Id} on {soil.Id}, torque about {axis}", analytic, fromWork, 0.05f * scale);
            }
        }
        Console.WriteLine($"     torque against the work of turning: worst difference {worst:P2} of the torque; the force against the work " +
            $"of moving: {worstForce:P2} (the radial pressure law is not a potential)");
    }

    private static TreadResult Probe(WheelSpec wheel, SoilDef soil, PressureTable table, GroundPatch ground, Vector3 hub, Vector3 axle,
        out Vector3 torque)
    {
        var state = new ShearState();
        TreadContact.Evaluate(wheel, soil, table, ground, null, hub, axle, default, default, 1.62f, 0, ref state, out var r);
        torque = r.TorqueAtHub;
        return r;
    }

    /// <summary>Work done pressing the wheel straight down along the up axis from clear of the ground to the hub given.</summary>
    private static float Work(WheelSpec wheel, SoilDef soil, PressureTable table, GroundPatch ground, Vector3 hub, Vector3 axle)
    {
        const int steps = 400;
        float from = 0.06f * wheel.Radius + 0.02f;
        double work = 0;
        float ds = from / steps;
        for (int k = 0; k < steps; k++)
        {
            Vector3 at = hub + (from - (k + 0.5f) * ds) * Vector3.UnitX;
            var r = Probe(wheel, soil, table, ground, at, axle, out _);
            work += r.Force.X * ds;   // the soil pushes up while the hub moves down: energy stored
        }
        return (float)work;
    }

    /// <summary>
    /// Nothing driven, a Hauler rolls down into a hollow and up its far side over bumps, a half-buried boulder and the
    /// edge of a floor: kinetic + potential + spring + tread energy never rises above its running minimum by more than
    /// 0.5 % of the drop's potential energy plus 2 J.
    /// </summary>
    private static void Energy_never_rises_on_a_coasting_rover()
    {
        var rig = TestRovers.Hauler();
        var solver = new RoverSolver(rig, Soils.Luna);
        var run = new TestRun(solver, Ground.Hollow(0.6f, 6, 0.04f, 1.7f), gravity: MoonG);
        run.AddShape(new ConvexShape { Kind = ShapeKind.Sphere, HalfSize = new Vector3(0.25f, 0, 0), Orientation = Quaternion.Identity,
            Position = new Vector3(Ground.Hollow(0.6f, 6, 0.04f, 1.7f).Height(4f, 0.5f) + 0.05f, 0.5f, 4f), Grip = 1, Id = 1 });
        run.AddShape(new ConvexShape { Kind = ShapeKind.Box, HalfSize = new Vector3(0.3f, 3, 1.5f), Orientation = Quaternion.Identity,
            Position = new Vector3(Ground.Hollow(0.6f, 6, 0.04f, 1.7f).Height(-4.5f, 0) - 0.25f, 0, -4.5f), Grip = 1, Id = 2 });
        run.Position = new Vector3(0, 0, -7.5f);
        run.Settle(0.02f);
        for (int s = 0; s < 120; s++) run.Step(Drive(brake: 1));
        double drop = 330 * MoonG * 0.6;
        double minimum = double.MaxValue, worstRise = 0;
        float worstAt = 0;
        double first = run.Energy();
        for (int s = 0; s < 60 * 40; s++)
        {
            run.Step(default);
            double e = run.Energy();
            minimum = Math.Min(minimum, e);
            if (e - minimum > worstRise)
            {
                worstRise = e - minimum;
                worstAt = run.Time;
            }
        }
        double tolerance = 0.005 * drop + 2;
        Console.WriteLine($"     coasting Hauler over 40 s: energy {first:F1} -> {run.Energy():F1} J, worst rise {worstRise:F2} J at {worstAt:F1} s " +
            $"(allowed {tolerance:F2}), travelled {run.Position.Z + 7.5f:F2} m");
        Check.True(run.Failures == 0, "no failed steps");
        Check.Below("energy above its running minimum (J)", worstRise, tolerance);
    }

    private static void Same_input_same_bits()
    {
        var a = RunForBits();
        var b = RunForBits();
        Check.True(a == b, "two runs give the same bits");
    }

    private static string RunForBits()
    {
        var solver = new RoverSolver(TestRovers.Hauler(), Soils.Luna);
        var run = new TestRun(solver, Ground.Bumps(0.08f, 2.5f), gravity: MoonG);
        run.AddShape(Boulder(1, new Vector3(0, 0.5f, 3), 0.3f));
        run.Settle(0.01f);
        var bits = new System.Text.StringBuilder();
        for (int s = 0; s < 300; s++)
        {
            run.Step(Drive(throttle: 1, steer: s > 150 ? 0.5f : 0));
            bits.Append(BitConverter.SingleToInt32Bits(run.Report.Velocity.Z)).Append(BitConverter.SingleToInt32Bits(run.Report.AngularVelocity.X));
        }
        return bits.ToString();
    }

    public static ConvexShape Boulder(int id, Vector3 groundPlace, float radius) => new()
    {
        Kind = ShapeKind.Sphere, HalfSize = new Vector3(radius, 0, 0), Orientation = Quaternion.Identity, Position = groundPlace, Grip = 1,
        Id = id,
    };

    private static void Step_allocates_nothing()
    {
        var solver = new RoverSolver(TestRovers.Hauler(), Soils.Luna);
        var run = new TestRun(solver, Ground.Bumps(0.08f, 2.5f), gravity: MoonG);
        run.AddShape(Boulder(1, new Vector3(0, 0.5f, 2), 0.3f));
        run.Settle(0.01f);
        for (int s = 0; s < 60; s++) run.Step(Drive(throttle: 1));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int s = 0; s < 200; s++) run.StepSolverOnly(Drive(throttle: 1));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check.True(allocated == 0, $"0 bytes allocated over 200 steps ({allocated})");
    }

    /// <summary>
    /// Six wheels on corners, 4 substeps, 2 boulders near, driving on luna: target 60 microseconds per step. It reports
    /// the number and fails only at four times the target (best of 6 rounds: the machine is shared). Two hard cases at
    /// 12 pieces have a target of 250: every wheel on its own boulder, and every wheel pressed into one past its rim.
    /// Every case reports its time and contact queries per step (one shape against one tread) and fails only at four
    /// times its target, so a busy machine stays green.
    /// </summary>
    private static void Benchmark()
    {
        var solver = new RoverSolver(TestRovers.Hauler(), Soils.Luna) { ForcedSubsteps = 4 };
        var run = new TestRun(solver, Ground.Bumps(0.03f, 3f), gravity: MoonG);
        // Half-buried boulders in the paths of the right front and left middle wheels, met within each timed round.
        run.AddShape(Boulder(1, new Vector3(0.05f, 1.06f, 1.75f), 0.15f));
        run.AddShape(Boulder(2, new Vector3(0.05f, -1.06f, 0.75f), 0.15f));
        run.Settle(0.01f);
        for (int s = 0; s < 120; s++) run.Step(Drive(brake: 1));
        var saved = new RoverState.Checkpoint(solver.Rig);
        saved.Save(solver.State);
        var (position, velocity, angular, orientation) = (run.Position, run.Velocity, run.AngularVelocity, run.Orientation);
        // Tiered compilation only optimises code that has run for a while: warm up for a second first.
        int onRock = 0;
        var warm = Stopwatch.StartNew();
        while (warm.ElapsedMilliseconds < 1500) Round(50);
        double best = double.MaxValue;
        onRock = 0;
        for (int round = 0; round < 6; round++) best = Math.Min(best, Round(200));

        double Round(int steps)
        {
            saved.Restore(solver.State);
            (run.Position, run.Velocity, run.AngularVelocity, run.Orientation) = (position, velocity, angular, orientation);
            var clock = new Stopwatch();
            for (int s = 0; s < steps; s++)
            {
                run.Prepare();
                clock.Start();
                run.StepSolverOnly(Drive(throttle: 1, speedLimit: 0.5f));
                clock.Stop();
                foreach (var w in run.Report.Wheels) if (w.TouchingRock) onRock++;
            }
            return clock.Elapsed.TotalMilliseconds * 1000 / steps;
        }
        Console.WriteLine($"     six-wheel rover, 4 substeps, 2 boulders: {best:F1} us per step (target 60); wheels on a rock: " +
            $"{onRock / 6.0 / 200:F2} per step on average");
        Check.Below("microseconds per step (four times the target of 60)", best, 4 * 60);

        foreach (bool pressed in new[] { false, true })
        {
            var rig = TestRovers.Hauler();
            var hard = new RoverSolver(rig, Soils.Luna) { ForcedSubsteps = 12 };
            var hardRun = new TestRun(hard, Ground.Flat, gravity: MoonG);
            hardRun.Settle(0.01f);
            for (int w = 0; w < rig.WheelCount; w++)
            {
                // Under each wheel; pressed: risen into the wheel past its rim, as a hard hit leaves it.
                Vector3 hub = rig.Wheels[w].Hub;
                var spec = rig.Wheels[w].Wheel;
                float rise = pressed ? spec.Radius * 0.45f : 0.02f;
                hardRun.AddShape(Boulder(1 + w, new Vector3(-0.15f + rise, hub.Y, hub.Z), 0.15f));
            }
            // Pressed: timed from the hit itself, before the rims have pushed the rover off.
            int steps = pressed ? 5 : 50;
            if (!pressed) for (int s = 0; s < 30; s++) hardRun.Step(Drive(brake: 1));
            var hardSaved = new RoverState.Checkpoint(rig);
            hardSaved.Save(hard.State);
            var pose = (hardRun.Position, hardRun.Velocity, hardRun.AngularVelocity, hardRun.Orientation);
            double hardBest = double.MaxValue;
            long queries = 0;
            for (int round = 0; round < 6; round++)
            {
                hardSaved.Restore(hard.State);
                (hardRun.Position, hardRun.Velocity, hardRun.AngularVelocity, hardRun.Orientation) = pose;
                hard.ContactQueries = 0;
                var clock = new Stopwatch();
                for (int s = 0; s < steps; s++)
                {
                    hardRun.Prepare();
                    clock.Start();
                    hardRun.StepSolverOnly(Drive(throttle: 1, speedLimit: 0.5f));
                    clock.Stop();
                }
                queries = hard.ContactQueries / steps;
                hardBest = Math.Min(hardBest, clock.Elapsed.TotalMilliseconds * 1000 / steps);
            }
            string name = pressed ? "every wheel pressed past its rim into a boulder" : "every wheel on its own boulder";
            Console.WriteLine($"     {name}, 12 pieces: {hardBest:F1} us per step, {queries} contact queries per step, " +
                $"{hardRun.Report.WheelsTouching} wheels down, failures {hardRun.Failures}");
            Check.Below($"{name}: microseconds per step (four times the target of 250)", hardBest, 4 * 250);
        }
    }
}

/// <summary>Terrain as heights over the world's East (Z) and North (Y), metres up (X).</summary>
internal sealed class Ground(Func<float, float, float> height)
{
    public Func<float, float, float> Height { get; } = height;

    public static Ground Flat { get; } = new((_, _) => 0);

    public static Ground Level(float height) => new((_, _) => height);

    public static Ground Slope(float angle) => new((e, _) => MathF.Tan(angle) * e);

    /// <summary>Smooth bumps of the given height and spacing.</summary>
    public static Ground Bumps(float size, float spacing) =>
        new((e, n) => 0.5f * size * (MathF.Sin(2 * MathF.PI * e / spacing) * MathF.Cos(2 * MathF.PI * n / (1.3f * spacing)) + 1));

    /// <summary>A plateau of the given height over a 0.3 m square around one place, with 0.1 m ramps.</summary>
    public static Ground Plateau(float e0, float n0, float rise) => new((e, n) =>
    {
        float de = MathF.Abs(e - e0), dn = MathF.Abs(n - n0);
        float s = MathF.Min(Ramp(de), Ramp(dn));
        return rise * s;
        static float Ramp(float d) => d <= 0.15f ? 1 : d >= 0.25f ? 0 : (0.25f - d) / 0.1f;
    });

    /// <summary>A hollow along East, depth at its middle, half width, with bumps on it.</summary>
    public static Ground Hollow(float depth, float halfWidth, float bump, float bumpSpacing) => new((e, n) =>
    {
        float x = Math.Clamp(e / halfWidth, -1.3f, 1.3f);
        return depth * (x * x - 1) + 0.5f * bump * (MathF.Sin(2 * MathF.PI * e / bumpSpacing + 0.3f * n) + 1);
    });
}

/// <summary>
/// A headless host: keeps the rover's pose in a world frame (+X up, +Y north, +Z east), fills a ground patch and the
/// obstacles relative to the centre of mass each step as the adapter will, steps the solver and then, as the game
/// does, adds gravity and integrates the body.
/// </summary>
internal sealed class TestRun
{
    public RoverSolver Solver { get; private set; }
    public StepReport Report { get; private set; }
    public readonly GroundPatch Patch = new();
    public readonly ObstacleSet Obstacles = new();
    public readonly Ground Terrain;
    public readonly List<ConvexShape> Shapes = [];
    public Vector3 Position, Velocity, AngularVelocity;
    public Quaternion Orientation = Quaternion.Identity;
    public float Gravity, Time, Dt = 1 / 60f;

    /// <summary>The host body's inertia, rover axes, for its gyroscopic step; the solver must have the same.</summary>
    public Matrix4x4 BodyInertia;
    public int Failures;

    /// <summary>Sum of the impulses the rover gave the obstacles, world frame.</summary>
    public Vector3 ImpulseOnShapes;
    public readonly Vector3 Up = Vector3.UnitX;
    private readonly float _spacing;
    private const int Cells = 24;

    public TestRun(RoverSolver solver, Ground ground, float gravity, float spacing = 0.5f)
    {
        Solver = solver;
        Report = new StepReport(solver.Rig);
        Terrain = ground;
        Gravity = gravity;
        _spacing = spacing;
        BodyInertia = solver.Rig.TotalInertia;
    }

    public void AddShape(ConvexShape shape) => Shapes.Add(shape);

    /// <summary>Goes on with <paramref name="next"/>, as the game does when the craft lost parts; pose and velocity stay.</summary>
    public void Swap(RoverSolver next)
    {
        Solver = next;
        Report = new StepReport(next.Rig);
        BodyInertia = next.Rig.TotalInertia;
    }

    public bool AllFinite => float.IsFinite(Position.X + Position.Y + Position.Z + Velocity.X + Velocity.Y + Velocity.Z
        + AngularVelocity.X + AngularVelocity.Y + AngularVelocity.Z);

    /// <summary>Puts the lowest tread <paramref name="gap"/> above the ground under the centre, at rest.</summary>
    public void Settle(float gap, float floorTop = float.NegativeInfinity)
    {
        Velocity = AngularVelocity = default;
        Solver.State.Reset();
        float lowest = float.MaxValue;
        var rig = Solver.Rig;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            Vector3 hub = Vector3.Transform(rig.Wheels[i].Hub, Orientation);
            Vector3 axle = Vector3.Transform(rig.Wheels[i].Axle, Orientation);
            // Lowest point of the tread: the hub less the radius along up with the axle part removed.
            Vector3 down = Vector3.Dot(Up, axle) * axle - Up;
            float reach = down.Length() * rig.Wheels[i].Wheel.Radius + MathF.Abs(Vector3.Dot(Up, axle)) * 0.5f * rig.Wheels[i].Wheel.Width;
            float ground = MathF.Max(floorTop, Terrain.Height(Position.Z + hub.Z, Position.Y + hub.Y));
            lowest = MathF.Min(lowest, hub.X - reach - ground);
        }
        Position.X += gap - lowest;
    }

    /// <summary>Fills the patch and the obstacles relative to the centre of mass, as the adapter does.</summary>
    public void Prepare()
    {
        float half = (Cells - 1) * _spacing / 2;
        float e0 = MathF.Floor((Position.Z - half) / _spacing) * _spacing;
        float n0 = MathF.Floor((Position.Y - half) / _spacing) * _spacing;
        Patch.Reset(new Vector3(-Position.X, n0 - Position.Y, e0 - Position.Z), Vector3.UnitZ, Vector3.UnitY, Up, _spacing, Cells, Cells);
        Patch.MapOrigin = new Vector2(e0, n0);
        var heights = Patch.Heights;
        for (int r = 0; r < Cells; r++)
        for (int c = 0; c < Cells; c++)
            heights[c + r * Cells] = Terrain.Height(e0 + c * _spacing, n0 + r * _spacing);
        Obstacles.Clear();
        foreach (var shape in Shapes)
        {
            var local = shape;
            local.Position -= Position;
            Obstacles.TryAdd(local);
        }
    }

    public void Step(in DriveCommand command)
    {
        Prepare();
        StepSolverOnly(command);
    }

    /// <summary>The solver and the host's integration, after <see cref="Prepare"/>.</summary>
    public void StepSolverOnly(in DriveCommand command)
    {
        var input = new StepInput
        {
            Dt = Dt, Velocity = Velocity, AngularVelocity = AngularVelocity, Orientation = Orientation,
            Acceleration = -Gravity * Up, Up = Up, Gravity = Gravity,
        };
        Solver.Step(input, Patch, Obstacles, command, Report);
        if (Report.Failed) Failures++;
        // Bepu's step for a body without constraints, in its order: velocity callback, position, orientation, then the
        // gyroscopic step at the new orientation.
        Velocity = Report.Velocity + input.Acceleration * Dt;
        AngularVelocity = Report.AngularVelocity + input.AngularAcceleration * Dt;
        Position += Velocity * Dt;
        Orientation = BepuHost.Integrate(Orientation, AngularVelocity, Dt);
        AngularVelocity = BepuHost.GyroscopicStep(Orientation, BodyInertia, AngularVelocity, Dt);
        for (int o = 0; o < Shapes.Count && o < Obstacles.Count; o++)
        {
            ImpulseOnShapes += Obstacles.ImpulseOn(o);
            var shape = Shapes[o];
            if (shape.InverseMass > 0)
            {
                shape.Velocity += Obstacles.ImpulseOn(o) * shape.InverseMass;
                shape.Velocity.X = 0;   // a boulder sliding on the ground: its weight and the ground's push cancel
                shape.Velocity *= MathF.Max(0, 1 - 0.5f * Dt);
                shape.Position += shape.Velocity * Dt;
            }
            Shapes[o] = shape;
        }
        Time += Dt;
    }

    /// <summary>Nose up is positive.</summary>
    public float Pitch => MathF.Asin(Math.Clamp(Vector3.Dot(Vector3.Transform(Vector3.UnitZ, Orientation), Up), -1, 1));

    /// <summary>Right side up is positive.</summary>
    public float Roll => MathF.Asin(Math.Clamp(Vector3.Dot(Vector3.Transform(Vector3.UnitY, Orientation), Up), -1, 1));

    /// <summary>A hub's place in the world.</summary>
    public Vector3 Hub(int wheel) => Position + Vector3.Transform(Solver.Rig.Wheels[wheel].Hub, Orientation);

    public void Momentum(out Vector3 linear, out Vector3 angular)
    {
        Solver.Measure(Velocity, AngularVelocity, Orientation, out linear, out Vector3 aboutCentre, out _, out _);
        angular = aboutCentre + Vector3.Cross(Position, linear);
    }

    /// <summary>Momentum, the angular part about the centre of mass of all parts.</summary>
    public void MomentumAboutCentre(out Vector3 linear, out Vector3 angular)
    {
        Solver.Measure(Velocity, AngularVelocity, Orientation, out linear, out Vector3 aboutReference, out _, out Vector3 centre);
        angular = aboutReference - Vector3.Cross(centre, linear);
    }

    /// <summary>Kinetic + potential + suspension springs and rock contacts + tread deflection on soil (load^2 / 2 k per wheel), J.</summary>
    public double Energy()
    {
        Solver.Measure(Velocity, AngularVelocity, Orientation, out _, out _, out double kinetic, out Vector3 centre);
        double potential = Solver.Rig.TotalMass * Gravity * Vector3.Dot(Up, Position + centre);
        double tread = 0;
        for (int i = 0; i < Solver.Rig.WheelCount; i++)
        {
            var last = Solver.LastTread(i);
            float load = last.Touching ? last.NormalForce : 0;
            tread += load * load / (2 * Solver.Rig.Wheels[i].Wheel.RadialStiffness);
        }
        return kinetic + potential + Solver.SpringEnergy() + tread;
    }
}

/// <summary>
/// Bepu's pose integration with <c>ConserveMomentumWithGyroscopicTorque</c>, transcribed line by line from
/// <c>PoseIntegration</c> in its own row-vector conventions (matrices hold rows; <c>Transform(v, m)</c> is v m), kept
/// apart from the solver's own copy so that each checks the other.
/// </summary>
internal static class BepuHost
{
    public static Quaternion Integrate(Quaternion orientation, Vector3 angularVelocity, float dt)
    {
        float num = angularVelocity.Length();
        if (!(num > 1e-15f)) return orientation;
        float x = num * dt * 0.5f;
        var value = new Quaternion(angularVelocity * (HostPose.Sin(x) / num), HostPose.Cos(x));
        // QuaternionEx.Concatenate(orientation, value): orientation first, then value.
        var a = orientation;
        var b = value;
        var result = new Quaternion(
            a.W * b.X + a.X * b.W + a.Z * b.Y - a.Y * b.Z,
            a.W * b.Y + a.Y * b.W + a.X * b.Z - a.Z * b.X,
            a.W * b.Z + a.Z * b.W + a.Y * b.X - a.X * b.Y,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
        float length = MathF.Sqrt(result.X * result.X + result.Y * result.Y + result.Z * result.Z + result.W * result.W);
        return new Quaternion(result.X / length, result.Y / length, result.Z / length, result.W / length);
    }

    public static Vector3 GyroscopicStep(Quaternion orientation, Matrix4x4 localInertia, Vector3 angularVelocity, float dt)
    {
        Matrix4x4 m = FromQuaternion(orientation);
        Vector3 local = TransformByTransposed(angularVelocity, m);
        Matrix4x4 inertia = localInertia;
        Vector3 momentum = Transform(local, inertia);
        Vector3 v = dt * Vector3.Cross(momentum, local);
        Matrix4x4 skew = Skew(momentum), skew2 = Skew(local);
        Matrix4x4 product = Multiply(skew2, inertia);
        var jacobian = Matrix4x4.Identity;
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
            jacobian[i, j] = inertia[i, j] + (product[i, j] - skew[i, j]) * dt;
        Vector3 step = Transform(v, Invert(jacobian));
        Vector3 result = Transform(local - step, m);
        return float.IsFinite(result.X + result.Y + result.Z) ? result : angularVelocity;
    }

    private static Matrix4x4 FromQuaternion(Quaternion q)
    {
        float x2 = q.X + q.X, y2 = q.Y + q.Y, z2 = q.Z + q.Z;
        return new Matrix4x4(
            1 - y2 * q.Y - z2 * q.Z, x2 * q.Y + z2 * q.W, x2 * q.Z - y2 * q.W, 0,
            x2 * q.Y - z2 * q.W, 1 - x2 * q.X - z2 * q.Z, y2 * q.Z + x2 * q.W, 0,
            x2 * q.Z + y2 * q.W, y2 * q.Z - x2 * q.W, 1 - x2 * q.X - y2 * q.Y, 0,
            0, 0, 0, 1);
    }

    private static Vector3 Transform(Vector3 v, Matrix4x4 m) => new(v.X * m[0, 0] + v.Y * m[1, 0] + v.Z * m[2, 0],
        v.X * m[0, 1] + v.Y * m[1, 1] + v.Z * m[2, 1], v.X * m[0, 2] + v.Y * m[1, 2] + v.Z * m[2, 2]);

    private static Vector3 TransformByTransposed(Vector3 v, Matrix4x4 m) => new(v.X * m[0, 0] + v.Y * m[0, 1] + v.Z * m[0, 2],
        v.X * m[1, 0] + v.Y * m[1, 1] + v.Z * m[1, 2], v.X * m[2, 0] + v.Y * m[2, 1] + v.Z * m[2, 2]);

    private static Matrix4x4 Skew(Vector3 v) => new(0, -v.Z, v.Y, 0, v.Z, 0, -v.X, 0, -v.Y, v.X, 0, 0, 0, 0, 0, 1);

    private static Matrix4x4 Multiply(Matrix4x4 a, Matrix4x4 b)
    {
        var r = Matrix4x4.Identity;
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
            r[i, j] = a[i, 0] * b[0, j] + a[i, 1] * b[1, j] + a[i, 2] * b[2, j];
        return r;
    }

    // Matrix3x3Wide.Invert, as written there.
    private static Matrix4x4 Invert(Matrix4x4 m)
    {
        float a = m[1, 1] * m[2, 2] - m[2, 1] * m[1, 2];
        float b = m[1, 2] * m[2, 0] - m[2, 2] * m[1, 0];
        float c = m[1, 0] * m[2, 1] - m[2, 0] * m[1, 1];
        float inv = 1 / (a * m[0, 0] + b * m[0, 1] + c * m[0, 2]);
        var r = Matrix4x4.Identity;
        r[0, 0] = a * inv; r[1, 0] = b * inv; r[2, 0] = c * inv;
        r[0, 1] = (m[2, 1] * m[0, 2] - m[0, 1] * m[2, 2]) * inv;
        r[1, 1] = (m[2, 2] * m[0, 0] - m[0, 2] * m[2, 0]) * inv;
        r[2, 1] = (m[2, 0] * m[0, 1] - m[0, 0] * m[2, 1]) * inv;
        r[0, 2] = (m[0, 1] * m[1, 2] - m[1, 1] * m[0, 2]) * inv;
        r[1, 2] = (m[0, 2] * m[1, 0] - m[1, 2] * m[0, 0]) * inv;
        r[2, 2] = (m[0, 0] * m[1, 1] - m[1, 0] * m[0, 1]) * inv;
        return r;
    }
}
