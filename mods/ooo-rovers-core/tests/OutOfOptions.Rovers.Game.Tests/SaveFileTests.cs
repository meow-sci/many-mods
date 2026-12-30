using MeowSci.OutOfOptions.Rovers.Lab;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>Registered native XML payloads and solver wake behavior.</summary>
internal static class SaveFileTests
{
    public static readonly (string, Action)[] All =
    [
        ("Rover XML: invalid fields default or clamp independently", Invalid_controls),
        ("Rover XML: controls round trip and unknown drive modes use Car", Drive_modes),
        ("Save file: suspension shape and spring limits are checked before waking", Suspension_limits),
        ("Save file: raised and lowered Haulers keep their spring adjustments through a brake-only wake", Suspension_wake),
    ];

    private static void Suspension_limits()
    {
        var rig = ReadyMade.Hauler().Build(1.62f, []);
        var solver = new RoverSolver(rig, Soils.Luna);
        var saved = new RoverPoseXml { Layout = "rig", Joints = "0.03 0 0 0 0 0", Steering = "0.1 0 0 0 0 0", RideOffsets = "0" };
        Check.True(!saved.Restore(solver, "rig"), "wrong offset count refused");
        saved.RideOffsets = "-100 100 NaN Infinity 0.03 -0.02";
        Check.True(!saved.Restore(solver, "other"), "same shape but different layout refused");
        saved.Joints = "0";
        Check.True(!saved.Restore(solver, "rig"), "wrong joint count refused");
        saved.Joints = "0.03 0 0 0 0 0";
        saved.Steering = "0.1 0 0 0 0 bad";
        Check.True(!saved.Restore(solver, "rig"), "invalid steering refused");
        saved.Steering = "0.1 0 0 0 0 0";
        Check.True(solver.State.Q[0] == 0 && solver.State.Steer[0] == 0 && solver.Drive.RideOffset[0] == 0, "no partial restore");
        Check.True(saved.Restore(solver, "rig"), "matching shape accepted");
        Check.True(solver.Drive.RideOffset.SequenceEqual([rig.Coords[0].Min / 2, rig.Coords[1].Max / 2, 0, 0, 0.03f, -0.02f]),
            "travel bounded per spring and non-finite values ignored");

        var coords = rig.Coords.ToArray();
        coords[0] = coords[0] with { Min = 0.01f };
        coords[1] = coords[1] with { Max = -0.01f };
        coords[4] = coords[4] with { Locked = true };
        coords[5] = coords[5] with { Spring = 0 };
        var custom = new RoverSolver(RoverRig.Create(rig.Joints.ToArray(), coords, rig.Wheels.ToArray(),
            rig.TotalMass, rig.TotalInertia, []), Soils.Luna);
        Check.True(saved.Restore(custom, "rig") && custom.Drive.RideOffset.All(v => v == 0),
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
                var read = RoundTrip(RoverPoseXml.Capture(solver, "Hauler"));
                var wake = NewHost();
                wake.Position = parked.Position;
                wake.Orientation = parked.Orientation;
                Check.True(read.Restore(wake.Solver, "Hauler"), "restored the same shape");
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

    internal static T RoundTrip<T>(T data)
    {
        var serializer = new System.Xml.Serialization.XmlSerializer(typeof(T));
        using var writer = new StringWriter();
        serializer.Serialize(writer, data);
        using var reader = new StringReader(writer.ToString());
        return (T)serializer.Deserialize(reader)!;
    }

    private static void Drive_modes()
    {
        foreach (var mode in new[] { DriveMode.Car, DriveMode.Sticky })
        {
            var controls = RoverControls.Default with { Mode = mode, Power = false, SpeedLimit = 2.75f, RideHeight = -0.25f };
            Check.True(RoundTrip(RoverControlsXml.From(controls)).Read() == controls, "controls round trip");
        }
        foreach (var invalid in new string?[] { null, "unknown", "8" })
            Check.True(new RoverControlsXml { DriveMode = invalid }.Read().Mode == DriveMode.Car, "unknown mode uses Car");
    }

    private static void Invalid_controls()
    {
        var broken = new RoverControlsXml { SpeedLimit = "NaN", Power = "?", SteeringMode = "other", RideHeight = "-9",
            TractionLevel = "4", SteeringLevel = "-1", DownhillHold = "0" };
        Check.True(RoundTrip(broken).Read() == (RoverControls.Default with { RideHeight = -1, Assists = new(3, 0, false) }),
            "invalid fields default or clamp independently");
        Check.True(new RoverControlsXml { SpeedLimit = "123", RideHeight = "Infinity" }.Read()
            == (RoverControls.Default with { SpeedLimit = 100 }), "cap and reject non-finite values");
    }
}
