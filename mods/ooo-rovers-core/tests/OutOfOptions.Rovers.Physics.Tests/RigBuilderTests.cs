using System.Numerics;
using System.Text;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>
/// The part catalogue and the rig builder (docs/rovers/parts.md, "Rules"): a rover is built from parts on any body,
/// and only the core says where forward is.
/// </summary>
internal static class RigBuilderTests
{
    public static readonly (string, Action)[] All =
    [
        ("Catalogue_reads_every_part_and_refuses_doubles", Catalogue_reads_every_part_and_refuses_doubles),
        ("Ready_made_rovers_build_cleanly", Ready_made_rovers_build_cleanly),
        ("Scaled_parts_keep_geometry_and_physical_ratings_consistent", Scaled_parts_keep_geometry_and_physical_ratings_consistent),
        ("Same_wheels_on_a_foreign_body_give_the_same_rig", Same_wheels_on_a_foreign_body_give_the_same_rig),
        ("Forward_follows_the_core_at_any_angle", Forward_follows_the_core_at_any_angle),
        ("Suspension_tilted_on_a_round_tank_still_works", Suspension_tilted_on_a_round_tank_still_works),
        ("No_core_rolls_but_does_not_drive", No_core_rolls_but_does_not_drive),
        ("Second_core_can_be_chosen", Second_core_can_be_chosen),
        ("Rocker_bogies_on_different_parts_still_pair", Rocker_bogies_on_different_parts_still_pair),
    ];

    private const string P = LabParts.Prefix;

    private static void Scaled_parts_keep_geometry_and_physical_ratings_consistent()
    {
        foreach (Design design in new[] { ReadyMade.MoonBuggy(), ReadyMade.Surveyor() })
        {
            RoverRig original = Rig(design);
            foreach (float scale in new[] { 0.5f, 1.5f, 2f })
            {
                float volume = scale * scale * scale;
                var scaled = design with
                {
                    Parts = design.Parts.Select(p => p with { Position = p.Position * scale, Scale = scale }).ToArray(),
                    Mass = design.Mass * volume, Inertia = design.Inertia * (volume * scale * scale),
                    CentreOfMass = design.CentreOfMass * scale,
                };
                RoverRig rig = Rig(scaled);
                Check.True(rig.WheelCount == original.WheelCount && rig.JointCount == original.JointCount, "same mechanism");
                for (int i = 0; i < rig.WheelCount; i++)
                {
                    var a = original.Wheels[i]; var b = rig.Wheels[i];
                    Check.Near("hub", Vector3.Distance(b.Hub, a.Hub * scale), 0, 1e-5);
                    Check.Near("steering pivot", Vector3.Distance(b.SteerPivot, a.SteerPivot * scale), 0, 1e-5);
                    Check.Near("radius", b.Wheel.Radius, a.Wheel.Radius * scale, 1e-5);
                    Check.Near("width", b.Wheel.Width, a.Wheel.Width * scale, 1e-5);
                    Check.Near("crown", b.Wheel.CrownDrop, a.Wheel.CrownDrop * scale, 1e-5);
                    Check.Near("grouser height", b.Wheel.GrouserHeight, a.Wheel.GrouserHeight * scale, 1e-5);
                    Check.Near("stop travel", b.Wheel.StopTravel, a.Wheel.StopTravel * scale, 1e-5);
                    Check.Near("wheel mass", b.Wheel.Mass, a.Wheel.Mass * volume, 1e-4);
                    Check.Near("spin inertia", b.Wheel.SpinInertia, a.Wheel.SpinInertia * volume * scale * scale, 1e-4);
                    Check.Near("radial stiffness", b.Wheel.RadialStiffness, a.Wheel.RadialStiffness * scale, 0.01);
                    Check.Near("stop stiffness", b.Wheel.StopStiffness, a.Wheel.StopStiffness * scale, 0.01);
                    Check.Near("motor mass", b.MotorMass, a.MotorMass * volume, 1e-4);
                    Check.Near("motor torque", b.Motor!.StallTorque, a.Motor!.StallTorque * volume, 0.01);
                    Check.Near("motor power", b.Motor.PeakPower, a.Motor.PeakPower * volume, 0.1);
                    Check.Near("motor brake", b.Motor.BrakeTorque, a.Motor.BrakeTorque * volume, 0.01);
                    Check.Near("motor copper loss", b.Motor.CopperLoss, a.Motor.CopperLoss / volume, 1e-6);
                    Check.Near("RPM", b.Motor.NoLoadSpeed, a.Motor.NoLoadSpeed, 1e-6);
                    Check.Near("steer limit", b.SteerLimit, a.SteerLimit, 1e-6);
                    Check.True(ReferenceEquals(rig.Wheels[0].Wheel, b.Wheel), "equal-sized wheels share their specification");
                }
                for (int j = 0; j < rig.JointCount; j++)
                {
                    Check.Near("suspension pivot", Vector3.Distance(rig.Joints[j].Pivot, original.Joints[j].Pivot * scale), 0, 1e-5);
                    Check.Near("link centre", Vector3.Distance(rig.Joints[j].MassCentre, original.Joints[j].MassCentre * scale), 0, 1e-5);
                    Check.Near("link mass", rig.Joints[j].Mass, original.Joints[j].Mass * volume, 1e-4);
                }
                for (int c = 0; c < rig.CoordCount; c++)
                {
                    Check.Near("droop angle", rig.Coords[c].Min, original.Coords[c].Min, 1e-5);
                    Check.Near("bump angle", rig.Coords[c].Max, original.Coords[c].Max, 1e-5);
                }
            }
        }
    }

    private static void Catalogue_reads_every_part_and_refuses_doubles()
    {
        var c = LabParts.Catalogue;
        Check.True(c.Wheel(P + "WheelMesh") is { Radius: 0.409f }, "the Mesh wheel is read");
        Check.True(c.Motor(P + "MotorXL") is not null && c.MotorMass(P + "MotorXL") == 24, "Motor XL and its mass");
        Check.True(c.Suspension(P + "CornerL") is { Kind: SuspensionKind.Corner, HubConnector: "Hub" }, "Corner L");
        Check.True(c.Suspension(P + "RockerBogieMLeft") is { Kind: SuspensionKind.RockerBogie, Left: true, Size: "M" }, "Rocker-bogie M left");
        Check.True(c.IsCore(P + "CoreS") && !c.IsCore(P + "BatteryS"), "cores are known as cores");
        Check.True(c.Wheel("OutOfOptions_Rover_Nothing") is null && c.Mass("") == 0, "unknown parts are not there");

        // Other files: a known part again, a part twice in one file, a null entry, absurd numbers, an unreadable file
        // and a stream that fails: each skipped with a problem, the good parts kept, nothing thrown.
        string extra = """
            { "schema": 1,
              "wheels": { "OutOfOptions_Rover_WheelMesh": { "radius": 0.3, "width": 0.2, "mass": 3, "spinInertia": 0.2, "radialStiffness": 50000 },
                          "Other_Wheel": { "radius": 0.3, "width": 0.2, "mass": 3, "spinInertia": 0.2, "radialStiffness": 50000, "rockGrip": 0.6 },
                          "Other_Wheel": { "radius": 0.5, "width": 0.2, "mass": 3, "spinInertia": 0.2, "radialStiffness": 50000 },
                          "Other_Null": null,
                          "Other_Broken": { "radius": -1, "width": 0.2, "mass": 3, "spinInertia": 0.2, "radialStiffness": 50000 },
                          "Other_Huge": { "radius": 50, "width": 0.2, "mass": 3, "spinInertia": 0.2, "radialStiffness": 50000 },
                          "Other_Flywheel": { "radius": 0.3, "width": 0.2, "mass": 3, "spinInertia": 9, "radialStiffness": 50000 } },
              "motors": { "Other_Motor": { "stallTorque": 20, "peakPower": 100, "noLoadSpeed": 10, "efficiency": 1.5, "mass": 1 } },
              "suspensions": { "Other_Corner": { "kind": "corner", "mass": 5, "hub": [0, 0.3, 0], "pivot": [0, 0, 0], "pivotAxis": [0, 0, 1],
                  "travelUp": 0.1, "travelDown": 0.1, "wheelRateMin": 1000, "wheelRateMax": 2000, "dampingBump": 0.3, "dampingRebound": 0.5,
                  "steerMax": 3.0, "steerRate": 1, "steerPivot": [0, 0.3, 0], "massMoving": 2, "massCentreMoving": [0, 0.2, 0] } },
              "cores": null }
            """;
        var problems = new List<string>();
        using var first = File.OpenRead(PartsPath());
        using var second = new MemoryStream(Encoding.UTF8.GetBytes(extra));
        using var bad = new MemoryStream(Encoding.UTF8.GetBytes("{ not json"));
        var both = PartCatalogue.Load([("rover-parts.json", first), ("other.json", second), ("bad.json", bad), ("failing.json", new FailingStream()),
            ("missing.json", null!), ("list.json", new MemoryStream(Encoding.UTF8.GetBytes("[1, 2]")))], problems);
        foreach (string problem in problems) Console.WriteLine($"     problem: {problem}");
        Check.True(both.Wheel(P + "WheelMesh")!.Radius == 0.409f, "the first listing of a part stays");
        Check.True(both.Wheel("Other_Wheel") is { Radius: 0.3f }, "another system's wheel joins in, its first entry");
        foreach (string id in new[] { "Other_Null", "Other_Broken", "Other_Huge", "Other_Flywheel" })
            Check.True(both.Wheel(id) is null, $"{id} is refused");
        Check.True(both.Motor("Other_Motor") is null, "a motor with an efficiency over 1 is refused");
        Check.True(both.Suspension("Other_Corner") is null, "a corner that steers past 90 degrees is refused");
        Check.True(both.Count == LabParts.Catalogue.Count + 1, $"only the good wheel joins ({both.Count - LabParts.Catalogue.Count})");
        Check.True(problems.Count == 12, $"twelve problems reported ({problems.Count})");
        Check.True(both.Wheel(null) is null && !both.IsCore(null) && both.Mass(null) == 0, "a null id is an unknown part");

        // A null part id in a craft counts as a part we do not know.
        var hauler = ReadyMade.Hauler();
        var parts = hauler.Parts.ToArray();
        parts[0] = parts[0] with { PartId = null! };
        Same("Hauler with a null id on its frame", Rig(hauler), Rig(hauler with { Parts = parts }));
    }

    /// <summary>A file whose every read fails, as a file on a disk that went away.</summary>
    private sealed class FailingStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("the disk went away");
        public override int Read(Span<byte> buffer) => throw new IOException("the disk went away");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => throw new IOException("the disk went away");
    }

    private static string PartsPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "mods/ooo-rovers/assets/Content/rover-parts.json");
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException("rover-parts.json");
    }

    private static void Ready_made_rovers_build_cleanly()
    {
        foreach (var design in ReadyMade.All)
        {
            var warnings = new List<string>();
            var rig = design.Build(9.81f, warnings);
            Console.WriteLine($"     {design.Name}: {design.Mass:F0} kg, {rig.WheelCount} wheels, {rig.FreeCoords} free coordinates, " +
                $"{rig.JointCount} joints{(warnings.Count > 0 ? ", " + string.Join("; ", warnings) : "")}");
            Check.True(warnings.Count == 0, $"{design.Name} builds without warnings");
            int wheels = design.Name is "Scout" or "Surveyor" or "Hauler" ? 6 : 4;
            Check.True(rig.WheelCount == wheels, $"{design.Name} has {wheels} wheels");
            foreach (var w in rig.Wheels)
            {
                Check.True(w.Motor is not null, $"{design.Name}: every wheel has its motor");
                Check.True(MathF.Abs(MathF.Abs(w.Axle.Y) - 1) < 1e-4f && MathF.Sign(w.Axle.Y) == MathF.Sign(w.Hub.Y), $"{design.Name}: axles point outboard");
            }
        }
    }

    private static void Same_wheels_on_a_foreign_body_give_the_same_rig()
    {
        var hauler = ReadyMade.Hauler();
        var reference = Rig(hauler);

        // The frame is a stock part now.
        var parts = hauler.Parts.ToArray();
        parts[0] = parts[0] with { PartId = "" };
        Same("Hauler on a stock body", reference, Rig(hauler with { Parts = parts }));

        // Every corner hangs on a stock strut of its own instead of the frame.
        var list = hauler.Parts.ToList();
        foreach (var corner in hauler.Parts.Where(p => p.PartId == P + "CornerL"))
        {
            int strut = list.Count;
            list.Add(new PlacedPart(strut, 0, "", "", corner.Position - new Vector3(0, MathF.Sign(corner.Position.Y) * 0.1f, 0), Quaternion.Identity));
            list[corner.Index] = corner with { Parent = strut };
        }
        Same("Hauler with corners on struts", reference, Rig(hauler with { Parts = [.. list] }));
    }

    private static void Forward_follows_the_core_at_any_angle()
    {
        foreach (var design in new[] { ReadyMade.Hauler(), ReadyMade.TankCrawler(), ReadyMade.Surveyor() })
        {
            var reference = Rig(design);
            foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            {
                // The whole craft turned in the vehicle's own frame, core with it: the stack axis points anywhere.
                var turn = Quaternion.CreateFromAxisAngle(axis, MathF.PI / 2);
                var m = Matrix4x4.CreateFromQuaternion(turn);
                var turned = design with
                {
                    Parts = [.. design.Parts.Select(p => p with { Position = Vector3.Transform(p.Position, turn), Orientation = turn * p.Orientation })],
                    CentreOfMass = Vector3.Transform(design.CentreOfMass, turn),
                    Inertia = Matrix4x4.Transpose(m) * design.Inertia * m,
                };
                Same($"{design.Name} turned about {axis}", reference, Rig(turned));

                // The body part alone turned on its place: its own axes do not matter.
                var parts = design.Parts.ToArray();
                parts[0] = parts[0] with { Orientation = turn * parts[0].Orientation };
                Same($"{design.Name} with its body turned about {axis}", reference, Rig(design with { Parts = parts }));
            }

            // The core turned round on the craft: forward and right swap sides.
            var back = design.Parts.ToArray();
            int core = Array.FindIndex(back, p => LabParts.Catalogue.IsCore(p.PartId));
            back[core] = back[core] with { Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI) * back[core].Orientation };
            var reversed = Rig(design with { Parts = back });
            for (int i = 0; i < reference.WheelCount; i++)
            {
                Vector3 a = reference.Wheels[i].Hub, b = reversed.Wheels[i].Hub;
                Check.Below($"{design.Name}, core turned round: wheel {i} mirrored (m)", Vector3.Distance(new Vector3(a.X, -a.Y, -a.Z), b), 1e-4);
            }
        }
        // And it drives where the core points: the Hauler with its core turned round goes the other way along the frame.
        var hauler = ReadyMade.Hauler();
        var turnedParts = hauler.Parts.ToArray();
        int k = Array.FindIndex(turnedParts, p => LabParts.Catalogue.IsCore(p.PartId));
        turnedParts[k] = turnedParts[k] with { Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI) };
        var solver = new RoverSolver(Rig(hauler with { Parts = turnedParts }), Soils.Luna);
        var host = new LabHost(solver, (_, _) => 0, [], 1.62f);
        host.Place(0, 0, 0);
        var command = new DriveCommand(1, 0, 0, 0, 0, 0, 0, 1, DriveAids.All);
        for (int s = 0; s < 120; s++) host.Step(command);
        Console.WriteLine($"     Hauler with its core turned round, 2 s of throttle: moved {host.Position.Z:F2} m along the rover's forward");
        Check.Above("distance along the core's forward (m)", host.Position.Z, 0.5);
    }

    private static void Suspension_tilted_on_a_round_tank_still_works()
    {
        // Corners straight on the tank's round side, 20 degrees below its widest line, so they lean out and down.
        var design = ReadyMade.TankCrawler();
        var parts = design.Parts.ToList();
        float tilt = 20 * MathF.PI / 180;
        foreach (var corner in design.Parts.Where(p => p.PartId == P + "CornerL"))
        {
            int side = MathF.Sign(corner.Position.Y);
            var lean = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * tilt);   // outboard turns down
            var at = new Vector3(-0.625f * MathF.Sin(tilt), side * 0.625f * MathF.Cos(tilt), corner.Position.Z);
            // The corner and everything on it move and lean together about the corner's mount.
            foreach (int index in Subtree(design.Parts, corner.Index))
            {
                var p = parts[index];
                Vector3 local = p.Position - corner.Position;
                parts[index] = p with { Position = at + Vector3.Transform(local, lean), Orientation = lean * p.Orientation, Parent = index == corner.Index ? 0 : p.Parent };
            }
        }
        var tilted = design with { Parts = [.. parts] };
        var warnings = new List<string>();
        var rig = tilted.Build(1.62f, warnings);
        Check.True(warnings.Count == 0, "builds without warnings: " + string.Join("; ", warnings));
        Check.True(rig.FreeCoords == 4, $"four corners move ({rig.FreeCoords})");

        var solver = new RoverSolver(rig, Soils.Luna);
        var host = new LabHost(solver, (_, _) => 0, [], 1.62f);
        host.Place(0, 0, 0, gap: 0.05f);
        var hold = new DriveCommand(0, 1, 0, 0, 0, 0, 0, 1, DriveAids.All);
        for (int s = 0; s < 300; s++) host.Step(hold);
        float worst = 0;
        for (int c = 0; c < rig.CoordCount; c++) worst = MathF.Max(worst, MathF.Max(solver.State.Q[c] - rig.Coords[c].Max, rig.Coords[c].Min - solver.State.Q[c]));
        var loads = host.Report.Wheels.Select(w => w.Load).ToArray();
        Console.WriteLine($"     corners leaning 20 degrees: loads {string.Join(" ", loads.Select(l => l.ToString("F0")))} N, arms at " +
            $"{string.Join(" ", solver.State.Q.Select(q => (q * 180 / MathF.PI).ToString("F1")))} deg, speed {host.Velocity.Length() * 1000:F1} mm/s");
        Check.True(host.Report.WheelsTouching == 4, "stands on four wheels");
        Check.Below("speed after 5 s (m/s)", host.Velocity.Length(), 0.01);
        Check.Below("past the travel (rad)", worst, 1e-6);
        Check.Below("arms rest near where they are drawn (rad)", solver.State.Q.Max(MathF.Abs), 0.15);
        var go = new DriveCommand(1, 0, 0, 0, 0, 0, 0, 1, DriveAids.All);
        float start = host.Position.Z;
        for (int s = 0; s < 180; s++) host.Step(go);
        Check.Above("drives forward in 3 s (m)", host.Position.Z - start, 1);
    }

    private static IEnumerable<int> Subtree(PlacedPart[] parts, int root)
    {
        yield return root;
        foreach (var child in parts.Where(p => p.Parent == root))
            foreach (int k in Subtree(parts, child.Index)) yield return k;
    }

    private static void No_core_rolls_but_does_not_drive()
    {
        var hauler = ReadyMade.Hauler();
        var parts = hauler.Parts.Select(p => LabParts.Catalogue.IsCore(p.PartId) ? p with { PartId = "" } : p).ToArray();
        var warnings = new List<string>();
        var rig = (hauler with { Parts = parts }).Build(1.62f, warnings);
        Check.True(warnings.Any(w => w.Contains("No rover core")), "the builder says the core is missing");
        foreach (var w in rig.Wheels) Check.True(w.Motor is null && w.SteerLimit == 0, "no wheel drives or steers");

        var solver = new RoverSolver(rig, Soils.Luna);
        var host = new LabHost(solver, (_, _) => 0, [], 1.62f);
        host.Place(0, 0, 0);
        var full = new DriveCommand(1, 0, 1, 0, 0, 0, 0, 1, DriveAids.All);
        for (int s = 0; s < 180; s++) host.Step(full);
        float stood = host.Position.Z;
        host.Place(0, 0, 1.0f);
        for (int s = 0; s < 180; s++) host.Step(full);
        Console.WriteLine($"     no core: full throttle moved it {stood * 1000:F1} mm in 3 s; pushed at 1 m/s it rolled {host.Position.Z:F2} m");
        Check.Below("moved by its own throttle (m)", MathF.Abs(stood), 0.05);
        Check.Above("rolled when pushed (m)", host.Position.Z, 1.5);
    }

    private static void Second_core_can_be_chosen()
    {
        var hauler = ReadyMade.Hauler();
        var reference = Rig(hauler);
        var list = hauler.Parts.ToList();
        // A second core at the back, facing backward.
        list.Add(new PlacedPart(list.Count, 0, "", P + "CoreM", new Vector3(0.08f, 0, 1.3f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI)));
        var two = hauler with { Parts = [.. list] };
        Same("first core counts", reference, Rig(two));
        var warnings = new List<string>();
        var second = two.Build(1.62f, warnings, core: list.Count - 1);
        for (int i = 0; i < reference.WheelCount; i++)
        {
            Vector3 a = reference.Wheels[i].Hub, b = second.Wheels[i].Hub;
            Check.Below($"second core: wheel {i} seen from the other end (m)", Vector3.Distance(new Vector3(a.X, -a.Y, -a.Z), b), 1e-4);
        }
    }

    private static void Rocker_bogies_on_different_parts_still_pair()
    {
        var surveyor = ReadyMade.Surveyor();
        var list = surveyor.Parts.ToList();
        var left = list.First(p => p.PartId == P + "RockerBogieMLeft");
        // The left one now hangs on a stock plate on the body's side, the right one on the body itself.
        int plate = list.Count;
        list.Add(new PlacedPart(plate, 0, "", "", left.Position + new Vector3(0, 0.02f, 0), Quaternion.Identity));
        list[left.Index] = left with { Parent = plate };
        var rig = Rig(surveyor with { Parts = [.. list] });
        Check.True(!rig.Coords[0].Locked, "the differential moves");
        var rockers = rig.Joints.ToArray().Where(j => j.Parent < 0 && j.Coord == 0).ToArray();
        Check.True(rockers.Length == 2 && rockers[0].Factor == -rockers[1].Factor, "both rockers on it, turning opposite ways");

        // Moved 0.4 m along, it is too far to be a partner: each side holds its rocker level.
        list[left.Index] = list[left.Index] with { Position = left.Position + new Vector3(0, 0, 0.4f) };
        var warnings = new List<string>();
        var apart = (surveyor with { Parts = [.. list] }).Build(3.71f, warnings);
        Check.True(warnings.Count(w => w.Contains("no partner")) == 2, "both sides say they have no partner");
        Check.True(apart.Coords.ToArray().Count(c => c.Locked) == 2, "two locked rockers");
    }

    private static RoverRig Rig(Design design)
    {
        var warnings = new List<string>();
        var rig = design.Build(1.62f, warnings);
        if (warnings.Count > 0) throw new CheckFailed($"{design.Name}: {string.Join("; ", warnings)}");
        return rig;
    }

    /// <summary>Two rigs are the same mechanism: joints, coordinates, wheels and masses, to 0.1 mm and 1e-4 relative.</summary>
    private static void Same(string what, RoverRig a, RoverRig b)
    {
        static bool Near(Vector3 x, Vector3 y) => Vector3.Distance(x, y) < 1e-4f;
        static bool Close(float x, float y) => MathF.Abs(x - y) <= 1e-4f * MathF.Max(1, MathF.Max(MathF.Abs(x), MathF.Abs(y)));
        Check.True(a.JointCount == b.JointCount && a.CoordCount == b.CoordCount && a.WheelCount == b.WheelCount, $"{what}: same counts");
        for (int j = 0; j < a.JointCount; j++)
        {
            var x = a.Joints[j];
            var y = b.Joints[j];
            Check.True(x.Parent == y.Parent && x.Coord == y.Coord && x.Factor == y.Factor && Near(x.Pivot, y.Pivot) && Near(x.Axis, y.Axis)
                && Close(x.Mass, y.Mass) && Near(x.MassCentre, y.MassCentre), $"{what}: joint {j} the same ({x} against {y})");
        }
        for (int c = 0; c < a.CoordCount; c++)
        {
            var x = a.Coords[c];
            var y = b.Coords[c];
            Check.True(Close(x.Min, y.Min) && Close(x.Max, y.Max) && Close(x.Spring, y.Spring) && Close(x.FreeAngle, y.FreeAngle)
                && Close(x.BumpDamping, y.BumpDamping) && Close(x.Friction, y.Friction) && x.Locked == y.Locked, $"{what}: coordinate {c} the same ({x} against {y})");
        }
        for (int i = 0; i < a.WheelCount; i++)
        {
            var x = a.Wheels[i];
            var y = b.Wheels[i];
            Check.True(x.Joint == y.Joint && Near(x.Hub, y.Hub) && Near(x.Axle, y.Axle) && Near(x.SteerPivot, y.SteerPivot)
                && x.SteerLimit == y.SteerLimit && x.Motor == y.Motor && x.KeepsCamber == y.KeepsCamber, $"{what}: wheel {i} the same");
        }
        for (int r = 0; r < 3; r++)
        for (int c = 0; c < 3; c++)
            Check.True(Close(Element(a.TotalInertia, r, c), Element(b.TotalInertia, r, c)), $"{what}: inertia the same");
    }

    private static float Element(Matrix4x4 m, int r, int c) => (r * 4 + c) switch
    {
        0 => m.M11, 1 => m.M12, 2 => m.M13, 4 => m.M21, 5 => m.M22, 6 => m.M23, 8 => m.M31, 9 => m.M32, _ => m.M33,
    };
}
