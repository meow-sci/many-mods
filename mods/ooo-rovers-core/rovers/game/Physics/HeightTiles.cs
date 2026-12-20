using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Distance from a body's centre to its ground along a unit direction in the body's fixed frame.</summary>
internal interface ITerrainRadius
{
    double RadiusAt(Vec3d unitDirection);
}

/// <summary>A rectangle on the map, metres East (X) and North (Y) of the anchor.</summary>
internal readonly record struct MapRect(double X0, double Y0, double X1, double Y1)
{
    public static MapRect Empty => new(double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

    public MapRect Add(double x, double y, double pad) =>
        new(Math.Min(X0, x - pad), Math.Min(Y0, y - pad), Math.Max(X1, x + pad), Math.Max(Y1, y + pad));

    public MapRect Grow(double pad) => new(X0 - pad, Y0 - pad, X1 + pad, Y1 + pad);
}

/// <summary>
/// Terrain heights around one rover, cached in 16 x 16 tiles on a local map (docs/rovers/integration.md, "One step" 3).
/// The map is a plane touching the body at an anchor: East and North stay fixed while the rover lives near it, so ruts
/// kept on the map stay put; heights are metres along Up from that plane to the true ground (curvature included).
/// Every sample comes from the same function the game builds its terrain mesh and contact grid from.
/// One writer only (the rover's own step); no allocation after construction.
/// </summary>
internal sealed class HeightTiles
{
    public const int TileSize = 16;
    private const int TileSamples = TileSize * TileSize;
    private const int MaskWords = TileSamples / 64;

    /// <summary>The largest patch side handed to the solver (physics.md, "Ground").</summary>
    public const int MaxPatchSide = 24;

    /// <summary>New samples a step may make ahead of need (integration.md).</summary>
    public const int AheadBudget = 64;

    private readonly float[][] _heights;
    private readonly ulong[] _sampled;
    private readonly int[] _tileX, _tileY;
    private readonly long[] _lastUsed;
    private int _tileCount, _lastTile = -1;
    private long _step;
    private double _anchorRadius;

    public HeightTiles(float spacing, int maxTiles = 64, double reanchorDistance = 1000)
    {
        Spacing = spacing;
        ReanchorDistance = reanchorDistance;
        _heights = new float[maxTiles][];
        for (int i = 0; i < maxTiles; i++) _heights[i] = new float[TileSamples];
        _sampled = new ulong[maxTiles * MaskWords];
        _tileX = new int[maxTiles];
        _tileY = new int[maxTiles];
        _lastUsed = new long[maxTiles];
    }

    public float Spacing { get; }

    /// <summary>How far the rover may get from the anchor before the map is moved under it.</summary>
    public double ReanchorDistance { get; }

    public bool HasAnchor { get; private set; }

    /// <summary>The anchor: where the map plane touches the body, in the body's fixed frame.</summary>
    public Vec3d Anchor { get; private set; }

    public Vec3d East { get; private set; }
    public Vec3d North { get; private set; }
    public Vec3d Up { get; private set; }

    /// <summary>The anchor's place on the map ruts are kept on (metres East, North). Continues across re-anchoring.</summary>
    public double MapX { get; private set; }
    public double MapY { get; private set; }

    /// <summary>Counts up each time the map moves, so cached map points can tell.</summary>
    public int AnchorVersion { get; private set; }

    public int TileCount => _tileCount;

    /// <summary>Samples taken from the terrain function in the current step: needed now, and ahead of travel.</summary>
    public int SampledNow { get; private set; }
    public int SampledAhead { get; private set; }

    /// <summary>Samples that came out non-finite (written as 0).</summary>
    public int BadSamples { get; private set; }

    /// <summary>The last patch wanted more than <see cref="MaxPatchSide"/> a side and its margin was cut down (never the
    /// ground under a wheel).</summary>
    public bool LastPatchClipped { get; private set; }

    /// <summary>Ground under a wheel alone needed more than <see cref="MaxPatchSide"/> a side (a very wide rover).</summary>
    public bool LastPatchOversize { get; private set; }

    /// <summary>Terrain function calls since construction, and grid points made: their ratio shows how often one
    /// sample is enough to find the ground along Up.</summary>
    public long TotalSamples { get; private set; }
    public long TotalPoints { get; private set; }

    public void BeginStep()
    {
        _step++;
        SampledNow = 0;
        SampledAhead = 0;
    }

    /// <summary>Forgets the map and every height, for a new body.</summary>
    public void Reset()
    {
        HasAnchor = false;
        MapX = MapY = 0;
        Flush();
    }

    /// <summary>
    /// Puts the map under <paramref name="positionCcf"/> if there is none or the rover has gone further than
    /// <see cref="ReanchorDistance"/> from the anchor; true when it moved. The hand-over keeps the map: the new anchor's map
    /// coordinates are its old ones, and East is the old East laid into the new tangent plane, so places near the rover
    /// keep their map coordinates to within (distance moved / body radius) times their distance from the rover.
    /// </summary>
    public bool EnsureAnchor(Vec3d positionCcf)
    {
        Vec3d up = positionCcf.Normalized();
        if (up == default) return false;
        if (HasAnchor)
        {
            if (!IsFar(positionCcf)) return false;
            AnchorFrom(this, positionCcf);
            return true;
        }
        SetAnchor(positionCcf, up, Fallback(up), 0, 0);
        return true;
    }

    /// <summary>Distance on the map from the anchor, metres (along the plane).</summary>
    public double DistanceFromAnchor(Vec3d positionCcf)
    {
        Vec3d rel = positionCcf - Anchor;
        double x = Vec3d.Dot(rel, East), y = Vec3d.Dot(rel, North);
        return Math.Sqrt(x * x + y * y);
    }

    /// <summary>True when the rover has gone further than <see cref="ReanchorDistance"/> from the anchor.</summary>
    public bool IsFar(Vec3d positionCcf) => DistanceFromAnchor(positionCcf) > ReanchorDistance;

    /// <summary>
    /// Lays this map under <paramref name="positionCcf"/> as the hand-over from <paramref name="previous"/> (which may be
    /// this map): East is the old East in the new tangent plane, and the new anchor keeps its old map coordinates.
    /// Empties this map's cache.
    /// </summary>
    public void AnchorFrom(HeightTiles previous, Vec3d positionCcf)
    {
        Vec3d up = positionCcf.Normalized();
        if (up == default) return;
        if (!previous.HasAnchor)
        {
            SetAnchor(positionCcf, up, Fallback(up), 0, 0);
            return;
        }
        Vec3d rel = positionCcf - previous.Anchor;
        double x = Vec3d.Dot(rel, previous.East), y = Vec3d.Dot(rel, previous.North);
        Vec3d east = (previous.East - up * Vec3d.Dot(previous.East, up)).Normalized();
        if (east == default) east = Fallback(up);
        SetAnchor(positionCcf, up, east, previous.MapX + x, previous.MapY + y);
    }

    // East from the body's pole (+Z), as the game's own location axes; any perpendicular at the poles.
    private static Vec3d Fallback(Vec3d up)
    {
        Vec3d east = Vec3d.Cross(new Vec3d(0, 0, 1), up).Normalized();
        return east == default ? Vec3d.Cross(up, new Vec3d(1, 0, 0)).Normalized() : east;
    }

    private void SetAnchor(Vec3d positionCcf, Vec3d up, Vec3d east, double mapX, double mapY)
    {
        // The plane goes through the rover's own height, so heights near it are small numbers.
        _anchorRadius = positionCcf.Length();
        Anchor = up * _anchorRadius;
        Up = up;
        East = east;
        North = Vec3d.Cross(up, east);
        MapX = mapX;
        MapY = mapY;
        HasAnchor = true;
        AnchorVersion++;
        Flush();
    }

    private void Flush()
    {
        _tileCount = 0;
        _lastTile = -1;
        Array.Clear(_sampled);
    }

    /// <summary>A point in the body's fixed frame as metres East, North and Up of the anchor.</summary>
    public void ToMap(Vec3d positionCcf, out double x, out double y, out double z)
    {
        Vec3d rel = positionCcf - Anchor;
        x = Vec3d.Dot(rel, East);
        y = Vec3d.Dot(rel, North);
        z = Vec3d.Dot(rel, Up);
    }

    /// <summary>The ground height along Up at grid point (gx, gy), sampled once and then cached.</summary>
    public float Height<T>(int gx, int gy, T terrain) where T : ITerrainRadius
    {
        float h = HeightCore(gx, gy, terrain, out bool sampled);
        if (sampled) SampledNow += _samplesThisCall;
        return h;
    }

    private float HeightCore<T>(int gx, int gy, T terrain) where T : ITerrainRadius => HeightCore(gx, gy, terrain, out _);

    private float HeightCore<T>(int gx, int gy, T terrain, out bool sampled) where T : ITerrainRadius
    {
        int tile = TileFor(gx, gy, create: true);
        int index = (gx - _tileX[tile] * TileSize) + (gy - _tileY[tile] * TileSize) * TileSize;
        int word = tile * MaskWords + (index >> 6);
        ulong bit = 1UL << (index & 63);
        sampled = (_sampled[word] & bit) == 0;
        if (!sampled) return _heights[tile][index];
        float h = Sample(gx, gy, terrain);
        _heights[tile][index] = h;
        _sampled[word] |= bit;
        return h;
    }

    private bool TryCached(int gx, int gy, out float height)
    {
        int tile = TileFor(gx, gy, create: false);
        height = 0;
        if (tile < 0) return false;
        int index = (gx - _tileX[tile] * TileSize) + (gy - _tileY[tile] * TileSize) * TileSize;
        if ((_sampled[tile * MaskWords + (index >> 6)] & (1UL << (index & 63))) == 0) return false;
        height = _heights[tile][index];
        return true;
    }

    /// <summary>True when the grid point is already cached; nothing is sampled.</summary>
    public bool IsCached(int gx, int gy)
    {
        int tile = TileFor(gx, gy, create: false);
        if (tile < 0) return false;
        int index = (gx - _tileX[tile] * TileSize) + (gy - _tileY[tile] * TileSize) * TileSize;
        return (_sampled[tile * MaskWords + (index >> 6)] & (1UL << (index & 63))) != 0;
    }

    /// <summary>The terrain function itself at a map point (no cache): metres along Up from the map plane.</summary>
    public double SampleAt<T>(double x, double y, T terrain) where T : ITerrainRadius =>
        SampleAt(x, y, terrain, -(x * x + y * y) / (2 * _anchorRadius), out _);

    /// <summary>
    /// Where the line through map point (x, y) along Up meets the ground, metres along Up from the plane. The terrain
    /// function answers along a ray from the body's centre, which meets the line only at the ground itself: each sample is
    /// taken along the ray through the line's point at the last height, and the height where the line reaches that radius
    /// is the next. Each round shrinks the error by about slope x distance / radius; it stops once the sample's place moves
    /// by less than a quarter millimetre, so a start from a neighbour's height needs one sample.
    /// </summary>
    public double SampleAt<T>(double x, double y, T terrain, double start, out int samples) where T : ITerrainRadius
    {
        const int MaxRounds = 4;
        const double Settled = 2.5e-4;
        Vec3d q = Anchor + East * x + North * y;
        double a = _anchorRadius, across2 = x * x + y * y, across = Math.Sqrt(across2);
        double h = start;
        samples = 0;
        for (int round = 0; round < MaxRounds; round++)
        {
            double r = terrain.RadiusAt((q + Up * h).Normalized());
            samples++;
            double s2 = r * r - across2;
            if (!(s2 > 0)) return double.NaN;
            // |q + Up t| = r, written without the cancellation of sqrt(...) - a.
            double t = ((r - a) * (r + a) - across2) / (a + Math.Sqrt(s2));
            double moved = Math.Abs(t - h) * across / a;
            h = t;
            if (!(moved >= Settled)) break;
        }
        return h;
    }

    private float Sample<T>(int gx, int gy, T terrain) where T : ITerrainRadius
    {
        double x = gx * (double)Spacing, y = gy * (double)Spacing;
        double start;
        if (TryCached(gx - 1, gy, out float n) || TryCached(gx + 1, gy, out n) || TryCached(gx, gy - 1, out n) || TryCached(gx, gy + 1, out n))
            start = n;
        else
            start = -(x * x + y * y) / (2 * _anchorRadius);
        double h = SampleAt(x, y, terrain, start, out int samples);
        _samplesThisCall = samples;
        TotalSamples += samples;
        TotalPoints++;
        if (double.IsFinite(h)) return (float)h;
        BadSamples++;
        return 0;
    }

    private int _samplesThisCall;

    /// <summary>
    /// Fills the patch over a map rectangle (metres East and North of the anchor), grid aligned. <c>need</c> is the ground
    /// under the wheels, always all in; <c>want</c> (which holds it) adds margin, cut down so the patch stays within
    /// <see cref="MaxPatchSide"/> a side where the need allows. Every sample it needs is made now. The patch's axes and
    /// origin are written in the solver's frame: <paramref name="ccfToSolver"/> turns the body's fixed frame into the
    /// physics frame's axes and <paramref name="solverOriginCcf"/> is the solver frame's origin in the body's fixed frame.
    /// </summary>
    public void FillPatch<T>(GroundPatch patch, in MapRect need, in MapRect want, Vec3d solverOriginCcf, Quaternion ccfToSolver,
        T terrain) where T : ITerrainRadius
    {
        PatchGrid(need, want, out int c0, out int r0, out int columns, out int rows);
        Vec3d cornerCcf = Anchor + East * (c0 * (double)Spacing) + North * (r0 * (double)Spacing);
        patch.Reset((cornerCcf - solverOriginCcf).Rotate(ccfToSolver).ToFloat(), East.Rotate(ccfToSolver).ToFloat(),
            North.Rotate(ccfToSolver).ToFloat(), Up.Rotate(ccfToSolver).ToFloat(), Spacing, columns, rows);
        Span<float> heights = patch.Heights;
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < columns; c++)
            heights[c + r * columns] = Height(c0 + c, r0 + r, terrain);
        patch.MapOrigin = new Vector2((float)(MapX + c0 * (double)Spacing), (float)(MapY + r0 * (double)Spacing));
    }

    /// <summary>
    /// Samples, at most <paramref name="budget"/> terrain samples a step, the rectangle the rover will need after moving
    /// by (dx, dy) metres; returns how many samples it took.
    /// </summary>
    public int FillAhead<T>(in MapRect rect, double dx, double dy, T terrain, int budget = AheadBudget) where T : ITerrainRadius
    {
        GridRect(new MapRect(rect.X0 + dx, rect.Y0 + dy, rect.X1 + dx, rect.Y1 + dy), out int c0, out int r0, out int c1, out int r1);
        int columns = c1 - c0 + 1, rows = r1 - r0 + 1;
        int made = 0;
        // Nearest the rover first: whole lines across the main direction of travel, starting from the side it comes from.
        bool alongX = Math.Abs(dx) >= Math.Abs(dy);
        int lines = alongX ? columns : rows, across = alongX ? rows : columns;
        bool flip = alongX ? dx < 0 : dy < 0;
        for (int i = 0; i < lines && made < budget; i++)
        {
            int line = flip ? lines - 1 - i : i;
            for (int j = 0; j < across && made < budget; j++)
            {
                int gx = c0 + (alongX ? line : j), gy = r0 + (alongX ? j : line);
                if (IsCached(gx, gy)) continue;
                HeightCore(gx, gy, terrain);
                made += _samplesThisCall;
            }
        }
        SampledAhead += made;
        return made;
    }

    /// <summary>True when every grid point of the rectangle is cached.</summary>
    public bool AllCached(in MapRect rect)
    {
        GridRect(rect, out int c0, out int r0, out int c1, out int r1);
        for (int gy = r0; gy <= r1; gy++)
        for (int gx = c0; gx <= c1; gx++)
            if (!IsCached(gx, gy)) return false;
        return true;
    }

    private void GridRect(in MapRect rect, out int c0, out int r0, out int c1, out int r1)
    {
        double s = Spacing;
        c0 = (int)Math.Floor(rect.X0 / s);
        r0 = (int)Math.Floor(rect.Y0 / s);
        c1 = Math.Max((int)Math.Ceiling(rect.X1 / s), c0 + 1);
        r1 = Math.Max((int)Math.Ceiling(rect.Y1 / s), r0 + 1);
    }

    private void PatchGrid(in MapRect need, in MapRect want, out int c0, out int r0, out int columns, out int rows)
    {
        GridRect(need, out int nc0, out int nr0, out int nc1, out int nr1);
        GridRect(want, out int wc0, out int wr0, out int wc1, out int wr1);
        bool clipX = Clip(nc0, nc1, ref wc0, ref wc1), clipY = Clip(nr0, nr1, ref wr0, ref wr1);
        LastPatchClipped = clipX || clipY;
        LastPatchOversize = nc1 - nc0 + 1 > MaxPatchSide || nr1 - nr0 + 1 > MaxPatchSide;
        c0 = wc0;
        r0 = wr0;
        columns = wc1 - wc0 + 1;
        rows = wr1 - wr0 + 1;
    }

    // Cuts the margin of [w0, w1] around [n0, n1] (both kept inside it) to fit MaxPatchSide, evenly where it can.
    private static bool Clip(int n0, int n1, ref int w0, ref int w1)
    {
        w0 = Math.Min(w0, n0);
        w1 = Math.Max(w1, n1);
        if (w1 - w0 + 1 <= MaxPatchSide) return false;
        int room = Math.Max(MaxPatchSide - (n1 - n0 + 1), 0);
        int before = Math.Min(n0 - w0, room / 2);
        int after = Math.Min(w1 - n1, room - before);
        before = Math.Min(n0 - w0, room - after);
        w0 = n0 - before;
        w1 = n1 + after;
        return true;
    }

    private int TileFor(int gx, int gy, bool create)
    {
        int tx = FloorDiv(gx), ty = FloorDiv(gy);
        int last = _lastTile;
        if (last >= 0 && _tileX[last] == tx && _tileY[last] == ty)
        {
            _lastUsed[last] = _step;
            return last;
        }
        for (int i = 0; i < _tileCount; i++)
        {
            if (_tileX[i] != tx || _tileY[i] != ty) continue;
            _lastUsed[i] = _step;
            _lastTile = i;
            return i;
        }
        if (!create) return -1;
        int slot = _tileCount;
        if (slot == _tileX.Length)
        {
            // Full: the tile used longest ago makes room.
            slot = 0;
            for (int i = 1; i < _tileCount; i++)
                if (_lastUsed[i] < _lastUsed[slot]) slot = i;
        }
        else
        {
            _tileCount++;
        }
        _tileX[slot] = tx;
        _tileY[slot] = ty;
        _lastUsed[slot] = _step;
        Array.Clear(_sampled, slot * MaskWords, MaskWords);
        _lastTile = slot;
        return slot;
    }

    private static int FloorDiv(int value) => value >= 0 ? value / TileSize : -((-value + TileSize - 1) / TileSize);
}
