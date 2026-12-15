using System.Globalization;
using System.Numerics;
using MeowSci.PreGame.Rovers.Lab;

// rovers-lab: headless tuning of the rover physics. See docs/rovers/testing.md.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

if (args.Length >= 3 && args[0] == "wheel") return WheelCommand(args);
Console.Error.WriteLine("usage: rovers-lab wheel <wheel> <soil> [--load N] [--out dir]");
Console.Error.WriteLine("  wheels: " + string.Join(", ", LabWheels.All.Select(w => w.Id)) + "; soils: luna, mars, earth");
return 2;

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
