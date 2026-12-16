using System;
using System.Numerics;

namespace MeowSci.PreGame.Complex.Core.Tests;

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
}
