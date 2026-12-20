using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The height cache and patch filler of docs/rovers/integration.md, "One step" 3, on made-up bodies.</summary>
internal static class HeightTileTests
{
    public static (string, Action)[] All =>
    [
        ("Heights on a smooth sphere are its curvature", Heights_on_a_smooth_sphere_are_its_curvature),
        ("A cached height is not sampled again", A_cached_height_is_not_sampled_again),
        ("Patch follows a slope between its grid points, in the solver's frame", Patch_follows_a_slope_in_the_solver_frame),
        ("Every sample needed now is made, ahead of travel at most 64", Every_needed_sample_is_made_ahead_at_most_64),
        ("Patch is never larger than 24 a side", Patch_is_never_larger_than_24_a_side),
        ("Axes stay fixed near the anchor", Axes_stay_fixed_near_the_anchor),
        ("Moving the map keeps the map coordinates around the rover", Moving_the_map_keeps_map_coordinates),
        ("Full cache gives up the tile used longest ago", Full_cache_gives_up_the_oldest_tile),
        ("A bad sample is counted and lies flat", A_bad_sample_is_counted_and_lies_flat),
        ("Patch map origin follows the anchor's map place", Patch_map_origin_follows_the_anchor),
    ];

    private const double Moon = 1_737_400;

    /// <summary>A body with ground at radius(dir) and a count of calls.</summary>
    private sealed class Body(Func<Vec3d, double> radius) : ITerrainRadius
    {
        public int Calls;

        public double RadiusAt(Vec3d unitDirection)
        {
            Calls++;
            return radius(unitDirection);
        }
    }

    private static Vec3d OnEquator(double radius) => new(radius, 0, 0);

    private static void Heights_on_a_smooth_sphere_are_its_curvature()
    {
        var body = new Body(_ => Moon);
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(OnEquator(Moon + 2));
        foreach (int g in new[] { 0, 20, -40, 400 })
        {
            double d = g * 0.5;
            double a = Moon + 2;
            // Where the line along Up through the plane point at distance d meets the sphere.
            double expected = Math.Sqrt(Moon * Moon - d * d) - a;
            Check.Near($"height at {d} m East", tiles.Height(g, 0, body), expected, 1e-4);
            Check.Near($"height at {d} m North", tiles.Height(0, g, body), expected, 1e-4);
        }
    }

    private static void A_cached_height_is_not_sampled_again()
    {
        var body = new Body(_ => Moon);
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(OnEquator(Moon));
        var patch = new GroundPatch();
        tiles.BeginStep();
        tiles.FillPatch(patch, new MapRect(-3, -3, 3, 3), new MapRect(-3, -3, 3, 3), OnEquator(Moon), Quaternion.Identity, body);
        int first = body.Calls;
        Check.InRange("samples for a 6 m square at 0.5 m", first, 13 * 13, 13 * 13);
        tiles.BeginStep();
        tiles.FillPatch(patch, new MapRect(-3, -3, 3, 3), new MapRect(-3, -3, 3, 3), OnEquator(Moon), Quaternion.Identity, body);
        Check.InRange("new samples for the same square", body.Calls - first, 0, 0);
        Check.InRange("SampledNow in the second step", tiles.SampledNow, 0, 0);
    }

    private static void Patch_follows_a_slope_in_the_solver_frame()
    {
        // Ground rising 0.2 m per metre East (the anchor sits on +X, so East is +Y there).
        const double slope = 0.2;
        var body = new Body(d => Moon / d.X * (1 + slope * d.Y / d.X) * d.X);
        var tiles = new HeightTiles(0.5f);
        Vec3d rover = OnEquator(Moon + 1);
        tiles.EnsureAnchor(rover);
        // A solver frame turned 90 degrees about Z, with its origin at the rover.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var patch = new GroundPatch();
        tiles.FillPatch(patch, new MapRect(-4, -4, 4, 4), new MapRect(-4, -4, 4, 4), rover, turn, body);
        Check.Near("Up of the patch in the solver frame, x", patch.Up.X, 0, 1e-6);
        Check.Near("Up of the patch in the solver frame, y", patch.Up.Y, 1, 1e-6);
        foreach (var (east, north) in new[] { (0.13, 0.27), (-2.6, 1.1), (3.3, -3.9) })
        {
            // A point 1.5 m over the ground at (east, north) on the map, given in the solver frame.
            double ground = tiles.SampleAt(east, north, body);
            Vec3d pointCcf = tiles.Anchor + tiles.East * east + tiles.North * north + tiles.Up * (ground + 1.5);
            Vector3 point = (pointCcf - rover).Rotate(turn).ToFloat();
            float above = patch.Sample(point, out Vector3 normal);
            Check.Near($"height over the ground at ({east}, {north})", above, 1.5, 2e-3);
            Vector3 expectedNormal = Vector3.Normalize(patch.Up - (float)slope * patch.East);
            Check.Near($"normal at ({east}, {north})", Vector3.Dot(normal, expectedNormal), 1, 1e-4);
        }
    }

    private static void Every_needed_sample_is_made_ahead_at_most_64()
    {
        var body = new Body(_ => Moon);
        var tiles = new HeightTiles(0.25f);
        tiles.EnsureAnchor(OnEquator(Moon));
        var patch = new GroundPatch();
        tiles.BeginStep();
        tiles.FillPatch(patch, new MapRect(-2.8, -2.8, 2.8, 2.8), new MapRect(-2.8, -2.8, 2.8, 2.8), OnEquator(Moon), Quaternion.Identity, body);
        Check.InRange("samples needed now", tiles.SampledNow, patch.Columns * patch.Rows, patch.Columns * patch.Rows);
        int ahead = tiles.FillAhead(new MapRect(-2.8, -2.8, 2.8, 2.8), 3, 0, body);
        Check.InRange("samples made ahead", ahead, 64, 64);
        Check.InRange("SampledAhead", tiles.SampledAhead, 64, 64);
        Check.True(tiles.IsCached(13, 0) && tiles.IsCached(13, 11), "the nearest column ahead (3.25 m East) is cached first, whole");
        Check.True(!tiles.IsCached(23, 0), "the far column ahead waits for a later step");
    }

    private static void Patch_is_never_larger_than_24_a_side()
    {
        var body = new Body(_ => Moon);
        var tiles = new HeightTiles(0.25f);
        tiles.EnsureAnchor(OnEquator(Moon));
        var patch = new GroundPatch();
        tiles.FillPatch(patch, new MapRect(-1, -1, 1, 1), new MapRect(-20, -1, 20, 1), OnEquator(Moon), Quaternion.Identity, body);
        Check.InRange("columns", patch.Columns, 24, 24);
        Check.InRange("rows", patch.Rows, 9, 9);
        Check.True(tiles.LastPatchClipped, "clipping is reported");
        Check.True(patch.Covers(Vector3.Zero, 0.9f), "the cut patch stays around the centre");
    }

    private static void Axes_stay_fixed_near_the_anchor()
    {
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(OnEquator(Moon));
        Vec3d east = tiles.East;
        int version = tiles.AnchorVersion;
        // 900 m East along the ground: still within the 1 km the map is kept for.
        double angle = 900 / Moon;
        Check.True(!tiles.EnsureAnchor(new Vec3d(Math.Cos(angle), Math.Sin(angle), 0) * Moon), "no new anchor within 1 km");
        Check.True(tiles.East == east && tiles.AnchorVersion == version, "East is unchanged");
        Check.Near("North at the equator", tiles.North.Z, 1, 1e-12);
    }

    private static void Moving_the_map_keeps_map_coordinates()
    {
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(new Vec3d(0.6, 0.0, 0.8) * Moon);
        // Drive 1.2 km North-East, then look at points 10 m around the rover before and after the map moves.
        tiles.ToMap(new Vec3d(0.6, 0, 0.8) * Moon, out _, out _, out _);
        Vec3d rover = (tiles.Anchor + (tiles.East + tiles.North).Normalized() * 1200).Normalized() * Moon;
        Vec3d[] around = [rover + tiles.East * 10, rover - tiles.North * 10, rover + (tiles.East * 7 + tiles.North * 7)];
        var before = new (double X, double Y)[around.Length];
        for (int i = 0; i < around.Length; i++)
        {
            tiles.ToMap(around[i], out double x, out double y, out _);
            before[i] = (tiles.MapX + x, tiles.MapY + y);
        }
        Check.True(tiles.EnsureAnchor(rover), "the map moves after 1.2 km");
        tiles.ToMap(rover, out double rx, out double ry, out _);
        Check.Near("rover is at the new anchor, East", rx, 0, 1e-6);
        Check.Near("rover is at the new anchor, North", ry, 0, 1e-6);
        for (int i = 0; i < around.Length; i++)
        {
            tiles.ToMap(around[i], out double x, out double y, out _);
            Check.Near($"point {i} map X across the hand-over", tiles.MapX + x, before[i].X, 1e-3);
            Check.Near($"point {i} map Y across the hand-over", tiles.MapY + y, before[i].Y, 1e-3);
        }
        Check.Near("East stays in the new tangent plane", Vec3d.Dot(tiles.East, tiles.Up), 0, 1e-12);
    }

    private static void Full_cache_gives_up_the_oldest_tile()
    {
        var body = new Body(_ => Moon);
        var tiles = new HeightTiles(0.5f, maxTiles: 2);
        tiles.EnsureAnchor(OnEquator(Moon));
        tiles.BeginStep();
        tiles.Height(0, 0, body);
        tiles.BeginStep();
        tiles.Height(16, 0, body);
        tiles.BeginStep();
        tiles.Height(0, 1, body); // touches tile (0, 0) again
        tiles.BeginStep();
        tiles.Height(32, 0, body); // must push out tile (1, 0)
        Check.True(tiles.IsCached(0, 0) && tiles.IsCached(0, 1), "the tile in use stays");
        Check.True(!tiles.IsCached(16, 0), "the tile used longest ago is given up");
        Check.True(tiles.IsCached(32, 0), "the new tile is in");
        Check.InRange("tiles", tiles.TileCount, 2, 2);
    }

    private static void A_bad_sample_is_counted_and_lies_flat()
    {
        var body = new Body(d => d.Y > 0 ? double.NaN : Moon);
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(OnEquator(Moon));
        Check.Near("bad sample height", tiles.Height(4, 0, body), 0, 0);
        Check.InRange("bad samples", tiles.BadSamples, 1, 1);
    }

    private static void Patch_map_origin_follows_the_anchor()
    {
        var body = new Body(_ => Moon);
        var tiles = new HeightTiles(0.5f);
        tiles.EnsureAnchor(OnEquator(Moon));
        double angle = 1500 / Moon;
        Vec3d rover = new Vec3d(Math.Cos(angle), Math.Sin(angle), 0) * Moon;
        tiles.EnsureAnchor(rover);
        var patch = new GroundPatch();
        tiles.FillPatch(patch, new MapRect(-3, -3, 3, 3), new MapRect(-3, -3, 3, 3), rover, Quaternion.Identity, body);
        Vector2 roverOnMap = patch.MapPoint(Vector3.Zero);
        Check.Near("rover's map X after 1.5 km East", roverOnMap.X, 1500, 0.01);
        Check.Near("rover's map Y", roverOnMap.Y, 0, 0.01);
    }
}
