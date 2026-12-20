using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>
/// Rovers that lose parts drive on with what is left (docs/rovers/physics.md, "Hand-over"): a new solver for the new rig
/// takes over the surviving wheels' and coordinates' state, and the rig copes with whatever wheels remain.
/// </summary>
internal static class HandOverTests
{
    public static readonly (string, Action)[] All =
    [
        ("Hand_over_after_a_wheel_breaks_off_keeps_the_forces", Hand_over_after_a_wheel_breaks_off_keeps_the_forces),
        ("Hand_over_gains_no_energy", Hand_over_gains_no_energy),
        ("Rovers_drive_on_with_the_wheels_they_have_left", Rovers_drive_on_with_the_wheels_they_have_left),
    ];

    private const float MoonG = 1.62f;

    /// <summary>The rig less the wheels <paramref name="lost"/> (joints and coordinates kept), its mass less theirs.</summary>
    public static RoverRig Without(RoverRig rig, params int[] lost)
    {
        var wheels = new List<WheelMount>();
        float mass = rig.TotalMass;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            if (Array.IndexOf(lost, i) >= 0) mass -= rig.Wheels[i].Wheel.Mass + rig.Wheels[i].MotorMass;
            else wheels.Add(rig.Wheels[i]);
        }
        var warnings = new List<string>();
        return RoverRig.Create(rig.Joints.ToArray(), rig.Coords.ToArray(), wheels.ToArray(), mass, rig.TotalInertia, warnings);
    }

    private static int[] WheelMap(int count, int[] lost)
    {
        var map = new List<int>();
        for (int i = 0; i < count; i++)
            if (Array.IndexOf(lost, i) < 0) map.Add(i);
        return [.. map];
    }

    private static int[] Same(int count) => Enumerable.Range(0, count).ToArray();

    private static TestRun Driving(RoverRig rig, out float speed)
    {
        var run = new TestRun(new RoverSolver(rig, Soils.Luna), Ground.Flat, gravity: MoonG);
        run.Settle(0.01f);
        speed = 3;
        for (int s = 0; s < 60 * 6; s++) run.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, DriveAids.All, speed));
        return run;
    }

    /// <summary>
    /// A Hauler at 3 m/s on luna loses its middle left wheel. With the hand-over the surviving wheels' load and motor
    /// torque go on as they were (within the step-to-step change before it); started fresh they would jump.
    /// </summary>
    private static void Hand_over_after_a_wheel_breaks_off_keeps_the_forces()
    {
        int[] lost = [3];
        foreach (bool takeOver in new[] { true, false })
        {
            var rig = TestRovers.Hauler();
            var run = Driving(rig, out float speed);
            int n = rig.WheelCount;
            var load = new float[n];
            var torque = new float[n];
            float usualLoad = 0, usualTorque = 0, weight = rig.TotalMass * MoonG;
            for (int s = 0; s < 60; s++)
            {
                run.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, DriveAids.All, speed));
                for (int i = 0; i < n; i++)
                {
                    var w = run.Report.Wheels[i];
                    if (s > 0)
                    {
                        usualLoad = MathF.Max(usualLoad, MathF.Abs(w.Load - load[i]));
                        usualTorque = MathF.Max(usualTorque, MathF.Abs(w.Torque - torque[i]));
                    }
                    load[i] = w.Load;
                    torque[i] = w.Torque;
                }
            }
            var next = new RoverSolver(Without(rig, lost), Soils.Luna);
            int[] from = WheelMap(n, lost);
            if (takeOver) next.TakeOver(run.Solver, from, Same(rig.CoordCount));
            run.Swap(next);
            run.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, DriveAids.All, speed));
            float loadJump = 0, torqueJump = 0;
            for (int i = 0; i < from.Length; i++)
            {
                var w = run.Report.Wheels[i];
                loadJump = MathF.Max(loadJump, MathF.Abs(w.Load - load[from[i]]));
                torqueJump = MathF.Max(torqueJump, MathF.Abs(w.Torque - torque[from[i]]));
            }
            Console.WriteLine($"     {(takeOver ? "handed over" : "started fresh")}: survivors' load changed by {loadJump:F1} N, torque by {torqueJump:F2} N m " +
                $"in the step (before it at most {usualLoad:F1} N and {usualTorque:F2} N m a step; weight {weight:F0} N)");
            if (!takeOver) continue;
            Check.True(run.AllFinite && run.Failures == 0, "finite");
            Check.Below("survivors' load change at the hand-over (N)", loadJump, MathF.Max(3 * usualLoad, 0.02f * weight));
            Check.Below("survivors' torque change at the hand-over (N m)", torqueJump, MathF.Max(3 * usualTorque, 0.5f));
        }
    }

    /// <summary>A Hauler coasting at 3 m/s loses a wheel: the energy left never rises above what it had before.</summary>
    private static void Hand_over_gains_no_energy()
    {
        foreach (int[] lost in new[] { new[] { 3 }, new[] { 0, 1 }, new[] { 0, 2, 4 } })
        {
            var rig = TestRovers.Hauler();
            var run = Driving(rig, out _);
            for (int s = 0; s < 30; s++) run.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, DriveAids.None));
            double before = run.Energy();
            var next = new RoverSolver(Without(rig, lost), Soils.Luna);
            next.TakeOver(run.Solver, WheelMap(rig.WheelCount, lost), Same(rig.CoordCount));
            run.Swap(next);
            double worst = double.MinValue;
            for (int s = 0; s < 90; s++)
            {
                run.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, DriveAids.None));
                worst = Math.Max(worst, run.Energy() - before);
            }
            Console.WriteLine($"     wheels {string.Join(",", lost)} lost: energy at most {worst:F1} J above the {before:F0} J before");
            Check.True(run.AllFinite && run.Failures == 0, "finite");
            Check.Below($"energy rise after losing wheels {string.Join(",", lost)} (J)", worst, 0.002 * Math.Abs(before) + 1);
        }
    }

    /// <summary>
    /// What a broken rover can be left with: a wheel without a motor rolls along freely; wheels on one side only, two
    /// wheels or one wheel: driven for 6 s on luna, nothing throws and no step fails.
    /// </summary>
    private static void Rovers_drive_on_with_the_wheels_they_have_left()
    {
        var hauler = TestRovers.Hauler();
        var cases = new List<(string Name, RoverRig Rig)>();
        {
            var wheels = hauler.Wheels.ToArray();
            wheels[2] = wheels[2] with { Motor = null, MotorMass = 0 };
            cases.Add(("rear left wheel without its motor", RoverRig.Create(hauler.Joints.ToArray(), hauler.Coords.ToArray(), wheels,
                hauler.TotalMass, hauler.TotalInertia, [])));
        }
        cases.Add(("right side only", Without(hauler, 1, 3, 5)));
        cases.Add(("two wheels", Without(hauler, 1, 2, 3, 4)));
        cases.Add(("one wheel", Without(hauler, 0, 1, 2, 3, 4)));
        foreach (var (name, rig) in cases)
        {
            var solver = new RoverSolver(rig, Soils.Luna);
            var run = new TestRun(solver, Ground.Flat, gravity: MoonG);
            run.Settle(0.01f);
            for (int s = 0; s < 60 * 6; s++) run.Step(new DriveCommand(0, 0, 0, 0, 0, 0, 0, 1, DriveAids.All, 2));
            string rolling = "";
            for (int i = 0; i < rig.WheelCount; i++)
            {
                if (rig.Wheels[i].Motor is not null) continue;
                var w = run.Report.Wheels[i];
                rolling = $", the free wheel slips {w.Slip:F2}";
                Check.Below($"{name}: free wheel's slip", MathF.Abs(w.Slip), 0.1);
            }
            Console.WriteLine($"     {name}: {run.Velocity.Length():F2} m/s after 6 s, {run.Failures} failed steps{rolling}");
            Check.True(run.AllFinite && solver.LastThrow is null, $"{name}: finite, nothing thrown");
            Check.Below($"{name}: failed steps", run.Failures, 1);
        }
    }
}
