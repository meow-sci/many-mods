using System;
using System.IO;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The ways of the docking sleds.</summary>
internal static class SledChecks
{
    private static readonly SledSystem Sleds = DrumDims.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-dims.json"))).Sleds;

    public static readonly (string Name, Action Run)[] All =
    [
        ("a sled goes from hub to place and stands there, no faster than pi/2 times its mean", Straight),
        ("a sled to another spoke goes in, turns on the axis the short way and goes out", RoundCorner),
        ("a sled on its way has no jumps", Smooth),
        ("an angle a save has rounded sends no sled to the axis first", Rounded),
        ("a sled that brakes stands within 3 m and a second, and never past its goal", Brakes),
        ("the nearest place is found on the axis and between two", Nearest),
    ];

    private static void Straight()
    {
        SledPath path = SledPath.Plan(new SledPose(0, 0), new SledPose(60, 0), 100, 1.0, 3.0);
        Near(path.EndTime, 100 + 60 * Math.PI / 2, 1e-9);
        Near(path.At(50).RadiusM, 0, 1e-12);
        Near(path.At((100 + path.EndTime) / 2).RadiusM, 30, 1e-9);
        Near(path.At(1e9).RadiusM, 60, 1e-12);
        Near(SledPath.Standing(new SledPose(60, 0)).At(0).RadiusM, 60, 1e-12);
    }

    private static void RoundCorner()
    {
        SledPath path = SledPath.Plan(new SledPose(110, 350), new SledPose(60, 80), 0, 1.0, 3.0);
        double inward = 110 * Math.PI / 2, turned = inward + 30 * Math.PI / 2;
        Near(path.At(inward).RadiusM, 0, 1e-9);
        Near(path.At(inward).AngleDeg, 350, 1e-9);
        Near(path.At((inward + turned) / 2).AngleDeg, 395, 1e-9);
        Near(path.At((inward + turned) / 2).RadiusM, 0, 1e-9);
        Near(path.EndTime, turned + 60 * Math.PI / 2, 1e-9);
        Near(path.At(path.EndTime).AngleDeg, 80, 1e-12);
    }

    private static void Smooth()
    {
        SledPath path = SledPath.Plan(new SledPose(110, 0), new SledPose(110, 90), 0, 1.0, 3.0);
        SledPose last = path.At(0);
        for (double t = 0.1; t < path.EndTime + 1; t += 0.1)
        {
            SledPose now = path.At(t);
            True(Math.Abs(now.RadiusM - last.RadiusM) <= 0.1001 && Math.Abs(now.AngleDeg - last.AngleDeg) <= 0.3001);
            last = now;
        }
    }

    private static void Rounded()
    {
        SledPath path = SledPath.Plan(new SledPose(70, 0.01), new SledPose(60, 0), 5, 1.0, 3.0);
        Near(path.EndTime, 5 + 10 * Math.PI / 2, 1e-9);
        Near(path.At(5 + 5 * Math.PI / 2).AngleDeg, 0.005, 1e-9);
        True(SledPath.Plan(new SledPose(70, 1), new SledPose(60, 0), 5, 1.0, 3.0).EndTime > 130);
    }

    private static void Brakes()
    {
        SledPath path = SledPath.Plan(new SledPose(0, 0), new SledPose(150, 0), 0, 3.0, 12.0);
        foreach (double share in new[] { 0.02, 0.3, 0.5, 0.9, 0.995 })
        {
            double now = share * path.EndTime, from = path.At(now).RadiusM;
            SledPath brake = path.Brake(now);
            Near(brake.At(now).RadiusM, from, 1e-9);
            Near(brake.SpeedAt(now + 0.02), path.SpeedAt(now + 0.02), 0.15);
            True(brake.End.RadiusM >= from && brake.End.RadiusM <= 150 && brake.End.RadiusM - from < 3.1);
            Near(brake.At(now + 1).RadiusM, brake.End.RadiusM, 1e-9);
        }
        Near(path.Brake(-1).End.RadiusM, 0);
    }

    private static void Nearest()
    {
        True(Sleds.Nearest(new SledPose(0.02, 171)).Place.Id == "hub");
        (SledPlace place, double away) = Sleds.Nearest(new SledPose(77, 16));
        True(place.Id == "1-near");
        True(away is > 2 and < 3);
    }
}
