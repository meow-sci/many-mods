using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Lab;

/// <summary>
/// A short, deterministic test course (rovers/lab/Courses/*.json): ground, rocks, how the rover enters it and what the
/// driver does, and the verdict each ready-made rover is expected to get. The course's feature starts at east = 0;
/// rovers start before it, heading east.
/// </summary>
public sealed class Course
{
    public string Name { get; set; } = "";
    public string About { get; set; } = "";
    public TerrainDef Terrain { get; set; } = new();
    public RockField? Rocks { get; set; }

    /// <summary>Body for every rover; empty for each rover's own (parts.md's ready-made rovers).</summary>
    public string Body { get; set; } = "";

    /// <summary>Speed to enter at and to hold (the speed limit), m/s, at most 0.9 of the rover's top speed; 0 for full throttle from rest.</summary>
    public float Speed { get; set; }

    /// <summary>Run-up before the feature: at least this many metres, or this many seconds at the entry speed.</summary>
    public float RunUp { get; set; } = 1;
    public float RunUpSeconds { get; set; }

    /// <summary>Where the finish lies past the feature: at least this many metres, or seconds at the entry speed.</summary>
    public float Finish { get; set; } = 6;
    public float FinishSeconds { get; set; }

    /// <summary>Seconds allowed on top of four times what the distance takes at the course pace.</summary>
    public float Spare { get; set; } = 5;

    /// <summary>Driver inputs by distance east (m) from the feature; each keeps what it does not set.</summary>
    public List<InputDef> Inputs { get; set; } = [];

    /// <summary>
    /// Whether the driver holds the course line (north 0, heading east) by steering, as a driver would; the steer an
    /// input sets is added to it. False drives with only the inputs' steer.
    /// </summary>
    public bool HoldLine { get; set; } = true;

    /// <summary>Drive at a set speed (the course speed, or its pace from rest) instead of by throttle.</summary>
    public bool SetSpeed { get; set; }

    /// <summary>Rover name, expected verdict: pass, stuck, off course, rolled.</summary>
    public Dictionary<string, string> Expect { get; set; } = [];

    /// <summary>Rover name, the physical reason for an expected verdict other than pass (CourseTests asks for one).</summary>
    public Dictionary<string, string> Why { get; set; } = [];

    public static Course Load(string path)
    {
        var course = JsonSerializer.Deserialize<Course>(File.ReadAllText(path), Json) ?? throw new InvalidDataException(path);
        if (course.Name.Length == 0) course.Name = Path.GetFileNameWithoutExtension(path);
        return course;
    }

    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>The course folder beside the lab's sources, found from the running program upward.</summary>
    public static string Folder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "mods/ooo-rovers-core/rovers/lab/Courses");
            if (Directory.Exists(path)) return path;
        }
        throw new DirectoryNotFoundException("mods/ooo-rovers-core/rovers/lab/Courses");
    }

    public static IEnumerable<Course> All() =>
        Directory.EnumerateFiles(Folder(), "*.json").OrderBy(f => f, StringComparer.Ordinal).Select(Load);

    public static Course? Find(string name)
    {
        if (File.Exists(name)) return Load(name);
        string path = Path.Combine(Folder(), name.EndsWith(".json", StringComparison.Ordinal) ? name : name + ".json");
        return File.Exists(path) ? Load(path) : null;
    }
}

public sealed class InputDef
{
    public float At { get; set; } = float.NegativeInfinity;
    public float? Throttle { get; set; }
    public float? Steer { get; set; }
    public float? Brake { get; set; }
    public float? Spin { get; set; }
    public float? Speed { get; set; }

    /// <summary>"all", "none", or names joined by '+': traction, steering, hold.</summary>
    public string? Aids { get; set; }
}

public enum TerrainKind { Flat, Slope, Ridge, Bumps, Crater }

/// <summary>
/// Heights over east and north (m). Slope: rises at Angle from east 0. Ridge: up at Angle to Height at east 0, down at
/// Angle2. Bumps: smooth bumps of Height every Spacing from east 0 for Length. Crater: an outer slope at Angle to a rim
/// of Height at east 0, inside down at Angle2 to Depth below the plain, then flat.
/// </summary>
public sealed class TerrainDef
{
    public TerrainKind Kind { get; set; }
    public float Angle { get; set; }
    public float Angle2 { get; set; }
    public float Height { get; set; }
    public float Depth { get; set; }
    public float Spacing { get; set; } = 3;
    public float Length { get; set; } = 30;

    public Func<float, float, float> Function()
    {
        const float Deg = MathF.PI / 180;
        float up = MathF.Tan(Angle * Deg), down = MathF.Tan(Angle2 * Deg);
        float height = Height, depth = Depth, spacing = Spacing, length = Length;
        return Kind switch
        {
            TerrainKind.Slope => (e, _) => MathF.Max(e, 0) * up,
            TerrainKind.Ridge => (e, _) => MathF.Max(0, e <= 0 ? height + e * up : height - e * down),
            TerrainKind.Bumps => (e, n) => e < 0 || e > length ? 0
                : height * 0.5f * (1 - MathF.Cos(2 * MathF.PI * e / spacing)) * (0.7f + 0.3f * MathF.Sin(2 * MathF.PI * n / (1.7f * spacing) + e)),
            TerrainKind.Crater => (e, _) => e <= 0 ? MathF.Max(0, height + e * up) : MathF.Max(-depth, height - e * down),
            _ => (_, _) => 0,
        };
    }
}

/// <summary>Rocks scattered over a strip, from a seed: the same rocks every time.</summary>
public sealed class RockField
{
    public int Seed { get; set; } = 1;
    public int Count { get; set; } = 20;
    public float[] Radius { get; set; } = [0.1f, 0.2f];
    public float From { get; set; }
    public float To { get; set; } = 6;
    public float Width { get; set; } = 3;

    /// <summary>Share of each rock's height below the ground.</summary>
    public float Sink { get; set; } = 0.35f;

    public List<Rock> Make(Func<float, float, float> height)
    {
        var rocks = new List<Rock>();
        uint state = (uint)Seed * 2654435761u + 1;
        float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFFF) / (float)0x1000000;
        }
        for (int k = 0; k < Count; k++)
        {
            float r = Radius[0] + (Radius[1] - Radius[0]) * Next();
            float e = From + (To - From) * Next(), n = (Next() - 0.5f) * Width;
            // A lumpy, somewhat flat stone: 14 points on a squashed ball, each pushed in or out a little.
            var vertices = new Vector3[14];
            float squash = 0.6f + 0.3f * Next();
            for (int v = 0; v < vertices.Length; v++)
            {
                float z = 1 - 2 * (v + 0.5f) / vertices.Length, ring = MathF.Sqrt(1 - z * z), a = v * 2.39996f;
                float bump = 0.85f + 0.3f * Next();
                vertices[v] = r * bump * new Vector3(z * squash, ring * MathF.Sin(a), ring * MathF.Cos(a));
            }
            float ground = height(e, n);
            float centre = ground + r * squash * (1 - 2 * Sink);
            rocks.Add(new Rock(new Vector3(centre, n, e), vertices, r));
        }
        return rocks;
    }
}

/// <summary>One row of a drive's trace, written ten times a second.</summary>
public readonly record struct TraceRow(float Time, Vector3 Position, float Speed, float Pitch, float Roll, float Heading, float Throttle,
    float Steer, int Touching, float WorstSlip, float Power, Vector3[] Hubs);

/// <summary>What one rover did on one course.</summary>
public sealed class DriveResult
{
    public string Course = "", Rover = "", Body = "", Verdict = "", Expected = "";
    public float Distance, Time, TopSpeed, WorstTilt, WorstSlip, AirTime, Energy, EntrySpeed;
    public int Failures, Steps;
    public double MicrosecondsPerStep, SolverBytesPerStep;
    public List<TraceRow> Trace = [];
    public List<string> Warnings = [];
    public IReadOnlyList<Rock> Rocks = [];
    public Func<float, float, float> Height = (_, _) => 0;
    public float Start, FinishAt;

    public bool AsExpected => Expected.Length == 0 || Expected == Verdict;

    public string Line() =>
        FormattableString.Invariant($"{Course} {Rover} ({Body}): {Verdict}{(Expected.Length > 0 && Expected != Verdict ? $" (expected {Expected})" : "")} - ")
        + FormattableString.Invariant($"{Distance:F1} m in {Time:F1} s, entered at {EntrySpeed:F1} m/s, top {TopSpeed:F1} m/s, worst tilt {WorstTilt:F0} deg, ")
        + FormattableString.Invariant($"worst slip {WorstSlip:F2}, {AirTime:F1} s in the air, {Energy / 1000:F1} kJ, {MicrosecondsPerStep:F0} us/step")
        + (Failures > 0 ? $", {Failures} failed steps" : "");
}

/// <summary>Runs ready-made rovers over courses.</summary>
public static class CourseRunner
{
    /// <summary>
    /// Pulling away from rest on level ground of <paramref name="body"/>, the set speed ramped as W (Shift+W with
    /// <paramref name="fast"/>) ramps it up to 80 % of the top speed, for 8 s: when it moved, seconds over 50 % slip
    /// after the first 0.2 s, the worst slip then, and the speed after 1 s and 8 s. The ramp is the rig's own, or, with
    /// <paramref name="topIn"/>, the one that reaches the top speed in that many seconds, at least 0.5 m/s per second.
    /// </summary>
    public static (float Moving, float Over50, float Worst, float At1, float At8, float Set) PullAway(Design design, string body, DriveAids aids, bool fast, float topIn = 0)
    {
        var (soil, gravity) = CourseRunner.BodyOf(body);
        var warnings = new List<string>();
        var rig = RigBuilder.Build(LabParts.Catalogue, design.Parts, design.Mass, design.Inertia, design.CentreOfMass, gravity, warnings);
        var host = new LabHost(new RoverSolver(rig, soil), (e, n) => 0, [], gravity);
        host.Place(0, 0, 0);
        for (int i = 0; i < 240; i++) host.Step(new DriveCommand(0, 1, 0, 0, 0, 0, 0, 1, DriveAids.All));
        float top = SetSpeed.Top(rig), goal = 0.8f * top, set = 0, pause = 0, t = 0, worst = 0, over = 0, moving = -1, at1 = 0;
        float rate = topIn > 0 ? MathF.Max(top / topIn, 0.5f) : SetSpeed.Rate(rig);
        while (t < 8 - 1e-4f)
        {
            set = MathF.Min(goal, SetSpeed.Step(set, true, false, fast, top, rate, host.Dt, ref pause));
            host.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, aids, set));
            t += host.Dt;
            float s = 0;
            foreach (var w in host.Report.Wheels) s = MathF.Max(s, MathF.Abs(w.Slip));
            if (t > 0.2f)
            {
                worst = MathF.Max(worst, s);
                if (s > 0.5f) over += host.Dt;
            }
            if (moving < 0 && host.Speed > 0.05f) moving = t;
            if (MathF.Abs(t - 1) < host.Dt / 2) at1 = host.Speed;
        }
        return (moving, over, worst, at1, host.Speed, set);
    }

    /// <summary>Tilt past which a rover has rolled over, rad.</summary>
    public const float RolledTilt = 1.3f;   // 75 degrees
    public const float StallSeconds = 5, StallDistance = 0.25f;   // stuck: under 0.25 m forward in 5 s

    /// <summary>Off course: the centre this far from the course line, m, or heading more than 60 degrees off east.</summary>
    public const float OffCourseDistance = 3, OffCourseHeading = 1.047f;

    /// <summary>
    /// The driver's steer toward the course line: aim at a point <c>LookAhead</c> metres down the line (pure pursuit),
    /// full steer for an error of <c>SteerGain</c> radians.
    /// </summary>
    public const float LookAhead = 3, SteerGain = 0.35f;

    public static (SoilDef Soil, float Gravity) BodyOf(string body) => body.ToLowerInvariant() switch
    {
        "mars" => (Soils.Mars, 3.71f),
        "earth" => (Soils.Earth, 9.81f),
        _ => (Soils.Luna, 1.62f),
    };

    /// <summary>Top speed on level ground as the motors allow: the slowest driven wheel's no-load tread speed, m/s.</summary>
    public static float TopSpeed(RoverRig rig)
    {
        float top = float.MaxValue;
        foreach (var w in rig.Wheels) if (w.Motor is not null) top = MathF.Min(top, w.Motor.NoLoadSpeed * w.Wheel.Radius);
        return top == float.MaxValue ? 0 : top;
    }

    /// <summary>Steer that turns the rover from <paramref name="heading"/> (rad, east toward north) at <paramref name="north"/> back toward the line.</summary>
    public static float HoldLine(float north, float heading)
    {
        float error = MathF.Atan2(-north, LookAhead) - heading;
        // Steer positive turns the rover right, which heading east is toward north (heading rising).
        return Math.Clamp(error / SteerGain, -1, 1);
    }

    public static DriveResult Run(Course course, Design design, bool trace = true, PartCatalogue? catalogue = null)
    {
        string body = course.Body.Length > 0 ? course.Body : design.Body;
        var (soil, gravity) = BodyOf(body);
        var warnings = new List<string>();
        var rig = RigBuilder.Build(catalogue ?? LabParts.Catalogue, design.Parts, design.Mass, design.Inertia, design.CentreOfMass, gravity, warnings);
        var solver = new RoverSolver(rig, soil);
        var height = course.Terrain.Function();
        var rocks = course.Rocks?.Make(height) ?? [];
        var host = new LabHost(solver, height, rocks, gravity);

        float top = TopSpeed(rig);
        float speed = MathF.Min(course.Speed, 0.9f * top);
        float start = -MathF.Max(course.RunUp, course.RunUpSeconds * speed);
        float finish = MathF.Max(course.Finish, course.FinishSeconds * speed);
        float pace = MathF.Max(speed > 0 ? speed : MathF.Min(0.6f * top, 1), 0.2f);
        // Stuck: less than StallDistance forward over the last StallSeconds, or still short of the finish at four
        // times the time the course takes at its pace.
        float limit = course.Spare + 4 * (finish - start) / pace;
        var progress = new Queue<(float Time, float East)>();
        host.Place(start, 0, speed);

        var result = new DriveResult
        {
            Course = course.Name, Rover = design.Name, Body = body, Expected = course.Expect.GetValueOrDefault(design.Name, ""),
            Warnings = warnings, Rocks = rocks, Height = height, Start = start, FinishAt = finish, EntrySpeed = speed,
        };
        float throttle = 1, steer = 0, brake = 0, spin = 0, speedLimit = speed;
        DriveAids aids = DriveAids.All;
        int next = 0;
        var inputs = course.Inputs.OrderBy(i => i.At).ToList();
        string verdict = "stuck";
        while (host.Time < limit)
        {
            float east = host.Position.Z;
            while (next < inputs.Count && east >= inputs[next].At)
            {
                var input = inputs[next++];
                throttle = input.Throttle ?? throttle;
                steer = input.Steer ?? steer;
                brake = input.Brake ?? brake;
                spin = input.Spin ?? spin;
                if (input.Speed is float s) speedLimit = s > 0 ? MathF.Min(s, 0.9f * top) : 0;
                if (input.Aids is string a) aids = ParseAids(a);
            }
            float held = course.HoldLine && spin == 0 ? HoldLine(host.Position.Y, host.Heading) : 0;
            var command = course.SetSpeed
                ? new DriveCommand(0, brake, Math.Clamp(steer + held, -1, 1), 0, spin, 0, 0, 1, aids, throttle == 0 ? 0 : MathF.Sign(throttle) * (speedLimit > 0 ? speedLimit : pace))
                : new DriveCommand(throttle, brake, Math.Clamp(steer + held, -1, 1), 0, spin, 0, speedLimit, 1, aids);
            host.Step(command);
            result.Steps++;

            float slip = 0, power = 0;
            int touching = host.Report.WheelsTouching;
            foreach (var w in host.Report.Wheels)
            {
                if (w.TouchingSoil || w.TouchingRock) slip = MathF.Max(slip, MathF.Abs(w.Slip));
                power += w.Power;
            }
            result.Energy += MathF.Max(power, 0) * host.Dt;
            if (touching == 0) result.AirTime += host.Dt;
            if (host.Time > 1) result.WorstSlip = MathF.Max(result.WorstSlip, slip);
            result.TopSpeed = MathF.Max(result.TopSpeed, host.Velocity.Length());
            result.WorstTilt = MathF.Max(result.WorstTilt, host.Tilt * 180 / MathF.PI);
            if (trace && result.Steps % 6 == 1)
            {
                var hubs = new Vector3[rig.WheelCount];
                for (int i = 0; i < hubs.Length; i++) hubs[i] = host.Hub(i);
                result.Trace.Add(new TraceRow(host.Time, host.Position, host.Speed, host.Pitch, host.Roll, host.Heading, throttle, command.Steer,
                    touching, slip, power, hubs));
            }
            if (!host.AllFinite || host.Failures > 0)
            {
                verdict = "failed";
                break;
            }
            if (host.Tilt > RolledTilt)
            {
                verdict = "rolled";
                break;
            }
            if (host.Position.Z >= finish)
            {
                verdict = "pass";
                break;
            }
            if (MathF.Abs(host.Position.Y) > OffCourseDistance || MathF.Abs(host.Heading) > OffCourseHeading)
            {
                verdict = "off course";
                break;
            }
            progress.Enqueue((host.Time, host.Position.Z));
            while (progress.Peek().Time < host.Time - StallSeconds) progress.Dequeue();
            if (host.Time > StallSeconds + 1 && host.Position.Z - progress.Peek().East < StallDistance) break;
        }
        result.Verdict = verdict;
        result.Time = host.Time;
        result.Distance = host.Position.Z - start;
        result.Failures = host.Failures;
        result.MicrosecondsPerStep = host.SolverTicks * 1e6 / System.Diagnostics.Stopwatch.Frequency / Math.Max(result.Steps, 1);
        result.SolverBytesPerStep = (double)host.SolverBytes / Math.Max(result.Steps, 1);
        return result;
    }

    public static DriveAids ParseAids(string text)
    {
        if (text == "all") return DriveAids.All;
        DriveAids aids = DriveAids.None;
        foreach (string part in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            aids |= part switch
            {
                "traction" => DriveAids.TractionLimit,
                "steering" => DriveAids.SteeringLimit,
                "hold" => DriveAids.DownhillHold,
                _ => DriveAids.None,
            };
        return aids;
    }

    public static string Csv(DriveResult result)
    {
        var csv = new StringBuilder("t,east,north,up,speed,pitch_deg,roll_deg,heading_deg,throttle,steer,touching,worst_slip,power_W\n");
        foreach (var r in result.Trace)
            csv.Append(CultureInfo.InvariantCulture,
                $"{r.Time:F2},{r.Position.Z:F3},{r.Position.Y:F3},{r.Position.X:F3},{r.Speed:F2},{r.Pitch * 57.2958f:F1},{r.Roll * 57.2958f:F1}," +
                $"{r.Heading * 57.2958f:F1},{r.Throttle:F2},{r.Steer:F2},{r.Touching},{r.WorstSlip:F2},{r.Power:F0}\n");
        return csv.ToString();
    }
}
