using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>Ground along Up on slopes far from the anchor, the patch's margin, driving across map moves, swept boxes.</summary>
internal static class GroundTests
{
    public static (string, Action)[] All =>
    [
        ("Heights on steep slopes 900 m out are where the line along Up meets the ground", Heights_on_steep_slopes_far_out),
        ("A neighbour's height makes the next point one sample", A_neighbour_makes_one_sample),
        ("Patch keeps the ground under every wheel, even past 24", Patch_keeps_ground_under_every_wheel),
        ("Driving 3 km never samples more than the budget and the patch edge in a step", Driving_stays_within_budget),
        ("Two rovers closing at 60 m/s see each other in the step before they touch", Closing_rovers_see_each_other),
        ("A spinning body's box grows by its spin", Spinning_body_box_grows),
    ];

    private const double Moon = 1_737_400;

    /// <summary>Ground rising <paramref name="slope"/> metres per metre East (East is +Y at the anchor on +X).</summary>
    private sealed class Slope(double slope) : ITerrainRadius
    {
        public int Calls;

        public double RadiusAt(Vec3d d)
        {
            Calls++;
            return Moon * (1 + slope * d.Y);
        }
    }

    /// <summary>Rolling hills, a few metres high and some tens of metres across.</summary>
    private sealed class Hills : ITerrainRadius
    {
        public int Calls;

        public double RadiusAt(Vec3d d)
        {
            Calls++;
            return Moon + 3 * Math.Sin(d.Y * Moon / 37) * Math.Cos(d.Z * Moon / 53) + 1.5 * Math.Sin(d.Y * Moon / 11.3);
        }
    }

    // Exact: the height t where the line q + Up t meets the ground, by bisection (independent of the method under test).
    private static double Exact(HeightTiles tiles, double x, double y, ITerrainRadius body)
    {
        Vec3d q = tiles.Anchor + tiles.East * x + tiles.North * y;
        double F(double t)
        {
            Vec3d p = q + tiles.Up * t;
            return p.Length() - body.RadiusAt(p.Normalized());
        }
        double lo = -2000, hi = 2000;
        for (int i = 0; i < 200; i++)
        {
            double mid = 0.5 * (lo + hi);
            if (F(mid) > 0) hi = mid;
            else lo = mid;
        }
        return 0.5 * (lo + hi);
    }

    private static void Heights_on_steep_slopes_far_out()
    {
        foreach (double slope in new[] { 0.3, 0.5 })
        {
            var body = new Slope(slope);
            var tiles = new HeightTiles(0.5f);
            tiles.EnsureAnchor(new Vec3d(Moon, 0, 0));
            foreach (var (x, y) in new[] { (900.0, 0.0), (-900.0, 0.0), (636.0, 636.0), (0.0, 900.0) })
            {
                double exact = Exact(tiles, x, y, body);
                Check.Near($"slope {slope} at ({x}, {y})", tiles.SampleAt(x, y, body), exact, 1e-3);
                // The plain radial sample, for the size of what is corrected: s^2 x^2 / R along the slope.
                Vec3d dir = (tiles.Anchor + tiles.East * x + tiles.North * y).Normalized();
                double radial = Vec3d.Dot(dir * body.RadiusAt(dir) - tiles.Anchor, tiles.Up);
                if (y == 0) Check.True(Math.Abs(radial - exact) > 0.04, $"the radial sample is off by {Math.Abs(radial - exact):F3} m");
            }
        }
    }

    private static void A_neighbour_makes_one_sample()
    {
        var body = new Slope(0.5);
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(new Vec3d(Moon, 0, 0));
        var patch = new GroundPatch();
        var rect = new MapRect(894, -6, 906, 6);
        tiles.BeginStep();
        tiles.FillPatch(patch, rect, rect, new Vec3d(Moon, 0, 0), Quaternion.Identity, body);
        int points = patch.Columns * patch.Rows;
        Check.InRange("terrain samples for the patch", body.Calls, points, points + 3);
        Check.InRange("SampledNow counts samples", tiles.SampledNow, body.Calls, body.Calls);
        for (int r = 0; r < patch.Rows; r += 7)
        for (int c = 0; c < patch.Columns; c += 5)
        {
            double x = Math.Floor(894 / 0.5) * 0.5 + c * 0.5, y = -6 + r * 0.5;
            Check.Near($"grid point ({x}, {y})", patch.Heights[c + r * patch.Columns], Exact(tiles, x, y, new Slope(0.5)), 1e-3);
        }
    }

    private static void Patch_keeps_ground_under_every_wheel()
    {
        var body = new Slope(0);
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(new Vec3d(Moon, 0, 0));
        var patch = new GroundPatch();
        // Wheels 16 m apart: the ground under them alone is 33 points across.
        tiles.FillPatch(patch, new MapRect(-8, -1, 8, 1), new MapRect(-9, -2, 9, 2), new Vec3d(Moon, 0, 0), Quaternion.Identity, body);
        Check.InRange("columns", patch.Columns, 33, 33);
        Check.True(tiles.LastPatchOversize, "an oversize need is reported");
        Check.True(tiles.LastPatchClipped, "the margin across it is cut");
        Check.True(patch.Covers(new Vector3(0, 8, 0), 0) && patch.Covers(new Vector3(0, -8, 0), 0), "both outer wheels are over the patch");
        Check.InRange("rows keep their margin", patch.Rows, 9, 9);
    }

    private static void Driving_stays_within_budget()
    {
        var body = new Hills();
        var ground = new GroundMaps(0.5f);
        var patch = new GroundPatch();
        const float dt = 1f / 60, speed = 20;
        Span<Vec3d> hubs = stackalloc Vec3d[8];
        Span<float> pads = stackalloc float[8];
        pads.Fill(0.25f);
        Vector2 lastMap = default;
        int worst = 0, steps = (int)(3000 / (speed * dt));
        double worstJump = 0;
        for (int step = 0; step < steps; step++)
        {
            // Along the equator, East, with a rover 1.2 m square.
            double along = step * speed * dt;
            double angle = along / Moon;
            Vec3d up = new(Math.Cos(angle), Math.Sin(angle), 0);
            Vec3d east = new(-Math.Sin(angle), Math.Cos(angle), 0), north = new(0, 0, 1);
            Vec3d rover = up * (Moon + 0.5);
            int k = 0;
            foreach (double e in new[] { -0.6, 0.6 })
            foreach (double n in new[] { -0.6, 0.6 })
            {
                hubs[k++] = rover + east * e + north * n;
                hubs[k++] = rover + east * (e + speed * dt) + north * n;
            }
            ground.Step(patch, hubs, pads, 0.3f, rover, east * speed, 0.5, Quaternion.Identity, body);
            if (step > 0) worst = Math.Max(worst, ground.SamplesThisStep);
            Vector2 map = patch.MapPoint(Vector3.Zero);
            if (step > 0) worstJump = Math.Max(worstJump, Math.Abs(Vector2.Distance(map, lastMap) - speed * dt));
            lastMap = map;
        }
        Console.WriteLine($"       worst step {worst} samples, {ground.Switches} map moves, {ground.ForcedSwitches} forced, map jump {worstJump * 1000:F2} mm");
        Check.True(ground.Switches >= 2, $"the map moved {ground.Switches} times in 3 km");
        Check.InRange("map moves that had to be made at once", ground.ForcedSwitches, 0, 0);
        // The budget, plus one new line of the patch's edge at up to two samples a point.
        Check.InRange("samples in the worst step", worst, 0, HeightTiles.AheadBudget + 2 * HeightTiles.MaxPatchSide);
        Check.Near("the rover's map place moves by its travel, also across map moves (m)", worstJump, 0, 0.01);
    }

    private static void Closing_rovers_see_each_other()
    {
        const float dt = 1f / 60, closing = 60, reach = 0.25f + 0.3f;
        var half = new Vector3(0.3f);
        // Rover A's wheel at x = 0 going +30 m/s; rover B's wheel, a box, going -30 m/s. Gap: between B's box and A's reach.
        for (float gap = 0.05f; gap < 3; gap += 0.05f)
        {
            float bx = reach + half.X + gap;
            SweptBox.Wheel(Vector3.Zero, new Vector3(closing / 2 * dt, 0, 0), reach, out Vector3 aMin, out Vector3 aMax);
            Vector3 bMin = new Vector3(bx, 0, 0) - half, bMax = new Vector3(bx, 0, 0) + half;
            bool unswept = SweptBox.Overlaps(aMin, aMax, bMin, bMax);
            SweptBox.Moving(ref bMin, ref bMax, new Vector3(-closing / 2, 0, 0), Vector3.Zero, new Vector3(bx, 0, 0), dt);
            bool swept = SweptBox.Overlaps(aMin, aMax, bMin, bMax);
            bool touchInStep = gap <= closing * dt;
            if (touchInStep) Check.True(swept, $"gap {gap:F2} m closes this step and is seen");
            if (gap > closing * dt + 1e-4f) Check.True(!swept, $"gap {gap:F2} m stays open this step and is not taken");
            if (gap > closing / 2 * dt + 1e-4f && touchInStep) Check.True(!unswept, $"without B's own motion gap {gap:F2} m would be missed");
        }
    }

    private static void Spinning_body_box_grows()
    {
        Vector3 min = new(-0.5f), max = new(0.5f);
        // A shape 2 m from its body's centre, the body turning at 3 rad/s.
        min += new Vector3(2, 0, 0);
        max += new Vector3(2, 0, 0);
        SweptBox.Moving(ref min, ref max, Vector3.Zero, new Vector3(0, 0, 3), Vector3.Zero, 0.1f);
        float grow = 3 * (2 + MathF.Sqrt(0.75f)) * 0.1f;
        Check.Near("grown on the low side", min.Y, -0.5 - grow, 1e-5);
        Check.Near("grown on the high side", max.Y, 0.5 + grow, 1e-5);
    }
}
