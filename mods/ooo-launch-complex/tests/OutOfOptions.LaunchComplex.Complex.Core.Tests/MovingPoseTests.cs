using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class MovingPoseTests
{
    public static void Platform_pieces_stay_put_at_rest_and_reach_the_pad()
    {
        var layout = ModFiles.Layout;
        var rail = new RailPath(layout);
        var moving = new MovingPose(rail);
        var vab = new Vector3((float)layout.Rail.Vab.X, (float)layout.Rail.Vab.Y, 0.6f);
        float yaw = (float)(layout.Rail.Axis * Math.PI / 180);
        var corner = vab + new Vector3(12, -11, 7.4f);

        moving.Platform(0, corner, yaw, vab, out double x, out double y, out double z, out double turned);
        Check.Near(corner.X, x, 1e-4, "at rest x");
        Check.Near(corner.Y, y, 1e-4, "at rest y");
        Check.Near(corner.Z, z, 1e-6, "height kept");
        Check.Near(yaw, turned, 1e-9, "at rest yaw");

        moving.Platform(rail.Length, vab, yaw, vab, out x, out y, out _, out turned);
        Check.Near(layout.Rail.Pad.X, x, 1e-3, "pivot on the pad x");
        Check.Near(layout.Rail.Pad.Y, y, 1e-3, "pivot on the pad y");
        Check.Near(0, turned, 1e-6, "heading east on the pad");

        // A point keeps its distance to the pivot and its bearing relative to the platform anywhere on the way.
        for (int i = 0; i <= 20; i++)
        {
            double d = rail.Length * i / 20;
            moving.Platform(d, vab, yaw, vab, out double px, out double py, out _, out double h);
            moving.Platform(d, corner, yaw, vab, out double cx, out double cy, out _, out _);
            double r0 = Math.Sqrt((corner.X - vab.X) * (corner.X - vab.X) + (corner.Y - vab.Y) * (corner.Y - vab.Y));
            Check.Near(r0, Math.Sqrt((cx - px) * (cx - px) + (cy - py) * (cy - py)), 1e-3, $"rigid at {d:F0} m");
            double b0 = Math.Atan2(corner.Y - vab.Y, corner.X - vab.X) - yaw;
            double b = Math.Atan2(cy - py, cx - px) - h;
            Check.Near(0, Math.IEEERemainder(b - b0, 2 * Math.PI), 1e-5, $"bearing on the deck at {d:F0} m");
        }
    }

    public static void Platform_pose_allocates_nothing()
    {
        var moving = new MovingPose(new RailPath(ModFiles.Layout));
        moving.Platform(10, Vector3.One, 0, Vector3.Zero, out _, out _, out _, out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) moving.Platform(i * 0.3, Vector3.One, 0, Vector3.Zero, out _, out _, out _, out _);
        Check.That(GC.GetAllocatedBytesForCurrentThread() - before == 0, "no allocation");
    }

    public static void Carried_points_ride_the_deck_and_come_back()
    {
        var layout = ModFiles.Layout;
        var rail = new RailPath(layout);
        var moving = new MovingPose(rail);
        var vab = new Vector3((float)layout.Rail.Vab.X, (float)layout.Rail.Vab.Y, 0.6f);
        float yaw = (float)(layout.Rail.Axis * Math.PI / 180);
        var corner = vab + new Vector3(9, -7, 8f);
        // Carried step by step (as each frame does) equals placed at once, and carried back is where it began.
        double x = corner.X, y = corner.Y, turned = 0;
        for (int i = 1; i <= 400; i++)
        {
            moving.Carry(rail.Length * (i - 1) / 400, rail.Length * i / 400, x, y, out x, out y, out double turn);
            turned += turn;
        }
        moving.Platform(rail.Length, corner, yaw, vab, out double px, out double py, out _, out double pyaw);
        Check.Near(px, x, 1e-6, "carried x equals placed x");
        Check.Near(py, y, 1e-6, "carried y equals placed y");
        Check.Near(pyaw - yaw, turned, 1e-9, "turned as the platform turns");
        moving.Carry(rail.Length, 0, x, y, out x, out y, out _);
        Check.Near(corner.X, x, 1e-6, "back x");
        Check.Near(corner.Y, y, 1e-6, "back y");
        moving.Local(123, px, py, out double along, out double across);
        moving.FromLocal(123, along, across, out double bx, out double by);
        Check.Near(px, bx, 1e-9, "local and back x");
        Check.Near(py, by, 1e-9, "local and back y");
    }
    public static void Rendered_platform_pose_preserves_the_captured_vehicle_offset_and_rotates_its_pieces()
    {
        var moving = new MovingPose(new RailPath(ModFiles.Layout));
        const double along = 2.3, across = -1.2, visibleX = 86.45, visibleY = -12.3;
        const double heading = 0.073, heightOffset = 0.012;
        var visual = PlatformPose.FromCarriedPoint(visibleX, visibleY, heightOffset, heading, along, across);
        visual.Local(visibleX, visibleY, out double a, out double b);
        Check.Near(along, a, 1e-9, "rendered vehicle along");
        Check.Near(across, b, 1e-9, "rendered vehicle across");

        var rest = moving.AtDistance(0);
        var point = new Vector3((float)rest.X, (float)rest.Y, 8);
        moving.Platform(visual, point, (float)rest.Heading, point, out double x, out double y, out double z, out double yaw);
        Check.Near(visual.X, x, 1e-4, "visible deck centre X");
        Check.Near(visual.Y, y, 1e-4, "visible deck centre Y");
        Check.Near(8 + heightOffset, z, 1e-6, "visible deck height");
        Check.Near(heading, yaw, 1e-6, "visible deck heading");

        // The original rail pose remains unchanged when the craft's rendered and physical transforms differ.
        var physical = moving.AtDistance(120);
        moving.Platform(120, point, (float)rest.Heading, point, out x, out y, out z, out yaw);
        Check.Near(physical.X, x, 1e-4, "physical centre X");
        Check.Near(physical.Y, y, 1e-4, "physical centre Y");
        Check.Near(8, z, 1e-6, "physical height");
    }
}
