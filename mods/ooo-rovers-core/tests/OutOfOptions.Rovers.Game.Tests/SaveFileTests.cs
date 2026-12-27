using MeowSci.OutOfOptions.Rovers.Lab;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>ooo-rovers-core.json beside a save (integration.md, "Saving").</summary>
internal static class SaveFileTests
{
    public static readonly (string, Action)[] All =
    [
        ("Save file: round trip, schema 1 read, newer schema not used, damaged file gives defaults and one problem", Round_trip),
        ("Save file: Car is per rover, missing or unrecognized drive mode uses Car", Drive_modes),
        ("Save file: keep only a newer sidecar across directory replacement", Newer_file),
        ("Save file: suspension shape and spring limits are checked before waking", Suspension_limits),
        ("Save file: raised and lowered Haulers keep their spring adjustments through a brake-only wake", Suspension_wake),
    ];

    private static void Suspension_limits()
    {
        var rig = ReadyMade.Hauler().Build(1.62f, []);
        var solver = new RoverSolver(rig, Soils.Luna);
        var saved = new RoverSaved("Test", true, 0, 0, 1, 0, Joints: [0.03f, 0, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0],
            RideOffsets: [-100, 100, float.NaN, float.PositiveInfinity, 0.03f, -0.02f]);
        Check.True(!(saved with { RideOffsets = [0] }).RestoreJoints(solver), "wrong offset count refused");
        Check.True(!(saved with { Joints = [0] }).RestoreJoints(solver), "wrong joint count refused");
        Check.True(solver.State.Q[0] == 0 && solver.State.Steer[0] == 0 && solver.Drive.RideOffset[0] == 0, "no partial restore");
        Check.True(saved.RestoreJoints(solver), "matching shape accepted");
        Check.True(solver.Drive.RideOffset.SequenceEqual([rig.Coords[0].Min / 2, rig.Coords[1].Max / 2, 0, 0, 0.03f, -0.02f]),
            "travel bounded per spring and non-finite values ignored");

        var old = RoverSaveFile.Read("""
            {"schema":1,"rovers":{"vehicles":[{"vehicle":"Old","rideHeight":1,"joints":[0.03,0,0,0,0,0,0.1,0,0,0,0,0]}]}}
            """, out _, out _)["Old"];
        var fresh = new RoverSolver(rig, Soils.Luna);
        Check.True(old.RideOffsets == null && old.RestoreJoints(fresh), "older joints still restore");
        Check.True(fresh.State.Q[0] == 0.03f && fresh.State.Steer[0] == 0.1f && fresh.Drive.RideOffset.All(v => v == 0),
            "older saves keep the initial spring offsets");

        var coords = rig.Coords.ToArray();
        coords[0] = coords[0] with { Min = 0.01f };
        coords[1] = coords[1] with { Max = -0.01f };
        coords[4] = coords[4] with { Locked = true };
        coords[5] = coords[5] with { Spring = 0 };
        var custom = new RoverSolver(RoverRig.Create(rig.Joints.ToArray(), coords, rig.Wheels.ToArray(),
            rig.TotalMass, rig.TotalInertia, []), Soils.Luna);
        Check.True(saved.RestoreJoints(custom) && custom.Drive.RideOffset.All(v => v == 0),
            "one-sided travel includes neutral, locked and springless joints stay neutral");
    }

    private static void Suspension_wake()
    {
        const float gravity = 1.62f;
        var rig = ReadyMade.Hauler().Build(gravity, []);
        LabHost NewHost() => new(new RoverSolver(rig, Soils.Luna), (_, _) => 0, [], gravity);
        foreach (float height in new[] { 1f, -1f })
        {
            var parked = NewHost();
            parked.Place(0, 0, 0);
            var brake = new DriveCommand(0, 1, 0, 0, 0, height, 0, 0.6f, DriveAids.All, 0);
            for (int t = 0; t < 180; t++) parked.Step(brake with { RideHeight = 0 });
            for (int t = 1; t <= 360; t++)
            {
                parked.Step(brake);
                if (t != 15 && t != 360) continue;
                RoverSolver solver = parked.Solver;
                var save = new RoverSaved("Hauler", true, 0, 0, height, 0,
                    Joints: [.. solver.State.Q, .. solver.State.Steer], RideOffsets: [.. solver.Drive.RideOffset]);
                var read = RoverSaveFile.Read(RoverSaveFile.Write([save]), out _, out _)["Hauler"];
                var wake = NewHost();
                wake.Position = parked.Position;
                wake.Orientation = parked.Orientation;
                Check.True(read.RestoreJoints(wake.Solver), "restored the same shape");
                Check.True(wake.Solver.Drive.RideOffset.SequenceEqual(solver.Drive.RideOffset), "kept actual offsets even during adjustment");
                Check.Near("spring energy at reload", wake.Solver.SpringEnergy(), solver.SpringEnergy(), 1e-6);
                if (t == 15) continue;

                float peak = 0, travel = 0;
                for (int i = 0; i < 150; i++)
                {
                    wake.Step(brake);
                    peak = MathF.Max(peak, wake.Velocity.Length());
                    travel = MathF.Max(travel, MathF.Abs(wake.Position.X - parked.Position.X));
                }
                Console.WriteLine($"     Hauler ride {height}: peak wake speed {peak:F4} m/s, vertical travel {travel:F4} m");
                Check.True(parked.Failures == 0 && wake.Failures == 0, "no solver faults");
                Check.Below("brake-only wake speed", peak, 0.05);
                Check.Below("vertical travel", travel, 0.05);
            }
        }
    }

    private static void Newer_file()
    {
        var directory = Directory.CreateTempSubdirectory();
        string path = Path.Combine(directory.FullName, RoverSaveFile.FileName);
        try
        {
            Check.True(RoverSaveFile.PreserveNewer(directory.FullName) == null, "missing");
            foreach (string text in new[] { RoverSaveFile.Write([]), "{", "[]", """{"schema":"bad"}""" })
            {
                File.WriteAllText(path, text);
                Check.True(RoverSaveFile.PreserveNewer(directory.FullName) == null, "supported or damaged");
            }
            File.WriteAllText(path, """{ "schema": 99, "extra": [42] }""", System.Text.Encoding.UTF8);
            byte[] original = File.ReadAllBytes(path);
            byte[]? saved = RoverSaveFile.PreserveNewer(directory.FullName);
            File.Delete(path);
            Check.True(saved != null && original.SequenceEqual(saved), "future payload survives byte for byte");
        }
        finally
        {
            File.Delete(path);
            directory.Delete();
        }
    }

    private static void Drive_modes()
    {
        RoverSaved car = new("Car", true, 0, 0, 0, 0, DriveMode: DriveMode.Car);
        RoverSaved sticky = new("Sticky", true, 0, 1.2f, 0, 0, DriveMode: DriveMode.Sticky);
        var read = RoverSaveFile.Read(RoverSaveFile.Write([car, sticky]), out _, out _);
        Check.True(read["Car"] == car && read["Sticky"] == sticky, "two different modes round trip");
        read = RoverSaveFile.Read("""
            {"schema":1,"rovers":{"vehicles":[
                {"vehicle":"Old","setSpeed":1.2},
                {"vehicle":"Other","driveMode":"unknown"},
                {"vehicle":"Invalid","driveMode":9}
            ]}}
            """, out _, out _);
        Check.True(read.Count == 3 && read.Values.All(r => r.DriveMode == DriveMode.Car), "missing and unknown use Car");
        Check.True(read["Old"].SetSpeed == 1.2f, "old target is preserved");
    }

    private static void Round_trip()
    {
        RoverSaved a = new("Rover A", false, 1.5f, 0.75f, -0.5f, 123.25), b = new("Rover B", true, 0, -1, 0, 0);
        string text = RoverSaveFile.Write([a, b]);
        var read = RoverSaveFile.Read(text, out bool newer, out string? problem);
        Check.True(!newer && problem == null && read.Count == 2, "read back two");
        Check.True(read["Rover A"] == a && read["Rover B"] == b, "the same values");
        read = RoverSaveFile.Read(text.Replace("\"schema\": 1", "\"schema\": 2"), out newer, out problem);
        Check.True(newer && read.Count == 0 && problem == null, "a newer schema is not used");
        foreach (string bad in new[] { "{", "", "[]", "{\"schema\": 1}", "{\"schema\": \"x\"}" })
        {
            read = RoverSaveFile.Read(bad, out newer, out problem);
            Check.True(!newer && read.Count == 0 && problem != null, $"damaged '{bad}' gives defaults and a problem");
        }
        read = RoverSaveFile.Read("{\"schema\":1,\"rovers\":{\"vehicles\":[{\"vehicle\":\"X\",\"rideHeight\":9}]}}", out _, out _);
        Check.True(read["X"].RideHeight == 1 && read["X"].Power, "out of range brought in, defaults for the rest");
    }
}
