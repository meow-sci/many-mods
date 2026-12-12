using System;
using MeowSci.TheDish.Core;

namespace TheDish.Tests;

/// <summary>Checks of the pointing geometry, the motors, the flight stow rule and the save file.</summary>
internal static class Program
{
    private const double Deg = DishPointing.DegreesToRadians;

    private static readonly (string Name, Action Run)[] Checks =
    [
        ("zenith is up the stack and azimuth 0 tips toward part -Z", Axes),
        ("angles and directions round-trip", RoundTrip),
        ("the zenith keeps the azimuth, zero and NaN directions are refused", ZenithAndBadDirections),
        ("the mount stops at 60 degrees from the zenith", Limit),
        ("the azimuth goes the short way round", ShortWay),
        ("both axes reach the target, within their top speed, at any frame rate", Arrives),
        ("a long step arrives without overshoot and matches short ones", LongSteps),
        ("real Parkes speed is 24 and 10 degrees a minute", RealSpeed),
        ("a target that jumps while turning is still reached", JumpingTarget),
        ("a tiny or zero time step moves nothing", Paused),
        ("flight stow: ignition, air pressure, the calm delay, leaving the air and landing", Stow),
        ("the save file round-trips and rejects nonsense", SaveFile),
    ];

    private static int Main()
    {
        int failed = 0;
        foreach (var (name, run) in Checks)
        {
            try
            {
                run();
                Console.WriteLine($"ok   {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {ex.Message}");
            }
        }
        Console.WriteLine($"{Checks.Length - failed}/{Checks.Length} passed");
        return failed == 0 ? 0 : 1;
    }

    private static void Axes()
    {
        Near(DishPointing.Direction(default), (1, 0, 0));
        Near(DishPointing.Direction(new DishAngles(0, 90 * Deg)), (0, 0, -1));
        // The azimuth is a right-handed turn about +X: -Z goes toward +Y.
        Near(DishPointing.Direction(new DishAngles(90 * Deg, 90 * Deg)), (0, 1, 0));
        Near(DishPointing.Direction(new DishAngles(180 * Deg, 90 * Deg)), (0, 0, 1));
    }

    private static void RoundTrip()
    {
        for (double azimuth = 0; azimuth < 360; azimuth += 17)
        for (double zenith = 1; zenith < 179; zenith += 13)
        {
            var angles = new DishAngles(azimuth * Deg, zenith * Deg);
            var (x, y, z) = DishPointing.Direction(angles);
            Check(DishPointing.TryFromDirection(x * 5e9, y * 5e9, z * 5e9, 1, out var back), "refused");
            Near(back.Zenith, angles.Zenith, 1e-9);
            Near(DishPointing.ShortestTurn(back.Azimuth, angles.Azimuth), 0, 1e-9);
            Near(DishPointing.Separation(angles, back), 0, 1e-7);
        }
    }

    private static void ZenithAndBadDirections()
    {
        Check(DishPointing.TryFromDirection(1, 1e-6, 0, 2, out var up), "refused");
        Near(up.Azimuth, 2, 1e-12);
        Check(DishPointing.TryFromDirection(-1, 0, 0, 2, out var down), "refused");
        Near(down.Azimuth, 2, 1e-12);
        Near(down.Zenith, Math.PI, 1e-12);
        Check(!DishPointing.TryFromDirection(0, 0, 0, 0, out _), "zero accepted");
        Check(!DishPointing.TryFromDirection(double.NaN, 0, 1, 0, out _), "NaN accepted");
    }

    private static void Limit()
    {
        var below = DishPointing.Clamp(new DishAngles(-90 * Deg, 130 * Deg));
        Near(below.Zenith, 60 * Deg, 1e-12);
        Near(below.Azimuth, 270 * Deg, 1e-12);
        Check(DishPointing.WithinLimit(below) && !DishPointing.WithinLimit(new DishAngles(0, 61 * Deg)), "limit");
        var drive = new DishDrive();
        for (int i = 0; i < 6000; i++) drive.Advance(new DishAngles(0, 130 * Deg), 1 / 60.0, DriveSpeeds.Fun);
        Near(drive.Zenith, 60 * Deg, 1e-6);
    }

    private static void ShortWay()
    {
        var drive = new DishDrive();
        drive.SnapTo(new DishAngles(350 * Deg, 30 * Deg));
        double turned = 0, last = drive.Azimuth;
        for (int i = 0; i < 3600; i++)
        {
            drive.Advance(new DishAngles(10 * Deg, 30 * Deg), 1 / 60.0, DriveSpeeds.Fun);
            turned += Math.Abs(DishPointing.ShortestTurn(last, drive.Azimuth));
            last = drive.Azimuth;
        }
        Near(drive.Azimuth, 10 * Deg, 1e-6);
        Near(turned, 20 * Deg, 0.1 * Deg);
    }

    private static void Arrives()
    {
        foreach (double h in new[] { 1 / 240.0, 1 / 60.0, 1 / 25.0, 0.2, 0.9 })
        {
            var drive = new DishDrive();
            var target = new DishAngles(170 * Deg, 55 * Deg);
            double last = 0, overshoot = 0, time = 0;
            while (time < 90)
            {
                double before = drive.Zenith, azimuthBefore = drive.Azimuth;
                drive.Advance(target, h, DriveSpeeds.Fun);
                time += h;
                Check(Math.Abs(drive.Zenith - before) <= DriveSpeeds.Fun.ZenithRate * h * 1.001, "zenith too fast");
                Check(Math.Abs(DishPointing.ShortestTurn(azimuthBefore, drive.Azimuth)) <= DriveSpeeds.Fun.AzimuthRate * h * 1.001,
                    "azimuth too fast");
                overshoot = Math.Max(overshoot, drive.Zenith - target.Zenith);
                last = drive.Zenith;
            }
            Near(last, target.Zenith, 1e-6);
            Near(drive.Azimuth, target.Azimuth, 1e-6);
            Check(!drive.IsMoving, $"still moving at step {h}");
            Check(overshoot < 0.05 * Deg, $"overshoot {overshoot / Deg} deg at step {h}");
        }
    }

    private static void LongSteps()
    {
        var target = new DishAngles(120 * Deg, 45 * Deg);
        var warped = new DishDrive();
        warped.Advance(target, 1e6, DriveSpeeds.Fun);
        Near(warped.Azimuth, target.Azimuth, 1e-12);
        Near(warped.Zenith, target.Zenith, 1e-12);
        Check(!warped.IsMoving, "still moving");
        var coarse = new DishDrive();
        for (int i = 0; i < 10; i++) coarse.Advance(target, 1.0, DriveSpeeds.Fun);
        Near(coarse.Azimuth, 40 * Deg, 1e-9);
        Near(coarse.Zenith, 30 * Deg, 1e-9);
        // Back to real time in mid-turn: it brakes to a stop on the target.
        for (int i = 0; i < 3600; i++) coarse.Advance(target, 1 / 60.0, DriveSpeeds.Fun);
        Near(coarse.Azimuth, target.Azimuth, 1e-6);
    }

    private static void RealSpeed()
    {
        var drive = new DishDrive();
        for (int i = 0; i < 60 * 60; i++) drive.Advance(new DishAngles(179 * Deg, 60 * Deg), 1 / 60.0, DriveSpeeds.RealParkes);
        // One minute, less what the soft start costs (half of five seconds at speed).
        Near(drive.Azimuth, (24 - 0.4 * 2.5) * Deg, 0.05 * Deg);
        Near(drive.Zenith, (10 - 10 / 60.0 * 2.5) * Deg, 0.05 * Deg);
    }

    private static void JumpingTarget()
    {
        var drive = new DishDrive();
        for (int i = 0; i < 600; i++) drive.Advance(new DishAngles(170 * Deg, 50 * Deg), 1 / 60.0, DriveSpeeds.Fun);
        var target = new DishAngles(drive.Azimuth + 0.5 * Deg, drive.Zenith);
        double worst = 0;
        for (int i = 0; i < 3600; i++)
        {
            drive.Advance(target, 1 / 60.0, DriveSpeeds.Fun);
            worst = Math.Max(worst, DishPointing.ShortestTurn(target.Azimuth, drive.Azimuth));
        }
        Near(drive.Azimuth, target.Azimuth, 1e-6);
        Check(worst < 4 * Deg, $"ran past by {worst / Deg} deg");
    }

    private static void Paused()
    {
        var drive = new DishDrive();
        drive.SnapTo(new DishAngles(1, 0.5));
        drive.Advance(default, 0, DriveSpeeds.Fun);
        drive.Advance(default, double.NaN, DriveSpeeds.Fun);
        Check(drive.Azimuth == 1 && drive.Zenith == 0.5, "moved");
    }

    private static void Stow()
    {
        var stow = new FlightStow();
        Check(!stow.Update(0, false, true, true, 0.1), "stowed on the pad");
        Check(stow.Update(0, true, true, true, 0.1), "not stowed at ignition");
        Check(stow.Update(20000, false, true, false, 0.1), "not stowed at speed");
        Check(stow.Update(60, false, true, false, 100), "released in a breeze");
        Check(stow.Update(10, false, true, false, 9), "released early");
        Check(!stow.Update(10, false, true, false, 2), "never released");
        stow.Update(500, true, true, false, 0.1);
        Check(!stow.Update(0, true, false, false, 0.1), "stowed in space under power");
        Check(!stow.Update(double.NaN, false, true, false, 1), "stowed by NaN");
        stow.Update(500, false, true, false, 0.1);
        Check(!stow.Update(0, false, true, true, 0.1), "still stowed after landing");
    }

    private static void SaveFile()
    {
        var file = new DishSaveFile { RealParkesSpeed = true };
        file.Dishes.Add(new SavedDish { Vehicle = "Dish \"1\"", Index = 1, Mode = "Manual", AzimuthDegrees = 200, ZenithDegrees = 45 });
        file.Dishes.Add(new SavedDish { Vehicle = "", Mode = "Stow" });
        var back = DishSaveFile.Parse(file.ToJson());
        Check(back is { RealParkesSpeed: true } && back.Dishes.Count == 1, "lost");
        Check(back!.Dishes[0] is { Vehicle: "Dish \"1\"", Index: 1, AzimuthDegrees: 200, ZenithDegrees: 45 }, "changed");
        Check(DishSaveFile.ModeOf(back.Dishes[0]) == DishMode.Manual, "mode");
        Check(DishSaveFile.ModeOf(new SavedDish { Mode = "Wave" }) == DishMode.Track, "unknown mode");
        Check(DishSaveFile.Parse("{ nope") == null && DishSaveFile.Parse("{\"Version\": 9}") == null, "nonsense read");
    }

    private static void Near(double value, double expected, double tolerance)
    {
        if (!(Math.Abs(value - expected) <= tolerance)) throw new InvalidOperationException($"{value} is not {expected}");
    }

    private static void Near((double X, double Y, double Z) value, (double X, double Y, double Z) expected)
    {
        Near(value.X, expected.X, 1e-12);
        Near(value.Y, expected.Y, 1e-12);
        Near(value.Z, expected.Z, 1e-12);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
