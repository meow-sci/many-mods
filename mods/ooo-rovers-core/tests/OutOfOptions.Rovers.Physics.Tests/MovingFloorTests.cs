using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>
/// Rovers on the inside of a turning drum, 224 m in radius at 2 rpm, whose floor is 144 flat boxes of one free body
/// (docs/rovers/physics.md, "Floors that move"). Nothing pulls: the floor alone carries the rover round.
/// </summary>
internal static class MovingFloorTests
{
    private const float Deg = MathF.PI / 180f;

    public static readonly (string, Action)[] All =
    [
        ("Drum_floor_carries_a_standing_rover", Drum_floor_carries_a_standing_rover),
        ("Drum_floor_drive_along_the_axis_and_brake", Drum_floor_drive_along_the_axis_and_brake),
        ("Drum_floor_drive_with_and_against_the_spin", Drum_floor_drive_with_and_against_the_spin),
        ("Drum_floor_uneven_steps", Drum_floor_uneven_steps),
        ("Drum_floor_takes_the_reaction", Drum_floor_takes_the_reaction),
        ("Drum_floor_turn", Drum_floor_turn),
        ("Drum_floor_landing", Drum_floor_landing),
    ];

    private static (string Name, Design Design, float Speed)[] Rovers() =>
    [
        ("Scout", ReadyMade.Scout(), 1), ("Surveyor", ReadyMade.Surveyor(), 1.5f),
        ("Moon Buggy empty", WithoutKittens(ReadyMade.MoonBuggy()), 5), ("Moon Buggy with two", ReadyMade.MoonBuggy(), 5),
    ];

    // The lab's Moon Buggy carries two kittens as boxes (ReadyMade.MoonBuggy): the same craft with their mass taken out.
    private static Design WithoutKittens(Design d)
    {
        const float kitten = ReadyMade.KittenMass;
        Vector3[] seats = [new(0.45f, 0.46f, -0.08f), new(0.45f, -0.46f, -0.08f)];
        float mass = d.Mass - 2 * kitten;
        Vector3 com = d.CentreOfMass * d.Mass;
        foreach (Vector3 p in seats) com -= kitten * p;
        com /= mass;
        Matrix4x4 i = d.Inertia + Point(d.Mass, d.CentreOfMass) - Point(mass, com);
        foreach (Vector3 p in seats) i -= Point(kitten, p) + Box(kitten, new(0.9f, 0.4f, 0.35f));
        i.M44 = 1;
        return d with { Mass = mass, CentreOfMass = com, Inertia = i };
    }

    private static Matrix4x4 Point(float m, Vector3 r) => new(
        m * (r.Y * r.Y + r.Z * r.Z), -m * r.X * r.Y, -m * r.X * r.Z, 0, -m * r.X * r.Y, m * (r.X * r.X + r.Z * r.Z), -m * r.Y * r.Z, 0,
        -m * r.X * r.Z, -m * r.Y * r.Z, m * (r.X * r.X + r.Y * r.Y), 0, 0, 0, 0, 0);

    private static Matrix4x4 Box(float m, Vector3 s) => new(
        m / 12 * (s.Y * s.Y + s.Z * s.Z), 0, 0, 0, 0, m / 12 * (s.X * s.X + s.Z * s.Z), 0, 0, 0, 0, m / 12 * (s.X * s.X + s.Y * s.Y), 0, 0, 0, 0, 0);

    private static readonly DriveCommand Brake = new(0, 1, 0, 0, 0, 0, 0, 1, DriveAids.All);

    private static DriveCommand At(float speed, float steer = 0) => new(0, 0, steer, 0, 0, 0, 0, 1, DriveAids.All, speed);

    private static DrumRun Standing(Design design, float along, int seconds = 10)
    {
        var run = new DrumRun(design);
        run.Place(along, 0.01f);
        for (int s = 0; s < 60 * seconds; s++) run.Step(Brake);
        return run;
    }

    /// <summary>The same rover at rest on a level floor under the drum's own pull: height of its centre and hubs over the floor.</summary>
    private static (float Centre, float Hub) OnThePlanet(Design design, float gravity)
    {
        TestRun run = StandingOnThePlanet(design, gravity);
        var rig = run.Solver.Rig;
        float hub = 0;
        for (int i = 0; i < rig.WheelCount; i++) hub += run.Report.Wheels[i].Hub.X / rig.WheelCount;
        return (run.Position.X, run.Position.X + hub);
    }

    private static TestRun StandingOnThePlanet(Design design, float gravity)
    {
        var rig = design.Build(DrumRun.SpringGravity, []);
        var run = new TestRun(new RoverSolver(rig, Soils.Earth), Ground.Level(-50), gravity);
        run.AddShape(new ConvexShape { Kind = ShapeKind.Box, HalfSize = new(1, 20, 20), Position = new(-1, 0, 0), Orientation = Quaternion.Identity, Grip = 1, Id = 1 });
        run.Settle(0.01f, 0);
        for (int s = 0; s < 600; s++) run.Step(Brake);
        return run;
    }

    private static void Drum_floor_carries_a_standing_rover()
    {
        foreach (var (name, design, _) in Rovers())
        {
            foreach (float along in new[] { 0f, MathF.PI / 2 })
            {
                var run = Standing(design, along);
                float worstSpeed = 0, worstEnergy = 0, last = 0, load = 0, centre = 0, hub = 0;
                int fewest = 99;
                Vector3 start = run.OnDrum;
                for (int s = 0; s < 120; s++)
                {
                    run.Step(Brake);
                    worstSpeed = MathF.Max(worstSpeed, run.Slip.Length());
                    worstEnergy = MathF.Max(worstEnergy, run.RestEnergy);
                    load += run.TotalLoad / 120;
                    last += run.LastLoad / 120;
                    fewest = Math.Min(fewest, run.Report.WheelsTouching);
                    centre += run.Height / 120;
                    hub += run.MeanHubHeight / 120;
                }
                float gravity = run.Pull, weight = design.Mass * gravity;
                var planet = OnThePlanet(design, gravity);
                Console.WriteLine($"     {name}, {(along == 0 ? "along the axis" : "round the drum")}: " +
                    $"load {load / weight:F3} of weight (last substeps {last / weight:F3}), slip {worstSpeed * 1000:F1} mm/s, rest energy {worstEnergy:E1}, " +
                    $"centre {centre:F4} m and hubs {hub:F4} m up, {(centre - planet.Centre) * 1000:+0.0;-0.0} and {(hub - planet.Hub) * 1000:+0.0;-0.0} mm against the planet, " +
                    $"crept {run.CreepFrom(start) * 1000:F2} mm in 2 s, {fewest} wheels, {run.Report.Substeps} substeps, {run.Failures} failed");
                Check.True(run.Failures == 0, $"{name}: no failed step");
                Check.True(fewest == run.Rig.WheelCount, $"{name}: all wheels touch");
                Check.Near($"{name}: mean load / weight", load / weight, 1, 0.03);
                Check.Below($"{name}: rest energy (home2 parks at 0.005)", worstEnergy, 0.005);
                Check.Near($"{name}: centre over the floor against the planet (m)", centre, planet.Centre, 0.005);
            }
        }
    }

    private static void Drum_floor_drive_along_the_axis_and_brake()
    {
        foreach (var (name, design, speed) in Rovers())
        {
            var run = Standing(design, 0, seconds: 4);
            Vector3 start = run.OnDrum;
            float slowest = float.MaxValue, fastest = 0, t0 = run.Time;
            while (run.OnDrum.X - start.X < 50 && run.Time - t0 < 50 / speed + 8)
            {
                run.Step(At(speed));
                if (run.OnDrum.X - start.X is < 15 or > 40) continue;
                slowest = MathF.Min(slowest, run.Slip.Length());
                fastest = MathF.Max(fastest, run.Slip.Length());
            }
            float sideways = MathF.Abs(run.AngleFrom(start)) * DrumRun.Radius, distance = run.OnDrum.X - start.X;
            Vector3 atBrake = run.OnDrum;
            for (int s = 0; s < 60 * 5; s++) run.Step(Brake);
            float stopped = (run.OnDrum - atBrake).Length();
            Console.WriteLine($"     {name} at {speed} m/s: {distance:F1} m along the axis, {slowest:F2} to {fastest:F2} m/s, {sideways:F2} m sideways, " +
                $"stops in {stopped:F2} m, then {run.Slip.Length() * 1000:F1} mm/s, {run.Failures} failed");
            Check.True(run.Failures == 0, $"{name}: no failed step");
            Check.Above($"{name}: distance (m)", distance, 50 - 0.01);
            Check.InRange($"{name}: slowest (m/s)", slowest, 0.9 * speed, 1.1 * speed);
            Check.InRange($"{name}: fastest (m/s)", fastest, 0.9 * speed, 1.1 * speed);
            Check.Below($"{name}: sideways drift (m)", sideways, 2);
            Check.Below($"{name}: stopping distance (m)", stopped, speed * speed / (2 * 0.5 * 9.83) + 1);
            Check.Below($"{name}: rest energy after braking", run.RestEnergy, 0.005);
        }
    }

    private static void Drum_floor_drive_with_and_against_the_spin()
    {
        foreach (var (name, design, speed) in Rovers())
        foreach (int way in new[] { 1, -1 })
        {
            var run = Standing(design, way * MathF.PI / 2, seconds: 4);
            float standing = design.Mass * run.Pull, load = 0, mean = 0, x0 = run.OnDrum.X;
            int n = 0, air = 0, longest = 0;
            for (int s = 0; s < 60 * 25; s++)
            {
                run.Step(At(speed));
                air = run.Report.WheelsTouching == 0 ? air + 1 : 0;
                longest = Math.Max(longest, air);
                if (s < 60 * 5) continue;
                load += run.TotalLoad;
                mean += run.Slip.Length();
                n++;
            }
            load /= n;
            mean /= n;
            float wall = DrumRun.Omega * DrumRun.Radius, expected = (wall + way * mean) * (wall + way * mean) / (wall * wall);
            Console.WriteLine($"     {name} {(way > 0 ? "with" : "against")} the spin at {mean:F2} m/s: load {load / standing:F3} of standing, expected {expected:F3}, " +
                $"{MathF.Abs(run.OnDrum.X - x0):F2} m along the axis, {longest} steps off the floor, {run.Failures} failed");
            Check.True(run.Failures == 0, $"{name}: no failed step");
            Check.Near($"{name}: mean speed (m/s)", mean, speed, 0.1 * speed);
            Check.Near($"{name}: load / standing", load / standing, expected, 0.05 * expected);
            Check.Below($"{name}: steps with no wheel down", longest, 18);
        }
    }

    /// <summary>The game ends a frame with a short step: a rover at rest must not feel that.</summary>
    private static void Drum_floor_uneven_steps()
    {
        foreach (var design in new[] { ReadyMade.Scout(), ReadyMade.Surveyor(), ReadyMade.MoonBuggy() })
        {
            var run = Standing(design, 0, seconds: 4);
            float height = run.Height, most = 0, off = 0;
            for (int s = 0; s < 240; s++)
            {
                run.Step(Brake, s % 3 == 2 ? 1 / 400f : 1 / 60f);
                most = MathF.Max(most, run.Moving);
                off = MathF.Max(off, MathF.Abs(run.Height - height));
            }
            Console.WriteLine($"     {design.Name}: at most {1000 * most:F1} mm/s and {1000 * off:F2} mm off with steps of 1/60 and 1/400 s, {run.Failures} failed");
            Check.True(most < 0.02f, "speed");
            Check.True(off < 0.001f, "height");
            Check.True(run.Failures == 0, "no failed step");
        }
    }

    /// <summary>What the rover loses round the axis when it brakes, the drum gets, about its own centre.</summary>
    private static void Drum_floor_takes_the_reaction()
    {
        var run = Standing(ReadyMade.MoonBuggy(), MathF.PI / 2, seconds: 4);
        for (int s = 0; s < 60 * 5; s++) run.Step(At(5));
        double before = run.RoundTheAxis, given = 0;
        for (int s = 0; s < 60 * 4; s++)
        {
            run.Step(Brake);
            given += run.TurnedDrum;
        }
        double lost = before - run.RoundTheAxis;
        Console.WriteLine($"     Moon Buggy braking from 5 m/s with the spin: loses {lost:E3} N m s round the axis, the drum gets {given:E3}");
        Check.Near("given / lost", given / lost, 1, 0.01);
    }

    private static void Drum_floor_turn()
    {
        foreach (var (name, design, speed) in Rovers())
        {
            var run = Standing(design, 0, seconds: 4);
            float turned = 0, before = run.Heading;
            for (int s = 0; s < 60 * 10; s++)
            {
                run.Step(At(speed / 2, 1));
                turned += MathF.IEEERemainder(run.Heading - before, 2 * MathF.PI);
                before = run.Heading;
            }
            Console.WriteLine($"     {name} full steer at {speed / 2} m/s for 10 s: turned {turned / Deg:F0} deg, leans {run.Lean / Deg:F2} deg, {run.Failures} failed");
            Check.True(run.Failures == 0, $"{name}: no failed step");
            Check.Above($"{name}: turned (deg)", MathF.Abs(turned) / Deg, 90);
            Check.Below($"{name}: lean (deg)", run.Lean / Deg, 10);
        }
    }

    // Thrown up from the turning floor as fast as the height takes: it comes back turned by what the floor turned meanwhile, and hits
    // as hard as the same rover thrown up as fast from a level floor on a planet. Where in a step the wheels meet the floor decides how
    // the hit falls on the steps, so the hardest 0.05 s of several near heights are compared.
    private static void Drum_floor_landing()
    {
        const int throws = 5;
        var push = new float[60 * 5];
        foreach (var (name, design, _) in Rovers())
        foreach (float height in new[] { 1f, 3f })
        {
            float peak = 0, planetPeak = 0, lean = 0, energy = 0;
            int wheels = 99, failures = 0;
            for (int t = 0; t < throws; t++)
            {
                var run = Standing(design, 0, 3);
                float gravity = run.Pull, speed = MathF.Sqrt(2 * gravity * height) + t * gravity / 60 / throws;
                run.Velocity += run.UpHere * speed;
                for (int s = 0; s < push.Length; s++)
                {
                    run.Step(Brake);
                    push[s] = run.TotalLoad / (design.Mass * gravity);
                }
                peak += Hardest(push) / throws;
                (lean, energy) = (MathF.Max(lean, run.Lean), MathF.Max(energy, run.RestEnergy));
                (wheels, failures) = (Math.Min(wheels, run.Report.WheelsTouching), failures + run.Failures);
                var planet = StandingOnThePlanet(design, gravity);
                planet.Velocity.X += speed;
                for (int s = 0; s < push.Length; s++)
                {
                    float before = planet.Velocity.X;
                    planet.Step(Brake);
                    push[s] = (planet.Velocity.X - before) * 60 / gravity + 1;
                }
                planetPeak += Hardest(push) / throws;
            }
            Console.WriteLine($"     {name} thrown {height} m up: lands with {peak:F1} g over 0.05 s (on a planet {planetPeak:F1}), leans {lean / Deg:F2} deg, rest energy {energy:E1}, {wheels} wheels down, {failures} failed");
            Check.True(failures == 0, $"{name}: no failed step");
            Check.True(wheels == design.Build(DrumRun.SpringGravity, []).WheelCount, $"{name}: on all wheels");
            Check.Below($"{name}: rest energy", energy, 0.005);
            Check.Near($"{name}: hardest push against the planet's", peak / planetPeak, 1, 0.25);
        }
    }

    private static float Hardest(float[] push)
    {
        float most = 0;
        for (int s = 2; s < push.Length; s++) most = MathF.Max(most, (push[s] + push[s - 1] + push[s - 2]) / 3);
        return most;
    }
}

/// <summary>
/// The game's side of a rover in a turning drum: both bodies in one frame that does not turn, in single precision, moved as
/// Bepu moves them. The drum turns about X; its floor boxes reach the rover as the adapter hands over a compound's children.
/// </summary>
internal sealed class DrumRun
{
    public const float Radius = 224, Omega = 2 * MathF.PI / 30, SpringGravity = 9.81f, Dt = 1 / 60f;
    private const int Facets = 144;
    private const float DrumMass = 626262000f;
    private static readonly Vector3 HalfBox = new(140, 2, 5), Spin = new(Omega, 0, 0);

    // The drum's centre of mass lies off the middle of its cylinder, towards the spokes.
    private static readonly Vector3 CylinderFromCentre = new(12, 0, 0);
    private static readonly Matrix4x4 InverseInertia = Matrix4x4.CreateScale(1 / (DrumMass * 49182.1f), 1 / (DrumMass * 31780.8f), 1 / (DrumMass * 31780.8f));

    private readonly GroundPatch _patch = new();
    private readonly ObstacleSet _obstacles = new();
    private Quaternion _drum = Quaternion.Identity;
    private Vector3 _solved;

    /// <summary>Speed against the floor as the solver sees it.</summary>
    public float Moving => _solved.Length();
    private readonly Vector3 _drumAt = default;
    public readonly RoverRig Rig;
    public readonly RoverSolver Solver;
    public readonly StepReport Report;
    public Vector3 Position, Velocity, AngularVelocity;
    public Quaternion Orientation;
    public float Time;
    public int Failures;

    public DrumRun(Design design)
    {
        Rig = design.Build(SpringGravity, []);
        Solver = new RoverSolver(Rig, Soils.Earth);
        Report = new StepReport(Rig);
    }

    /// <summary>Stands the rover co-rotating on the middle of a floor box, its nose <paramref name="heading"/> from the axis towards the spin.</summary>
    public void Place(float heading, float gap)
    {
        Solver.State.Reset();
        _last = 0;
        // The box in the middle at angle 0: its inner face is the plane Y = 224.
        Vector3 up = -Vector3.UnitY, along = Vector3.UnitX, round = Vector3.UnitZ;
        Vector3 forward = MathF.Cos(heading) * along + MathF.Sin(heading) * round, right = Vector3.Cross(forward, up);
        Orientation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            up.X, up.Y, up.Z, 0, right.X, right.Y, right.Z, 0, forward.X, forward.Y, forward.Z, 0, 0, 0, 0, 1)));
        float below = 0;
        foreach (var w in Rig.Wheels) below = MathF.Max(below, w.Wheel.Radius - w.Hub.X);
        Position = new Vector3(-25, Radius - below - gap, 0);
        AngularVelocity = Spin;
        Velocity = Vector3.Cross(Spin, Position - _drumAt);
    }

    private float _last;

    public void Step(in DriveCommand command, float dt = Dt)
    {
        _patch.Reset(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY, UpHere, 0.5f, 1, 1);
        _patch.Heights[0] = -1e6f;
        var frame = new FloorFrame(FromCentre, default, Spin, _last, dt);
        _obstacles.Clear();
        Vector3 local = OnDrum;
        int nearest = (int)MathF.Round(MathF.Atan2(local.Z, local.Y) / (2 * MathF.PI / Facets));
        for (int k = -1; k <= 1; k++)
        {
            int facet = ((nearest + k) % Facets + Facets) % Facets;
            float angle = facet * 2 * MathF.PI / Facets;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
            Vector3 offset = Vector3.Transform(CylinderFromCentre + (Radius + HalfBox.Y) * new Vector3(0, MathF.Cos(angle), MathF.Sin(angle)), _drum);
            _obstacles.TryAdd(new ConvexShape
            {
                Kind = ShapeKind.Box, HalfSize = HalfBox, Position = _drumAt + offset - Position, Orientation = Quaternion.Concatenate(turn, _drum),
                AngularVelocity = Spin, InverseMass = 1 / DrumMass, InverseInertia = InverseInertia, Grip = 1,
                Id = facet + 1, BodyId = 1, BodyOffset = offset,
            });
            FloorFrame.CarryOwn(ref _obstacles[_obstacles.Count - 1]);
        }
        float gravity = frame.Gravity(default, Velocity, out Vector3 up);
        var input = new StepInput
        {
            Dt = dt, Velocity = Velocity - frame.Before, AngularVelocity = AngularVelocity, Orientation = Orientation, Up = up, Gravity = gravity,
            Acceleration = -frame.Acceleration,
        };
        Solver.Step(input, _patch, _obstacles, command, Report);
        if (Report.Failed) Failures++;
        TotalLoad = Vector3.Dot(Report.Velocity + frame.After - Velocity, input.Up) * Rig.TotalMass / dt;
        TurnedDrum = frame.AboutCentre(_obstacles.ImpulseOn(0), _obstacles.AngularImpulseOn(0)).X;
        _solved = Report.Velocity + input.Acceleration * dt;
        Velocity = Report.Velocity + frame.After;
        AngularVelocity = Report.AngularVelocity;
        Position += Velocity * dt;
        Orientation = BepuHost.Integrate(Orientation, AngularVelocity, dt);
        AngularVelocity = BepuHost.GyroscopicStep(Orientation, Rig.TotalInertia, AngularVelocity, dt);
        _drum = BepuHost.Integrate(_drum, Spin, dt);
        _last = dt;
        Time += dt;
    }

    private Vector3 FromCentre => Position - _drumAt;
    public Vector3 UpHere => -Vector3.Normalize(FromCentre with { X = 0 });

    /// <summary>What a rover standing here weighs per kilogram, and what one moving as this one does.</summary>
    public float Pull => Omega * Omega * (FromCentre with { X = 0 }).Length();

    /// <summary>The angular momentum about the axis the last step gave the drum, and what the rover has, N m s.</summary>
    public double TurnedDrum { get; private set; }
    public double RoundTheAxis => Rig.TotalMass * Vector3.Cross(FromCentre, Velocity).X;

    /// <summary>Velocity against the floor where the rover is.</summary>
    public Vector3 Slip => Velocity - Vector3.Cross(Spin, FromCentre);

    /// <summary>What home2 decides on whether a body rests (mods/home2/src/Math/RestTest.cs, Energy).</summary>
    public float RestEnergy
    {
        get
        {
            Vector3 slip = Slip;
            float radial = Vector3.Dot(slip, UpHere), counted = MathF.Max(MathF.Abs(radial) - Pull * Dt, 0);
            return MathF.Max(slip.LengthSquared() - radial * radial, 0) + counted * counted + (AngularVelocity - Spin).LengthSquared();
        }
    }

    /// <summary>The rover's centre in the drum's own axes, from the middle of its axis.</summary>
    public Vector3 OnDrum => Vector3.Transform(FromCentre, Quaternion.Conjugate(_drum)) - CylinderFromCentre;

    public float AngleFrom(Vector3 before)
    {
        Vector3 now = OnDrum;
        return MathF.IEEERemainder(MathF.Atan2(now.Z, now.Y) - MathF.Atan2(before.Z, before.Y), 2 * MathF.PI);
    }

    /// <summary>How far along the floor from <paramref name="before"/>, m.</summary>
    public float CreepFrom(Vector3 before) => new Vector2(OnDrum.X - before.X, AngleFrom(before) * Radius).Length();

    /// <summary>Height of a point in the drum's axes over the floor box under it.</summary>
    private static float Over(Vector3 local)
    {
        float step = 2 * MathF.PI / Facets, angle = MathF.Round(MathF.Atan2(local.Z, local.Y) / step) * step;
        return Radius - (local.Y * MathF.Cos(angle) + local.Z * MathF.Sin(angle));
    }

    public float Height => Over(OnDrum);

    /// <summary>The hubs as the solver left them, over the floor (its own frame moved on with the floor by one step).</summary>
    public float MeanHubHeight
    {
        get
        {
            float sum = 0;
            for (int i = 0; i < Rig.WheelCount; i++)
                sum += Vector3.Dot(Report.Wheels[i].Hub - ReferenceEnd, UpHere);
            return Height + sum / Rig.WheelCount;
        }
    }

    // The hubs are given in the solver's frame from where the centre was at the start of the step.
    private Vector3 ReferenceEnd => _solved * Dt;

    /// <summary>
    /// What the floor pushed with over the whole last step, N: the momentum it gave. The report's wheel loads are those of the last of
    /// the step's substeps, and the floor turns away under a rover during a step, so they swing about this by a tenth.
    /// </summary>
    public float TotalLoad { get; private set; }

    /// <summary>The report's wheel loads, last substep.</summary>
    public float LastLoad
    {
        get
        {
            float sum = 0;
            for (int i = 0; i < Rig.WheelCount; i++) sum += Report.Wheels[i].Load;
            return sum;
        }
    }

    /// <summary>Heading in the floor's own plane, from the axis towards the spin, rad.</summary>
    public float Heading
    {
        get
        {
            Vector3 forward = Vector3.Transform(Vector3.UnitZ, Orientation), round = Vector3.Normalize(Vector3.Cross(Spin, FromCentre));
            return MathF.Atan2(Vector3.Dot(forward, round), forward.X);
        }
    }

    /// <summary>Between the rover's up and the way to the axis, rad.</summary>
    public float Lean => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Transform(Vector3.UnitX, Orientation), UpHere), -1, 1));
}
