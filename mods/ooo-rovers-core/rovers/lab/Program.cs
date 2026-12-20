using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using MeowSci.OutOfOptions.Rovers.Lab;
using MeowSci.OutOfOptions.Rovers.Physics;

// rovers-lab: headless tuning of the rover physics. See docs/rovers/testing.md.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length >= 3 && args[0] == "wheel") return WheelCommand(args);
if (args.Length >= 2 && args[0] == "drive") return DriveCommandLine(args);
if (args.Length >= 1 && args[0] == "bench") return BenchCommand(args);
if (args.Length >= 3 && args[0] == "sweep") return SweepCommand(args);
if (args.Length >= 1 && args[0] == "slip") return SlipCommand(args);
Console.Error.WriteLine("usage: rovers-lab wheel <wheel> <soil> [--load N] [--out dir]");
Console.Error.WriteLine("       rovers-lab drive <course|all> [--rover name] [--out dir]");
Console.Error.WriteLine("       rovers-lab bench [--filter name]");
Console.Error.WriteLine("       rovers-lab sweep <course> --param section.part.key=a..b:n [--rover name]");
Console.Error.WriteLine("       rovers-lab slip [--rover name] [--fast]   (pulling away from rest with W's ramp)");
Console.Error.WriteLine("  wheels: " + string.Join(", ", LabWheels.All.Select(w => w.Id)) + "; soils: luna, mars, earth");
Console.Error.WriteLine("  rovers: " + string.Join(", ", ReadyMade.All.Select(d => d.Name)));
return 2;

static string? Option(string[] args, string name)
{
    for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
    return null;
}

static IEnumerable<Design> Rovers(string? name) =>
    name is null ? ReadyMade.All : ReadyMade.Find(name) is Design d ? [d] : [];

// One verdict line per rover and course; a trace CSV and a top and side view per run in the out folder.
static int DriveCommandLine(string[] args)
{
    var courses = args[1] == "all" ? Course.All().ToList() : Course.Find(args[1]) is Course c ? [c] : [];
    var rovers = Rovers(Option(args, "--rover")).ToList();
    if (courses.Count == 0 || rovers.Count == 0)
    {
        Console.Error.WriteLine($"unknown course or rover: {args[1]} {Option(args, "--rover")}");
        return 2;
    }
    string outDir = Option(args, "--out") ?? "rovers-lab-out";
    Directory.CreateDirectory(outDir);
    int unexpected = 0;
    var clock = Stopwatch.StartNew();
    foreach (var course in courses)
    foreach (var rover in rovers)
    {
        var run = CourseRunner.Run(course, rover);
        if (!run.AsExpected) unexpected++;
        Console.WriteLine(run.Line());
        foreach (string warning in run.Warnings) Console.WriteLine("    " + warning);
        string stem = Path.Combine(outDir, $"{course.Name}-{rover.Name.Replace(" ", "")}");
        File.WriteAllText(stem + ".csv", CourseRunner.Csv(run));
        File.WriteAllText(stem + ".svg", Svg.Drive(run));
    }
    Console.Error.WriteLine($"{courses.Count * rovers.Count} runs in {clock.Elapsed.TotalSeconds:F1} s, {unexpected} not as their course expects; traces in {outDir}");
    return unexpected == 0 ? 0 : 1;
}

// Time and allocation per step for each ready-made rover driving over small rocks on its own body.
static int BenchCommand(string[] args)
{
    string? filter = Option(args, "--filter");
    var course = Course.Find("rocks-small")!;
    foreach (var rover in Rovers(filter))
    {
        CourseRunner.Run(course, rover, trace: false);   // warm up
        double best = double.MaxValue, bytes = 0;
        for (int round = 0; round < 3; round++)
        {
            var run = CourseRunner.Run(course, rover, trace: false);
            best = Math.Min(best, run.MicrosecondsPerStep);
            bytes = Math.Max(bytes, run.SolverBytesPerStep);
        }
        Console.WriteLine($"{rover.Name}: {best:F1} us per step (best of 3 runs over rocks-small); the solver allocates {bytes:F1} bytes per step");
    }
    return 0;
}

// One verdict per value of one number of rover-parts.json, for tuning.
static int SweepCommand(string[] args)
{
    var course = Course.Find(args[1]);
    string? param = Option(args, "--param");
    if (course is null || param is null || !param.Contains('='))
    {
        Console.Error.WriteLine("sweep needs a course and --param section.part.key=a..b:n");
        return 2;
    }
    string path = param[..param.IndexOf('=')], range = param[(param.IndexOf('=') + 1)..];
    string[] ends = range.Split(':')[0].Split("..");
    float a = float.Parse(ends[0]), b = float.Parse(ends[1]);
    int n = range.Contains(':') ? int.Parse(range.Split(':')[1]) : 5;
    string[] keys = path.Split('.');
    if (keys.Length == 3 && !keys[1].StartsWith(LabParts.Prefix, StringComparison.Ordinal)) keys[1] = LabParts.Prefix + keys[1];
    string file = File.ReadAllText(PartsFile());
    foreach (float value in Enumerable.Range(0, n).Select(k => n == 1 ? a : a + (b - a) * k / (n - 1)))
    {
        var json = JsonNode.Parse(file)!;
        JsonNode node = json;
        for (int k = 0; k < keys.Length - 1; k++) node = node[keys[k]] ?? throw new KeyNotFoundException(path);
        node[keys[^1]] = value;
        var problems = new List<string>();
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json.ToJsonString()));
        var catalogue = PartCatalogue.Load([("sweep", stream)], problems);
        foreach (var rover in Rovers(Option(args, "--rover")))
            Console.WriteLine($"{path}={value:G4}: " + CourseRunner.Run(course, rover, trace: false, catalogue).Line());
    }
    return 0;
}

static string PartsFile()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        string path = Path.Combine(dir.FullName, "mods/ooo-rovers/assets/Content/rover-parts.json");
        if (File.Exists(path)) return path;
    }
    throw new FileNotFoundException("rover-parts.json");
}

// Sinkage, pull, torque and patch against slip for one wheel on one soil: CSV on stdout, one SVG beside it.
static int WheelCommand(string[] args)
{
    var wheel = LabWheels.Find(args[1]);
    var soil = LabWheels.FindSoil(args[2]);
    if (wheel is null || soil is null)
    {
        Console.Error.WriteLine($"unknown wheel or soil: {args[1]} {args[2]}");
        return 2;
    }
    float gravity = LabWheels.Gravity(soil);
    float load = LabWheels.TypicalMass(wheel) * gravity;
    string outDir = "rovers-lab-out";
    for (int i = 3; i + 1 < args.Length; i += 2)
    {
        if (args[i] == "--load") load = float.Parse(args[i + 1], CultureInfo.InvariantCulture);
        else if (args[i] == "--out") outDir = args[i + 1];
    }

    var standing = new WheelRig(wheel, soil, gravity, load).Settle();
    var towed = new WheelRig(wheel, soil, gravity, load) { FreeSpin = true, Speed = 0.5f, Spin = 0.5f / wheel.Radius };
    float resistance = 0;
    for (int i = 0; i < 1500; i++)
    {
        towed.Step(0.002f);
        if (i >= 1000) resistance -= Vector3.Dot(towed.Last.Force, WheelRig.Forward) / 500;
    }

    Console.WriteLine($"# {wheel.Id} on {soil.Id}, load {load:F1} N, g {gravity} m/s2");
    Console.WriteLine($"# standing: sinkage {standing.Sinkage * 1000:F2} mm, mean pressure {standing.MeanPressure / 1000:F2} kPa, " +
                      $"contact {standing.ContactLength * 1000:F0} mm");
    Console.WriteLine($"# towed at 0.5 m/s: resistance {resistance:F2} N = {resistance / load:F3} of the load");
    Console.WriteLine("slip,pull_N,pull_over_load,torque_Nm,torque_over_load_radius,sinkage_mm,contact_mm,mean_pressure_kPa");

    var slips = new List<double>();
    var pull = new List<double>();
    var torque = new List<double>();
    var sinkage = new List<double>();
    for (int i = -6; i <= 18; i++)
    {
        float slip = i * 0.05f;
        var run = new WheelRig(wheel, soil, gravity, load).RunSteady(slip, 0.5f, 3f);
        slips.Add(slip);
        pull.Add(run.Pull / load);
        torque.Add(run.Torque / (load * wheel.Radius));
        sinkage.Add(run.Sinkage / (0.1 * wheel.Radius));
        Console.WriteLine($"{slip:F2},{run.Pull:F3},{run.Pull / load:F4},{run.Torque:F3},{run.Torque / (load * wheel.Radius):F4}," +
                          $"{run.Sinkage * 1000:F2},{run.ContactLength * 1000:F1},{run.MeanPressure / 1000:F3}");
    }

    Directory.CreateDirectory(outDir);
    string path = Path.Combine(outDir, $"{wheel.Id}-{soil.Id}.svg");
    File.WriteAllText(path, Svg.LineChart($"{wheel.Id} on {soil.Id}, {load:F0} N, towed {resistance / load:F3}", "slip",
        [.. slips], [("pull / load", [.. pull]), ("torque / (load R)", [.. torque]), ("sinkage / (0.1 R)", [.. sinkage])], -0.6, 1.2));
    Console.Error.WriteLine($"wrote {path}");
    return 0;
}

// Pulling away from rest on level ground with the set speed ramped as W (or Shift+W) ramps it, up to 80 % of the top
// speed: per rover and soil, with the aids on and off, the time over 50 % slip after the first 0.2 s and the speed
// after 8 s.
static int SlipCommand(string[] args)
{
    bool fast = args.Contains("--fast");
    foreach (var design in Rovers(Option(args, "--rover")))
    foreach (string body in new[] { "luna", "mars", "earth" })
    foreach (var aids in new[] { DriveAids.All, DriveAids.None })
    {
        var run = CourseRunner.PullAway(design, body, aids, fast);
        Console.WriteLine($"{design.Name,-13} {body,-6} {(aids == DriveAids.All ? "limit" : "off"),-6} moving at {run.Moving,5:F2} s  " +
            $"over 50 % slip {run.Over50,4:F2} s  worst {run.Worst,5:P0}  1 s: {run.At1,4:F2}  8 s: {run.At8,5:F2} of {run.Set:F2} m/s");
    }
    return 0;
}
