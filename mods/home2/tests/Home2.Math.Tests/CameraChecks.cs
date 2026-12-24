using System;
using System.IO;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>Checks of the drum's floor and ends as ground for the camera.</summary>
internal static class CameraChecks
{
    /// <summary>What the game keeps between camera and terrain, m.</summary>
    private const double Clearance = 0.5;
    private const double Deg = Math.PI / 180.0;
    private static readonly DrumDims Dims = DrumDims.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-dims.json")));
    private static readonly CameraGround Ground = new(Dims);
    private static readonly double Half = Dims.LengthM / 2.0, Lowest = Dims.FloorRadiusM - Clearance;

    public static readonly (string Name, Action Run)[] All =
    [
        ("round and in the camera's way are the lip, the hub and the floor's ends, not spokes, columns or feet", RoundParts),
        ("a camera with nothing in its way stays where it is", LeavesAlone),
        ("a camera under the floor is lifted straight to the axis, as terrain lifts it", Lifts),
        ("a camera beyond the lip or the hub comes nearer along its line until it is in front", ComesNearer),
        ("over the lip, between the spokes and across the drum the camera may leave", MayLeave),
        ("under the floor's edge the camera may not leave", EdgeHolds),
        ("a focus close to a wall keeps the camera between the two", CloseToWall),
        ("anywhere inside, a camera is never in the floor, lip or hub, and never further off than asked", Anywhere),
        ("sinking under the floor moves the camera without a jump", NoJump),
        ("a focus outside or in the open end's plane has no floor", Outside),
    ];

    /// <summary>A place over the floor: along the drum, height, and metres round from the middle of a facet clear of the tubes.</summary>
    private static Vec3 At(double x, double height, double angleDeg = 60) => DrumFrame.FromCylindrical(new Cylindrical(x, Dims.FloorRadiusM - height, angleDeg * Deg));

    /// <summary>A camera this far from the focus, the angle up from the floor and round from the open end's direction.</summary>
    private static Vec3 Behind(Vec3 focus, double distance, double upDeg, double roundDeg)
    {
        AnchorPose pose = DrumFrame.Anchor(focus.X, Dims.FloorRadiusM, DrumFrame.ToCylindrical(focus).Angle);
        return focus + distance * (Math.Sin(upDeg * Deg) * pose.Up
            + Math.Cos(upDeg * Deg) * (Math.Cos(roundDeg * Deg) * pose.Axial + Math.Sin(roundDeg * Deg) * pose.Spinward));
    }

    private static double Radius(Vec3 p) => DrumFrame.ToCylindrical(p).Radius;

    private static void RoundParts()
    {
        Near(Ground.Ends.Count(e => double.IsInfinity(e.MaxR) && e.MinX == e.MaxX), 2);
        ProfileRect lip = Ground.Ends.Single(e => double.IsInfinity(e.MaxR) && e.MinX < e.MaxX);
        Near(lip.MinR, Dims.FloorRadiusM - Dims.LipHeightM);
        Near(lip.MaxX, Half);
        ProfileRect[] hubs = Ground.Ends.Where(e => !double.IsInfinity(e.MaxR)).ToArray();
        True(hubs.Length >= 1 && hubs.All(h => h.MinR == 0 && h.MaxR <= Dims.HubRadiusM));
    }

    private static void LeavesAlone()
    {
        foreach (double round in new[] { 0.0, 90, 180, 270 })
        {
            Vec3 focus = At(0, 1), camera = Behind(focus, 40, 30, round);
            True(!Ground.Hold(focus, camera, Clearance, out Vec3 held));
            Near(held, camera);
        }
    }

    private static void Lifts()
    {
        Vec3 focus = At(0, 1);
        foreach (double round in new[] { 0.0, 90, 200 })
        {
            Vec3 camera = Behind(focus, 60, -30, round);
            True(Ground.Hold(focus, camera, Clearance, out Vec3 held));
            Cylindrical was = DrumFrame.ToCylindrical(camera), now = DrumFrame.ToCylindrical(held);
            Near(now.X, was.X);
            Near(now.Angle, was.Angle);
            Near(now.Radius, Lowest);
            True((held - focus).Length < 60);
        }
        // On a tube the ground is higher.
        double tube = Dims.Counterweights.Rods.First(r => r.IsAlongAxis).AngleDeg;
        Vec3 onTube = At(0, 2, tube);
        True(Ground.Hold(onTube, Behind(onTube, 20, -20, 0), Clearance, out Vec3 over));
        Near(Radius(over), Lowest - Dims.Counterweights.Cover.RoofHeightM);
    }

    private static void ComesNearer()
    {
        // Low behind something 20 m in front of the lip.
        double face = Half - Dims.LipThicknessM;
        Vec3 focus = At(face - 20, 1), camera = Behind(focus, 100, 2, 0);
        True(Ground.Hold(focus, camera, Clearance, out Vec3 held));
        Near(held.X, face - Clearance);
        Near(Vec3.Cross(held - focus, camera - focus).Length, 0, 1e-6);
        // And with the line going through the floor on the way: in front of the lip, on the floor.
        True(Ground.Hold(focus, Behind(focus, 100, -20, 0), Clearance, out held));
        Near(held.X, face - Clearance);
        Near(Radius(held), Lowest);
        // Before the hub, on the axis.
        double hub = Ground.Ends.Where(e => !double.IsInfinity(e.MaxR)).Max(e => e.MaxX);
        focus = new Vec3(hub + 30, 0, 0);
        True(Ground.Hold(focus, new Vec3(hub - 90, 1, 0), Clearance, out held));
        Near(held.X, hub + Clearance);
    }

    private static void MayLeave()
    {
        Vec3 focus = At(Half - 22, 1);
        True(!Ground.Hold(focus, Behind(focus, 100, 20, 0), Clearance, out _));
        focus = At(-Half + 40, 1);
        True(!Ground.Hold(focus, Behind(focus, 100, 20, 180), Clearance, out _));
        // Out of the mouth on the far side and further out than the shell.
        focus = At(Half - 100, 1);
        var out1 = new Vec3(Half + 100, 0, 0);
        Vec3 beyond = focus + 1.9 * (out1 - focus);
        True(Radius(beyond) < Dims.FloorRadiusM);
        True(!Ground.Hold(focus, beyond, Clearance, out _));
    }

    private static void EdgeHolds()
    {
        // At the spoke end there is no lip: the line leaves through the floor before it gets to the end.
        Vec3 focus = At(-Half + 40, 1);
        True(Ground.Hold(focus, Behind(focus, 200, -10, 180), Clearance, out Vec3 held));
        Near(held.X, -Half + Clearance);
        Near(Radius(held), Lowest);
    }

    private static void CloseToWall()
    {
        double face = Half - Dims.LipThicknessM;
        Vec3 focus = At(face - 0.4, 1);
        True(Ground.Hold(focus, Behind(focus, 10, 0, 0), Clearance, out Vec3 held));
        Near(held.X, face - 0.2);
    }

    private static void Anywhere()
    {
        var random = new Random(4);
        for (int i = 0; i < 200000; i++)
        {
            Vec3 focus = At((random.NextDouble() - 0.5) * (Dims.LengthM - 4), 0.6 + 222 * Math.Pow(random.NextDouble(), 3), random.NextDouble() * 360);
            double nearest = Ground.Ends.Min(e => e.Distance(focus.X, Radius(focus)));
            if (nearest < 2 * Clearance || Radius(focus) > Lowest - 1.1) continue;
            Vec3 camera = Behind(focus, Math.Pow(10, random.NextDouble() * 3.3), (random.NextDouble() - 0.5) * 180, random.NextDouble() * 360);
            Ground.Hold(focus, camera, Clearance, out Vec3 held);
            True((held - focus).Length <= (camera - focus).Length + 1e-6);
            foreach (ProfileRect end in Ground.Ends) True(end.Distance(held.X, Radius(held)) >= Clearance - 1e-6);
            if (Math.Abs(held.X) <= Half) True(Radius(held) <= Lowest + 1e-9);
        }
    }

    private static void NoJump()
    {
        Vec3 focus = At(0, 1), last = default;
        for (double up = 40; up >= -90; up -= 0.05)
        {
            Ground.Hold(focus, Behind(focus, 80, up, 70), Clearance, out Vec3 held);
            // 80 m swing by 0.05 degrees is 7 cm.
            if (up < 40) True((held - last).Length < 0.12);
            last = held;
        }
    }

    private static void Outside()
    {
        True(Ground.IsInside(At(0, 1)) && Ground.IsInside(Vec3.Zero) && Ground.IsInside(new Vec3(-Half + 1, 100, 0)));
        True(!Ground.IsInside(new Vec3(Half, 0, 0)) && !Ground.IsInside(new Vec3(-Half - 60, 0, 0)) && !Ground.IsInside(At(0, -5)));
    }
}
