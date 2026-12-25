using System;
using System.IO;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>Checks of the drum's floor and lips as ground for the camera.</summary>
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
        ("the camera's ground has every lip and no hub, spoke, column or foot", Lips),
        ("a camera with nothing in its way stays where it is", LeavesAlone),
        ("a camera under the floor is lifted straight to the axis, as terrain lifts it", Lifts),
        ("a lip is higher ground with a ramp in front of it", LipIsGround),
        ("beyond the drum's ends the camera has no ground", BeyondEnds),
        ("anywhere between the ends a camera is over the ground and never further off than asked", Anywhere),
        ("sinking under the floor and sliding on to a lip move the camera without a jump", NoJump),
        ("a focus outside or in an end's plane has no floor", Outside),
        ("a trailing camera swings behind a kitten that walks, and a kitten that walks where it looks goes straight", Trails),
    ];

    /// <summary>A place over the floor: along the drum, height, and degrees round from the middle of a facet, clear of the tubes.</summary>
    private static Vec3 At(double x, double height, double angleDeg = 60) => DrumFrame.FromCylindrical(new Cylindrical(x, Dims.FloorRadiusM - height, angleDeg * Deg));

    /// <summary>A camera this far from the focus, the angle up from the floor and round from the open end's direction.</summary>
    private static Vec3 Behind(Vec3 focus, double distance, double upDeg, double roundDeg)
    {
        AnchorPose pose = DrumFrame.Anchor(focus.X, Dims.FloorRadiusM, DrumFrame.ToCylindrical(focus).Angle);
        return focus + distance * (Math.Sin(upDeg * Deg) * pose.Up
            + Math.Cos(upDeg * Deg) * (Math.Cos(roundDeg * Deg) * pose.Axial + Math.Sin(roundDeg * Deg) * pose.Spinward));
    }

    private static double Radius(Vec3 p) => DrumFrame.ToCylindrical(p).Radius;

    /// <summary>The lip's face that looks into the drum.</summary>
    private static double Face(ProfileRect lip) => lip.MaxX >= Half ? lip.MinX : lip.MaxX;

    private static void Lips()
    {
        Equal(Ground.Lips.Count, 2);
        foreach (ProfileRect lip in Ground.Lips)
        {
            Near(lip.MinR, Dims.FloorRadiusM - Dims.LipHeightM);
            Near(Math.Max(lip.MaxX, -lip.MinX), Half);
            Near(lip.MaxX - lip.MinX, Dims.LipThicknessM);
        }
        // Bare floor everywhere else, away from the tubes.
        double reach = Half - Dims.LipThicknessM - CameraGround.LipRampM;
        for (double x = -reach; x <= reach; x += 0.5) Near(Ground.RadiusAt(x, 60 * Deg), Dims.FloorRadiusM);
    }

    private static void LeavesAlone()
    {
        foreach (double round in new[] { 0.0, 90, 180, 270 })
        {
            Vec3 camera = Behind(At(0, 1), 40, 30, round);
            True(!Ground.Hold(camera, Clearance, out Vec3 held));
            Near(held, camera);
        }
    }

    private static void Lifts()
    {
        Vec3 focus = At(0, 1);
        foreach (double round in new[] { 0.0, 90, 200 })
        {
            Vec3 camera = Behind(focus, 60, -30, round);
            True(Ground.Hold(camera, Clearance, out Vec3 held));
            Cylindrical was = DrumFrame.ToCylindrical(camera), now = DrumFrame.ToCylindrical(held);
            Near(now.X, was.X);
            Near(now.Angle, was.Angle);
            Near(now.Radius, Lowest);
            True((held - focus).Length < 60);
        }
        // On a tube the ground is higher.
        double tube = Dims.Counterweights.Rods.First(r => r.IsAlongAxis).AngleDeg;
        True(Ground.Hold(Behind(At(0, 2, tube), 20, -20, 0), Clearance, out Vec3 over));
        Near(Radius(over), Lowest - Dims.Counterweights.Cover.RoofHeightM);
    }

    private static void LipIsGround()
    {
        foreach (ProfileRect lip in Ground.Lips)
        {
            double inwards = -Math.Sign(lip.MinX + lip.MaxX), face = Face(lip);
            foreach ((double before, double rise) in new[] { (-1.0, 1.0), (0.0, 1.0), (CameraGround.LipRampM / 2, 0.5), (CameraGround.LipRampM, 0.0) })
            {
                True(Ground.Hold(At(face + inwards * before, -20), Clearance, out Vec3 held));
                Near(Radius(held), Lowest - rise * Dims.LipHeightM);
            }
        }
    }

    private static void BeyondEnds()
    {
        foreach (double end in new[] { -Half, Half })
            foreach (double height in new[] { -30.0, 1.0, 100.0 })
                True(!Ground.Hold(At(end + Math.Sign(end) * 0.1, height), Clearance, out _));
    }

    private static void Anywhere()
    {
        var random = new Random(4);
        for (int i = 0; i < 200000; i++)
        {
            Vec3 focus = At((random.NextDouble() - 0.5) * (Dims.LengthM - 4), 0.6 + 222 * Math.Pow(random.NextDouble(), 3), random.NextDouble() * 360);
            Cylindrical place = DrumFrame.ToCylindrical(focus);
            Vec3 camera = Behind(focus, Math.Pow(10, random.NextDouble() * 3.3), (random.NextDouble() - 0.5) * 180, random.NextDouble() * 360);
            bool moved = Ground.Hold(camera, Clearance, out Vec3 held);
            if (Math.Abs(camera.X) > Half) { True(!moved); continue; }
            Cylindrical at = DrumFrame.ToCylindrical(held);
            True(at.Radius <= Ground.RadiusAt(at.X, at.Angle) - Clearance + 1e-9);
            // Lifted towards something that is no lower than the ground there, it only comes nearer.
            if (place.Radius <= at.Radius) True((held - focus).Length <= (camera - focus).Length + 1e-6);
        }
    }

    private static void NoJump()
    {
        Vec3 focus = At(0, 1), last = default;
        for (double up = 40; up >= -90; up -= 0.05)
        {
            Ground.Hold(Behind(focus, 80, up, 70), Clearance, out Vec3 held);
            // 80 m swing by 0.05 degrees is 7 cm.
            if (up < 40) True((held - last).Length < 0.12);
            last = held;
        }
        // Along the whole drum in steps of 5 cm.
        for (double x = -Half; x <= Half; x += 0.05)
        {
            True(Ground.Hold(At(x, -10), Clearance, out Vec3 held));
            if (x > -Half) True((held - last).Length < 0.06);
            last = held;
        }
    }

    private static void Outside()
    {
        True(Ground.IsInside(At(0, 1)) && Ground.IsInside(Vec3.Zero) && Ground.IsInside(new Vec3(-Half + 1, 100, 0)));
        True(!Ground.IsInside(new Vec3(Half, 0, 0)) && !Ground.IsInside(new Vec3(-Half - 60, 0, 0)) && !Ground.IsInside(At(0, -5)));
    }

    private static void Trails()
    {
        Vec3 up = new(-1, 0, 0);
        Vec3 Level(double angle) => new(0, Math.Cos(angle), Math.Sin(angle));
        // Looking where it goes, whichever way the player has turned the camera.
        foreach (double aside in new[] { 0.0, 1.0, -2.5 })
        {
            var view = new TrailView();
            view.Start(up, Level(0.3));
            Vec3 start = view.Ahead;
            Vec3 look = Math.Cos(aside) * start + Math.Sin(aside) * Vec3.Cross(up, start);
            for (int i = 0; i < 300; i++) view.Step(up, look, aside, walks: true, 1 / 60.0);
            True((view.Ahead - start).Length < 1e-6);
            // Standing it may turn as it likes.
            view.Step(up, Level(2), aside, walks: false, 1);
            True((view.Ahead - start).Length < 1e-6);
        }
        // It walks its own way: the camera comes round behind it within a few seconds.
        var behind = new TrailView();
        behind.Start(up, Level(0));
        for (int i = 0; i < 300; i++) behind.Step(up, Level(2.0), 0, walks: true, 1 / 60.0);
        True(Vec3.Dot(behind.Ahead, Level(2.0)) > 0.99);
        // Up turns, as in an elevator: ahead stays level.
        behind.Step(new Vec3(0, -1, 0), Level(2.0), 0, walks: false, 1 / 60.0);
        Near(Vec3.Dot(behind.Ahead, new Vec3(0, -1, 0)), 0, 1e-9);
        Near(behind.Ahead.Length, 1, 1e-9);
    }
}
