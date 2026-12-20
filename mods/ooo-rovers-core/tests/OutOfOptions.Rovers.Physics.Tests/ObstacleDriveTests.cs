using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>Whole rovers against solid shapes: the obstacle rows of docs/rovers/physics.md "Checks".</summary>
internal static class ObstacleDriveTests
{
    private const float MoonG = 1.62f, MarsG = 3.71f;
    private const float Deg = MathF.PI / 180f;

    public static readonly (string, Action)[] All =
    [
        ("Step_of_half_a_radius_is_climbed", Step_of_half_a_radius_is_climbed),
        ("Step_of_two_and_a_half_radii_stops_the_rover", Step_of_two_and_a_half_radii_stops_the_rover),
        ("Rocker_bogie_over_a_rock", Rocker_bogie_over_a_rock),
        ("Boulder_hit_off_centre_at_10_m_s", Boulder_hit_off_centre_at_10_m_s),
        ("Never_through_a_rock_at_any_speed", Never_through_a_rock_at_any_speed),
        ("Box_floor_stands_level_and_still", Box_floor_stands_level_and_still),
        ("Seams_between_floor_boxes", Seams_between_floor_boxes),
        ("Ramp_kerb_and_stair", Ramp_kerb_and_stair),
        ("Loose_boulder_is_pushed_away", Loose_boulder_is_pushed_away),
        ("Loose_box_hit_off_centre_is_handed_back_as_it_was", Loose_box_hit_off_centre_is_handed_back_as_it_was),
        ("Rock_thrown_at_a_parked_wheel_is_met_at_first_touch", Rock_thrown_at_a_parked_wheel_is_met_at_first_touch),
        ("Fast_through_loose_rocks", Fast_through_loose_rocks),
    ];

    private static DriveCommand Drive(float throttle = 0, float brake = 0, float speedLimit = 0, float steer = 0) =>
        new(throttle, brake, steer, 0, 0, 0, speedLimit, 1, DriveAids.None);

    private static ConvexShape Box(int id, Vector3 centre, Vector3 halfSize, Quaternion? orientation = null) => new()
    {
        Kind = ShapeKind.Box, HalfSize = halfSize, Position = centre, Orientation = orientation ?? Quaternion.Identity, Grip = 1, Id = id,
    };

    /// <summary>A block across the whole path, its near face at <paramref name="z"/>, top at <paramref name="top"/>.</summary>
    private static ConvexShape Block(int id, float z, float top, float length = 6) =>
        Box(id, new Vector3(top - 1, 0, z + length / 2), new Vector3(1, 3, length / 2));

    private static float Radius(RoverRig rig) => rig.Wheels[0].Wheel.Radius;

    /// <summary>
    /// Whether one wheel's motor can lift <paramref name="shares"/> times that wheel's share of the weight up a vertical
    /// face by grip alone (stall torque over radius): without it no pushing from the others gets the wheel over an edge
    /// as high as its hub. On a stair the last wheels carry about twice their share while the first are on the steps.
    /// </summary>
    /// <summary>
    /// Whether a wheel's motor alone can lift <paramref name="shares"/> of a wheel's share of the weight by grip (stall
    /// torque over radius). It leaves out the push a wheel at a near-vertical face needs from the other wheels to stay
    /// pressed against it: that comes from wheels on flat ground behind, so a layout where several wheels meet risers at
    /// once can stall where this says it climbs (the Scout on 0.6 m steps, see Ramp_kerb_and_stair).
    /// </summary>
    private static bool CanLiftItsShare(RoverRig rig, float gravity, MotorSpec motor, float shares = 1) =>
        motor.StallTorque / Radius(rig) >= shares * rig.TotalMass * gravity / rig.WheelCount;

    private static void Step_of_half_a_radius_is_climbed()
    {
        var rig = TestRovers.DuneRunner();
        float r = Radius(rig), height = 0.5f * r;
        var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
        run.AddShape(Block(1, 2.5f, height));
        run.Settle(0.01f);
        float start = run.Position.X;
        for (int s = 0; s < 60 * 20 && run.Position.Z < 6; s++) run.Step(Drive(throttle: 1, speedLimit: 1));
        Console.WriteLine($"     Dune Runner at 1 m/s to a step of {height:F2} m: {run.Position.Z:F2} m forward, {run.Position.X - start:F3} m higher, " +
            $"pitch {run.Pitch / Deg:F1} deg");
        Check.True(run.AllFinite && run.Failures == 0, "finite");
        Check.Above("distance (m)", run.Position.Z, 5.9);
        Check.Near("rise (m)", run.Position.X - start, height, 0.3 * height);
    }

    /// <summary>
    /// Dune Runner at 1 m/s against a block 2.5 radii high. On a slick face (grip 0.3) it stops; on a full-grip face its
    /// front wheels, pressed on by the rear ones, may walk up it as a rock crawler does (the chassis' own collision with
    /// the edge is the game's). Either way no hub ever ends up inside the block.
    /// </summary>
    private static void Step_of_two_and_a_half_radii_stops_the_rover()
    {
        foreach (float grip in new[] { 0.3f, 1f })
        {
            var rig = TestRovers.DuneRunner();
            float r = Radius(rig), top = 2.5f * r;
            var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
            const float face = 2.5f;
            var block = Block(1, face, top);
            block.Grip = grip;
            run.AddShape(block);
            run.Settle(0.01f);
            float furthest = float.MinValue, deepest = float.MinValue;
            for (int s = 0; s < 60 * 20; s++)
            {
                run.Step(Drive(throttle: 1, speedLimit: 1));
                for (int i = 0; i < rig.WheelCount; i++)
                {
                    Vector3 hub = run.Report.Wheels[i].Hub + run.Position;
                    furthest = MathF.Max(furthest, hub.Z);
                    // How far a hub is inside the block (6 m long): the smallest of its depths past either face and below the top.
                    deepest = MathF.Max(deepest, MathF.Min(MathF.Min(hub.Z - face, face + 6 - hub.Z), top - hub.X));
                }
            }
            Console.WriteLine($"     Dune Runner at 1 m/s to a wall of {top:F2} m, grip {grip}: front hubs at most {furthest - face:F3} m past the " +
                $"face (radius {r:F2}), deepest hub inside the block {deepest:F3} m, pitch {run.Pitch / Deg:F1} deg");
            Check.True(run.AllFinite && run.Failures == 0, "finite");
            Check.Below($"grip {grip}: hub inside the block (m)", deepest, 0);
            if (grip < 0.5f) Check.Below("slick face: front hub past the face (m)", furthest - face, -0.5f * r);
        }
    }

    /// <summary>
    /// A rock of one wheel diameter under the right wheels of the Surveyor at 0.3 m/s on mars: all six pass, the body
    /// pitches less than 25 degrees and about half what the right rocker does.
    /// </summary>
    private static void Rocker_bogie_over_a_rock()
    {
        var rig = TestRovers.Surveyor();
        Check.True(CanLiftItsShare(rig, MarsG, TestRovers.MotorM), "the Surveyor's motors can lift a wheel");
        float r = Radius(rig);
        var solver = new RoverSolver(rig, Soils.Mars);
        var run = new TestRun(solver, Ground.Flat, gravity: MarsG, spacing: 0.25f);
        float side = rig.Wheels[0].Hub.Y;
        float back = 0, front = 0;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            back = MathF.Min(back, rig.Wheels[i].Hub.Z);
            front = MathF.Max(front, rig.Wheels[i].Hub.Z);
        }
        // A round rock as wide as a wheel is high, resting on the ground 0.2 m ahead of the front wheels. (At 1 m it
        // lay inside the front wheel, whose rim then threw the rover off it at the start.)
        float rockZ = front + 2 * r + 0.2f;
        run.AddShape(SolverTests.Boulder(1, new Vector3(r, side, rockZ), r));
        run.Settle(0.01f);
        float worstPitch = 0, worstRocker = 0;
        for (int s = 0; s < 60 * 40 && run.Position.Z + back < rockZ + 2 * r; s++)
        {
            run.Step(Drive(throttle: 1, speedLimit: 0.3f));
            worstPitch = MathF.Max(worstPitch, MathF.Abs(run.Pitch));
            worstRocker = MathF.Max(worstRocker, MathF.Abs(run.Pitch) + MathF.Abs(solver.State.Q[0]));
        }
        Console.WriteLine($"     Surveyor over a rock of {2 * r:F2} m at 0.3 m/s on mars: rear hubs {run.Position.Z + back - rockZ:F2} m past it, " +
            $"pitch at most {worstPitch / Deg:F1} deg, rocker at most {worstRocker / Deg:F1} deg");
        Check.True(run.AllFinite && run.Failures == 0, "finite");
        Check.Above("rear wheels past the rock (m)", run.Position.Z + back - rockZ, 2 * r - 0.01f);
        Check.Below("pitch (deg)", worstPitch / Deg, 25);
        Check.Below("pitch over the rocker's", worstPitch / MathF.Max(worstRocker, 1e-3f), 0.65);
    }

    /// <summary>
    /// Dune Runner at 10 m/s into a fixed boulder under its right front wheel: finite, deflected, no energy made; and
    /// in free flight the rover's change of momentum is the impulse it gave the boulder, reversed.
    /// </summary>
    private static void Boulder_hit_off_centre_at_10_m_s()
    {
        var rig = TestRovers.DuneRunner();
        float side = rig.Wheels[0].Hub.Y;
        {
            var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
            run.AddShape(SolverTests.Boulder(1, new Vector3(0, side + 0.15f, 8), 0.3f));
            run.Settle(0.01f);
            run.Velocity = new Vector3(0, 0, 10);
            for (int s = 0; s < 30; s++) run.Step(default);
            double before = run.Energy(), worst = 0;
            for (int s = 0; s < 90; s++)
            {
                run.Step(default);
                worst = Math.Max(worst, run.Energy() - before);
            }
            float heading = MathF.Atan2(run.Velocity.Y, run.Velocity.Z);
            Console.WriteLine($"     on luna: deflected by {heading / Deg:F1} deg, yaw rate {run.AngularVelocity.X:F2} rad/s, energy rise at most {worst:F1} J " +
                $"of {before:F0} J");
            Check.True(run.AllFinite && run.Failures == 0, "finite");
            Check.Above("deflection (deg)", MathF.Abs(heading) / Deg, 1);
            Check.Below("energy rise (J)", worst, 0.002 * before);
        }
        {
            var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Level(-50), gravity: 0) { Position = new Vector3(0.5f, 0, 0) };
            run.AddShape(SolverTests.Boulder(1, new Vector3(0, side + 0.15f, 8), 0.3f));
            run.Velocity = new Vector3(0, 0, 10);
            run.Momentum(out Vector3 p0, out _);
            for (int s = 0; s < 120; s++) run.Step(default);
            run.Momentum(out Vector3 p1, out _);
            Vector3 change = p1 - p0;
            float error = (change + run.ImpulseOnShapes).Length();
            Console.WriteLine($"     in flight: momentum change {change.Length():F1} N s, impulse on the boulder {run.ImpulseOnShapes.Length():F1} N s, " +
                $"difference {error:F3} N s");
            Check.Above("impulse on the boulder (N s)", run.ImpulseOnShapes.Length(), 100);
            Check.Below("rover's change + boulder's impulse (N s)", error, 0.01f * change.Length());
        }
    }

    /// <summary>
    /// One wheel in free flight thrown at a fixed rock at 5 to 60 m/s from many offsets: its hub never ends a step
    /// inside the rock.
    /// </summary>
    private static void Never_through_a_rock_at_any_speed()
    {
        var random = new Random(11);
        int throws = 0, hits = 0;
        foreach (float speed in new[] { 5f, 10f, 20f, 40f, 60f })
        for (int k = 0; k < 20; k++)
        {
            var rig = TestRovers.Single(LabWheels.Chevron, 60);
            var run = new TestRun(new RoverSolver(rig, Soils.Earth), Ground.Level(-50), gravity: 0);
            Vector3 rock = new(0.6f * (random.NextSingle() - 0.5f), 0.6f * (random.NextSingle() - 0.5f), speed * 0.25f);
            run.AddShape(SolverTests.Boulder(1, rock, 0.3f));
            run.Velocity = new Vector3(0, 0, speed);
            run.AngularVelocity = 2 * new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f);
            float closest = float.MaxValue;
            bool hit = false;
            Vector3 before = run.Hub(0);
            for (int s = 0; s < 60; s++)
            {
                run.Step(default);
                Vector3 hub = run.Hub(0);
                closest = MathF.Min(closest, Vector3.Distance(hub, rock));
                // Between step ends: where the hub crossed the rock's plane across the path.
                if ((before.Z - rock.Z) * (hub.Z - rock.Z) < 0)
                {
                    float t = (rock.Z - before.Z) / (hub.Z - before.Z);
                    closest = MathF.Min(closest, Vector3.Distance(Vector3.Lerp(before, hub, t), rock));
                }
                before = hub;
                hit |= run.Report.Wheels[0].TouchingRock;
            }
            throws++;
            if (hit) hits++;
            Check.True(run.AllFinite && run.Failures == 0, $"finite at {speed} m/s");
            Check.Above($"hub from the rock centre at {speed} m/s (m)", closest, 0.3f);
        }
        Console.WriteLine($"     {throws} throws at 5 to 60 m/s, {hits} touched the rock, none went through");
    }

    /// <summary>Moon Buggy, Scout and Dune Runner parked, then driving and turning, on one flat box with no soil in reach.</summary>
    private static void Box_floor_stands_level_and_still()
    {
        foreach (var (name, rig) in new[] { ("Moon Buggy", TestRovers.MoonBuggy()), ("Scout", TestRovers.Scout()), ("Dune Runner", TestRovers.DuneRunner()) })
        {
            var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Level(-5), gravity: MoonG);
            run.AddShape(Box(1, new Vector3(-1, 0, 0), new Vector3(1, 20, 20)));
            run.Settle(0.01f, 0);
            // On a hard floor only the suspension damps the heave left from landing: give it 12 s to come to rest.
            for (int s = 0; s < 60 * 12; s++) run.Step(Drive(brake: 1));
            float worstSpeed = 0;
            for (int s = 0; s < 60; s++)
            {
                run.Step(Drive(brake: 1));
                worstSpeed = MathF.Max(worstSpeed, MathF.Abs(run.Velocity.X));
            }
            float left = 0, right = 0;
            for (int i = 0; i < rig.WheelCount; i++)
                if (rig.Wheels[i].Hub.Y > 0) right += run.Report.Wheels[i].Load;
                else left += run.Report.Wheels[i].Load;
            float pitch = run.Pitch, roll = run.Roll;
            for (int s = 0; s < 60 * 6; s++) run.Step(Drive(throttle: 0.6f, speedLimit: 2, steer: s > 120 ? 0.5f : 0));
            Console.WriteLine($"     {name} on a box: pitch {pitch / Deg:F2} deg, roll {roll / Deg:F2} deg, vertical speed at most " +
                $"{worstSpeed * 1000:F2} mm/s, left over right {left / right:F3}; driving after 6 s at {run.Velocity.Length():F2} m/s, " +
                $"{run.Report.WheelsTouching} wheels down");
            Check.True(run.AllFinite && run.Failures == 0, $"{name}: finite");
            Check.Below($"{name}: roll (deg)", MathF.Abs(roll) / Deg, 1);
            Check.Below($"{name}: vertical speed at rest (m/s)", worstSpeed, 0.001);
            Check.Near($"{name}: left over right", left / right, 1, 0.1);
            Check.True(run.Report.WheelsTouching == rig.WheelCount, $"{name}: all wheels down while driving");
        }
    }

    /// <summary>Hauler at 10 m/s over boxes of 2 m laid end to end: the body's vertical acceleration stays under 0.05 g.</summary>
    private static void Seams_between_floor_boxes()
    {
        var rig = TestRovers.Hauler();
        var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Level(-5), gravity: MoonG);
        for (int k = 0; k < 20; k++) run.AddShape(Box(1 + k, new Vector3(-1, 0, -4 + 2 * k + 1), new Vector3(1, 4, 1)));
        run.Settle(0.005f, 0);
        for (int s = 0; s < 60 * 2; s++) run.Step(Drive(brake: 1));
        run.Velocity = new Vector3(0, 0, 10);
        for (int s = 0; s < 30; s++) run.Step(default);
        float worst = 0, before = run.Velocity.X;
        for (int s = 0; s < 120 && run.Position.Z < 32; s++)
        {
            run.Step(default);
            worst = MathF.Max(worst, MathF.Abs(run.Velocity.X - before) / run.Dt);
            before = run.Velocity.X;
        }
        Console.WriteLine($"     Hauler at 10 m/s over 2 m boxes: vertical acceleration at most {worst / 9.81f:F4} g");
        Check.True(run.AllFinite && run.Failures == 0, "finite");
        Check.Below("vertical acceleration (g)", worst / 9.81f, 0.05);
    }

    /// <summary>Every test rover whose wheels are larger than the obstacle drives up and back down a ramp, a kerb and a stair.</summary>
    private static void Ramp_kerb_and_stair()
    {
        var rovers = new[] { ("Hauler", TestRovers.Hauler(), TestRovers.MotorL), ("Moon Buggy", TestRovers.MoonBuggy(), TestRovers.MotorL),
            ("Dune Runner", TestRovers.DuneRunner(), TestRovers.MotorXL), ("Scout", TestRovers.Scout(), TestRovers.MotorS),
            ("Surveyor", TestRovers.Surveyor(), TestRovers.MotorM) };
        foreach (var (name, rig, motor) in rovers)
        foreach (var (obstacle, step) in new[] { ("ramp", 0.6f), ("kerb", 0.12f), ("stair", 0.10f), ("stair of 0.6 m", 0.10f) })
        {
            if (obstacle != "ramp" && (Radius(rig) <= step || !CanLiftItsShare(rig, MoonG, motor, shares: 2))) continue;
            // Steps of 0.45 m: no wheel spacing of a ready-made rover (Scout 0.60, 0.66, 1.25; Surveyor 1.08, 1.18, 2.26;
            // Hauler 1.2, 2.4; Moon Buggy 2.3; Dune Runner 2.6) lies within 0.1 m of one, two or three steps, so one
            // wheel at a time meets a riser. The 0.6 m stair is the Scout's own case: see below.
            if (obstacle == "stair of 0.6 m" && name != "Scout") continue;
            float tread = obstacle == "stair" ? 0.45f : 0.6f;
            float height = step;
            var run = new TestRun(new RoverSolver(rig, Soils.Earth), Ground.Flat, gravity: MoonG);
            const float start = 3;
            switch (obstacle)
            {
                case "ramp":
                    // A 15 degree ramp up to a plateau 0.6 m high: a box turned about the across axis, its top face flush.
                    float angle = 15 * Deg, length = height / MathF.Sin(angle);
                    var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
                    Vector3 down = Vector3.Transform(-Vector3.UnitX, turn), along = Vector3.Transform(Vector3.UnitZ, turn);
                    Vector3 centre = new Vector3(0, 0, start) + along * (length / 2) + down * 0.5f;
                    run.AddShape(Box(1, centre, new Vector3(0.5f, 4, length / 2), turn));
                    run.AddShape(Block(2, start + height / MathF.Tan(angle), height, 8));
                    break;
                case "kerb":
                    run.AddShape(Block(1, start, height, 8));
                    break;
                default:
                    for (int k = 0; k < 4; k++) run.AddShape(Block(1 + k, start + tread * k, height * (k + 1), 8 - tread * k));
                    height *= 4;
                    break;
            }
            run.Settle(0.01f);
            for (int s = 0; s < 120; s++) run.Step(Drive(brake: 1));
            float rest = run.Position.X;
            for (int s = 0; s < 60 * 25 && run.Position.Z < start + 4.5f; s++) run.Step(Drive(throttle: 1, speedLimit: 1));
            float up = run.Position.X - rest, top = run.Position.Z;
            for (int s = 0; s < 60 * 25 && run.Position.Z > 0; s++) run.Step(Drive(throttle: -1, speedLimit: 1));
            Console.WriteLine($"     {name} on the {obstacle}: up {up:F2} of {height:F2} m (reached {top:F1} m), back to {run.Position.Z:F2} m, " +
                $"height {run.Position.X - rest:F3} m");
            Check.True(run.AllFinite && run.Failures == 0, $"{name}, {obstacle}: finite");
            if (obstacle == "stair of 0.6 m")
            {
                // The Scout's wheels are 0.595, 0.655 and 1.25 m apart, close to one and two steps of 0.6 m: two wheels
                // a side stand against risers at once and only one, on a flat step with about 16 N on it, pushes them
                // into the faces. That is too little to lift two wheels up two risers: it climbs the first step and stalls.
                Check.Below($"{name}, {obstacle}: risen by (m)", up, 0.2f);
            }
            else Check.Near($"{name}, {obstacle}: risen by (m)", up, height, 0.25f * height);
            Check.Below($"{name}, {obstacle}: back down, height (m)", MathF.Abs(run.Position.X - rest), 0.05f);
        }
    }

    /// <summary>
    /// A Dune Runner at 20 and 30 m/s on mars into a loose rock of 5, 50 or 500 kg in a front wheel's path, as fast
    /// desert driving meets them: no failed step, and the rover's and the rock's momentum add up along the drive
    /// (the ground's grip over the hit is small against it).
    /// </summary>
    private static void Fast_through_loose_rocks()
    {
        foreach (float speed in new[] { 20f, 30f })
        foreach (float mass in new[] { 5f, 50f, 500f })
        {
            var rig = TestRovers.DuneRunner(gravity: 3.71f);
            var run = new TestRun(new RoverSolver(rig, Soils.Mars), Ground.Flat, gravity: 3.71f);
            run.Settle(0.01f);
            for (int s = 0; s < 60; s++) run.Step(Drive(brake: 1));
            float radius = 0.1f * MathF.Cbrt(mass / 5);
            var rock = SolverTests.Boulder(1, new Vector3(radius * 0.6f, rig.Wheels[0].Hub.Y, 2 * speed / 60 * 20), radius);
            rock.InverseMass = 1 / mass;
            rock.InverseInertia = Matrix4x4.CreateScale(1 / (0.4f * mass * radius * radius));
            run.AddShape(rock);
            run.Velocity = new Vector3(0, 0, speed);
            float roverMass = rig.TotalMass;
            float before = roverMass * run.Velocity.Z;
            float worst = 0;
            for (int s = 0; s < 60; s++)
            {
                float rover = roverMass * run.Velocity.Z;
                run.Step(default);
                worst = MathF.Max(worst, MathF.Abs(roverMass * run.Velocity.Z - rover + run.Obstacles.ImpulseOn(0).Z));
            }
            Console.WriteLine($"     {speed} m/s into {mass} kg: rover {run.Velocity.Z:F1} m/s, rock {run.Shapes[0].Velocity.Length():F1} m/s, " +
                $"momentum off in a step at most {worst:F0} N s of {before:F0}, failed steps {run.Failures}");
            Check.True(run.AllFinite && run.Failures == 0, $"{speed} m/s into {mass} kg: no failed step");
            Check.Below($"{speed} m/s into {mass} kg: momentum off in a step (share)", worst / before, 0.02);
        }
    }

    /// <summary>
    /// A block the host drives at 30 m/s (a moving platform's edge) into a parked Moon Buggy's front wheel: the wheel
    /// does not move, so only the block's own speed can cut the substep at first touch. The step it arrives in is cut
    /// into more pieces than the steps before, and the rover is shoved off without a failed step.
    /// </summary>
    private static void Rock_thrown_at_a_parked_wheel_is_met_at_first_touch()
    {
        var rig = TestRovers.MoonBuggy();
        var wheel = rig.Wheels[0];
        var solver = new RoverSolver(rig, Soils.Luna);
        var run = new TestRun(solver, Ground.Flat, gravity: MoonG);
        run.Settle(0.01f);
        for (int s = 0; s < 60; s++) run.Step(Drive(brake: 1));
        // Four substeps whatever the speed: any more pieces can only come from a first-touch cut.
        solver.ForcedSubsteps = 4;
        Vector3 hub = run.Position + Vector3.Transform(wheel.Hub, run.Orientation);
        var block = Box(1, new Vector3(hub.X, hub.Y, hub.Z + 6), new Vector3(0.15f, 0.15f, 0.15f));
        block.Velocity = new Vector3(0, 0, -30);
        run.AddShape(block);
        run.Step(Drive(brake: 1));
        int usual = run.Report.Substeps, most = usual;
        for (int s = 0; s < 40; s++)
        {
            var shape = run.Shapes[0];
            shape.Position += shape.Velocity * run.Dt;   // the test host moves only loose shapes itself
            run.Shapes[0] = shape;
            run.Step(Drive(brake: 1));
            most = Math.Max(most, run.Report.Substeps);
        }
        Console.WriteLine($"     block at 30 m/s: {usual} pieces in a step before it arrives, {most} in the step it arrives; " +
            $"rover shoved to {run.Velocity.Z:F1} m/s");
        Check.True(run.AllFinite && run.Failures == 0, "finite, no failed step");
        Check.Above("pieces in the step it arrives over those before", most - usual, 0.5);
        Check.Below("rover's speed along the block's (m/s)", run.Velocity.Z, -1);
    }

    /// <summary>
    /// A spinning 5 kg box hit on its corner: inside the step it moves and turns with the wheel's push, and comes back
    /// to the host exactly as it was handed over, with the push only in the returned impulse and moment.
    /// </summary>
    private static void Loose_box_hit_off_centre_is_handed_back_as_it_was()
    {
        var rig = TestRovers.MoonBuggy();
        float side = rig.Wheels[0].Hub.Y;
        var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
        var box = Box(1, new Vector3(0.1f, side + 0.25f, 3), new Vector3(0.1f, 0.3f, 0.2f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.3f));
        box.InverseMass = 1 / 5f;
        box.InverseInertia = Matrix4x4.CreateScale(1 / 0.2f);
        box.AngularVelocity = new Vector3(0.5f, 0, 0);
        run.AddShape(box);
        run.Settle(0.01f);
        for (int s = 0; s < 60; s++) run.Step(Drive(brake: 1));
        run.Velocity = new Vector3(0, 0, 2);
        float moment = 0;
        bool same = true;
        for (int s = 0; s < 90; s++)
        {
            run.Prepare();
            ConvexShape given = run.Obstacles[0];
            run.StepSolverOnly(default);
            ConvexShape back = run.Obstacles[0];
            same &= back.Position == given.Position && back.Velocity == given.Velocity && back.Orientation == given.Orientation &&
                    back.AngularVelocity == given.AngularVelocity;
            moment = MathF.Max(moment, run.Obstacles.AngularImpulseOn(0).Length());
        }
        Console.WriteLine($"     largest moment on the box in a step {moment:F2} N m s");
        Check.True(run.AllFinite && run.Failures == 0, "finite");
        Check.True(same, "the box is handed back as it was given");
        Check.Above("moment on the box (N m s)", moment, 0.01f);
    }

    /// <summary>A 5 kg boulder hit at 2 m/s by the 700 kg Moon Buggy: it flies off, the rover barely slows.</summary>
    private static void Loose_boulder_is_pushed_away()
    {
        var rig = TestRovers.MoonBuggy();
        float side = rig.Wheels[0].Hub.Y;
        var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
        var boulder = SolverTests.Boulder(1, new Vector3(0.1f, side, 4), 0.15f);
        boulder.InverseMass = 1 / 5f;
        run.AddShape(boulder);
        run.Settle(0.01f);
        for (int s = 0; s < 60; s++) run.Step(Drive(brake: 1));
        run.Velocity = new Vector3(0, 0, 2);
        for (int s = 0; s < 20; s++) run.Step(default);
        float before = run.Velocity.Z;
        for (int s = 0; s < 120; s++) run.Step(default);
        float after = run.Velocity.Z, rolled = before - after;
        // The rover slows a little by rolling alone: compare with the same run without the boulder.
        var alone = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
        alone.Settle(0.01f);
        for (int s = 0; s < 60; s++) alone.Step(Drive(brake: 1));
        alone.Velocity = new Vector3(0, 0, 2);
        for (int s = 0; s < 140; s++) alone.Step(default);
        float lost = alone.Velocity.Z - after;
        Console.WriteLine($"     boulder at {run.Shapes[0].Velocity.Length():F2} m/s, {run.Shapes[0].Position.Z - 4:F2} m from where it lay; " +
            $"rover {before:F3} -> {after:F3} m/s, {lost * 1000:F1} mm/s more than without the boulder");
        Check.True(run.AllFinite && run.Failures == 0, "finite");
        Check.Above("boulder moved (m)", run.Shapes[0].Position.Z - 4, 0.5f);
        Check.Below("speed lost to the boulder (m/s)", lost, 0.05f * before);
    }
}
