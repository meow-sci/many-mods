using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class RayTests
{
    public static void Turned_box()
    {
        // 2 x 4 x 2 m turned a quarter: 4 m along x in the site.
        var box = new RayShape(RayShapeKind.Box, new Vector3(10, 0, 1), new Vector3(2, 4, 2), MathF.PI / 2);
        Check.That(SiteRay.Hit(box, new Vector3(0, 0, 1), Vector3.UnitX, out float d), "hit along x");
        Check.Near(8, d, 1e-4, "turned box entered at x = 8, not 9");
        Check.That(!SiteRay.Hit(box, new Vector3(0, 1.5f, 1), Vector3.UnitX, out _), "turned: only 2 m wide in y");
        var turned30 = box with { Yaw = MathF.PI / 6 };
        // Corner of the 30 degree box at local (1, 2) lies at x = 10 + cos30 - 2 sin30, y = sin30 + 2 cos30.
        float cx = 10 + MathF.Cos(MathF.PI / 6) - 2 * MathF.Sin(MathF.PI / 6), cy = MathF.Sin(MathF.PI / 6) + 2 * MathF.Cos(MathF.PI / 6);
        Check.That(SiteRay.Hit(turned30, new Vector3(cx - 0.02f, cy - 0.02f, 10), -Vector3.UnitZ, out d), "just inside the corner");
        Check.Near(8, d, 1e-4, "from above onto the top at z = 2");
        Check.That(!SiteRay.Hit(turned30, new Vector3(cx + 0.05f, cy + 0.05f, 10), -Vector3.UnitZ, out _), "just outside the corner");
    }

    public static void Cylinder_side_and_cap()
    {
        var cylinder = new RayShape(RayShapeKind.Cylinder, new Vector3(0, 10, 0), new Vector3(2, 2, 4), 0.7f);
        Check.That(SiteRay.Hit(cylinder, Vector3.Zero, Vector3.UnitY, out float d), "side");
        Check.Near(9, d, 1e-4, "side at y = 9");
        Check.That(!SiteRay.Hit(cylinder, new Vector3(0, 0, 3), Vector3.UnitY, out _), "over the top");
        Check.That(SiteRay.Hit(cylinder, new Vector3(0, 10.5f, 10), -Vector3.UnitZ, out d), "cap");
        Check.Near(8, d, 1e-4, "top at z = 2");
        Check.That(!SiteRay.Hit(cylinder, new Vector3(0, 11.1f, 10), -Vector3.UnitZ, out _), "beside the cap");
        Check.That(!SiteRay.Hit(cylinder, Vector3.Zero, -Vector3.UnitY, out _), "behind the ray");
    }

    public static void Nearest_target_unless_blocked()
    {
        RayShape[] targets =
        [
            new(RayShapeKind.Box, new Vector3(20, 0, 0), new Vector3(2, 2, 2), 0),
            new(RayShapeKind.Cylinder, new Vector3(10, 0, 0), new Vector3(2, 2, 2), 0),
        ];
        RayShape[] wall = [new(RayShapeKind.Box, new Vector3(5, 0, 0), new Vector3(0.4f, 10, 10), 0)];
        RayShape[] wallBehind = [new(RayShapeKind.Box, new Vector3(15, 0, 0), new Vector3(0.4f, 10, 10), 0)];
        Check.Equal(1, SiteRay.Nearest(targets, [], Vector3.Zero, Vector3.UnitX, 100, out float d), "nearest of two");
        Check.Near(9, d, 1e-4, "its distance");
        Check.Equal(-1, SiteRay.Nearest(targets, wall, Vector3.Zero, Vector3.UnitX, 100, out _), "a wall in front stops the ray");
        Check.Equal(1, SiteRay.Nearest(targets, wallBehind, Vector3.Zero, Vector3.UnitX, 100, out _), "a wall behind the target does not");
        Check.Equal(-1, SiteRay.Nearest(targets, [], Vector3.Zero, Vector3.UnitX, 8, out _), "out of reach");
        Check.Equal(1, SiteRay.Nearest(targets, wall, new Vector3(5, 0, 0), Vector3.UnitX, 100, out _), "a shape the camera is inside does not block");
        Check.Equal(0, SiteRay.Nearest(targets, [], new Vector3(20, 0, 0), -Vector3.UnitX, 100, out d), "inside a target: it is hit");
        Check.Near(0, d, 0, "at once");
    }

    public static void Random_rays_agree_with_marching()
    {
        var random = new Random(9);
        int hits = 0;
        for (int i = 0; i < 2000; i++)
        {
            var kind = i % 2 == 0 ? RayShapeKind.Box : RayShapeKind.Cylinder;
            float w = 0.5f + random.NextSingle() * 4;
            var shape = new RayShape(kind, new Vector3(random.NextSingle() * 10 - 5, random.NextSingle() * 10 - 5, random.NextSingle() * 4),
                new Vector3(w, kind == RayShapeKind.Box ? 0.5f + random.NextSingle() * 4 : w, 0.5f + random.NextSingle() * 4), random.NextSingle() * 7 - 3.5f);
            var origin = new Vector3(random.NextSingle() * 40 - 20, random.NextSingle() * 40 - 20, random.NextSingle() * 20 - 5);
            var target = shape.Centre + new Vector3(random.NextSingle() * 6 - 3, random.NextSingle() * 6 - 3, random.NextSingle() * 4 - 2);
            var direction = Vector3.Normalize(target - origin);
            if (Contains(shape, origin)) continue;
            bool hit = SiteRay.Hit(shape, origin, direction, out float d);
            float marched = float.NaN;
            for (float t = 0; t < 60; t += 0.002f)
                if (Contains(shape, origin + direction * t)) { marched = t; break; }
            Check.Equal(!float.IsNaN(marched), hit, $"ray {i} hits");
            if (hit)
            {
                hits++;
                Check.Near(marched, d, 0.003, $"ray {i} distance");
            }
        }
        Check.That(hits > 500, $"enough rays hit: {hits}");
    }

    private static bool Contains(in RayShape shape, Vector3 point)
    {
        var p = point - shape.Centre;
        float c = MathF.Cos(shape.Yaw), s = MathF.Sin(shape.Yaw);
        float x = c * p.X + s * p.Y, y = -s * p.X + c * p.Y;
        if (Math.Abs(p.Z) > shape.Size.Z / 2) return false;
        return shape.Kind == RayShapeKind.Box
            ? Math.Abs(x) <= shape.Size.X / 2 && Math.Abs(y) <= shape.Size.Y / 2
            : x * x + y * y <= shape.Size.X * shape.Size.X / 4;
    }
}
