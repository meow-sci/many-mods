using System.Numerics;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

/// <summary>Distance from a body's centre to its ground along a unit direction in the body's fixed frame.</summary>
internal interface ITerrainRadius
{
    double RadiusAt(Vec3d unitDirection);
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

    /// <summary>The last patch was larger than <see cref="MaxPatchSide"/> and was cut down around its centre.</summary>
    public bool LastPatchClipped { get; private set; }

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
            Vec3d rel = positionCcf - Anchor;
            double x = Vec3d.Dot(rel, East), y = Vec3d.Dot(rel, North);
            if (x * x + y * y <= ReanchorDistance * ReanchorDistance) return false;
            Vec3d east = (East - up * Vec3d.Dot(East, up)).Normalized();
            if (east == default) east = Fallback(up);
            SetAnchor(positionCcf, up, east, MapX + x, MapY + y);
            return true;
        }
        SetAnchor(positionCcf, up, Fallback(up), 0, 0);
        return true;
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
        Anchor = up * positionCcf.Length();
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
        if (sampled) SampledNow++;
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

    /// <summary>True when the grid point is already cached; nothing is sampled.</summary>
    public bool IsCached(int gx, int gy)
    {
        int tile = TileFor(gx, gy, create: false);
        if (tile < 0) return false;
        int index = (gx - _tileX[tile] * TileSize) + (gy - _tileY[tile] * TileSize) * TileSize;
        return (_sampled[tile * MaskWords + (index >> 6)] & (1UL << (index & 63))) != 0;
    }

    /// <summary>The terrain function itself at a map point (no cache): metres along Up from the map plane.</summary>
    public double SampleAt<T>(double x, double y, T terrain) where T : ITerrainRadius
    {
        Vec3d dir = (Anchor + East * x + North * y).Normalized();
        double radius = terrain.RadiusAt(dir);
        return Vec3d.Dot(dir * radius - Anchor, Up);
    }

    private float Sample<T>(int gx, int gy, T terrain) where T : ITerrainRadius
    {
        double h = SampleAt(gx * (double)Spacing, gy * (double)Spacing, terrain);
        if (double.IsFinite(h)) return (float)h;
        BadSamples++;
        return 0;
    }

    /// <summary>
    /// Fills the patch over a map rectangle (metres East and North of the anchor), grid aligned and at most
    /// <see cref="MaxPatchSide"/> samples a side. Every sample it needs is made now. The patch's axes and origin are
    /// written in the solver's frame: <paramref name="ccfToSolver"/> turns the body's fixed frame into the physics
    /// frame's axes and <paramref name="solverOriginCcf"/> is the solver frame's origin in the body's fixed frame.
    /// </summary>
    public void FillPatch<T>(GroundPatch patch, double x0, double y0, double x1, double y1, Vec3d solverOriginCcf,
        Quaternion ccfToSolver, T terrain) where T : ITerrainRadius
    {
        GridRect(x0, y0, x1, y1, out int c0, out int r0, out int columns, out int rows);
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
    /// Samples, at most <see cref="AheadBudget"/> a step, the rectangle the rover will need after moving by (dx, dy)
    /// metres; returns how many it made.
    /// </summary>
    public int FillAhead<T>(double x0, double y0, double x1, double y1, double dx, double dy, T terrain) where T : ITerrainRadius
    {
        GridRect(x0 + dx, y0 + dy, x1 + dx, y1 + dy, out int c0, out int r0, out int columns, out int rows);
        int made = 0;
        // Nearest the rover first: whole lines across the main direction of travel, starting from the side it comes from.
        bool alongX = Math.Abs(dx) >= Math.Abs(dy);
        int lines = alongX ? columns : rows, across = alongX ? rows : columns;
        bool flip = alongX ? dx < 0 : dy < 0;
        for (int i = 0; i < lines && made < AheadBudget; i++)
        {
            int line = flip ? lines - 1 - i : i;
            for (int j = 0; j < across && made < AheadBudget; j++)
            {
                int gx = c0 + (alongX ? line : j), gy = r0 + (alongX ? j : line);
                if (IsCached(gx, gy)) continue;
                HeightCore(gx, gy, terrain);
                made++;
            }
        }
        SampledAhead += made;
        return made;
    }

    private void GridRect(double x0, double y0, double x1, double y1, out int c0, out int r0, out int columns, out int rows)
    {
        double s = Spacing;
        c0 = (int)Math.Floor(x0 / s);
        r0 = (int)Math.Floor(y0 / s);
        int c1 = (int)Math.Ceiling(x1 / s), r1 = (int)Math.Ceiling(y1 / s);
        columns = Math.Max(c1 - c0 + 1, 2);
        rows = Math.Max(r1 - r0 + 1, 2);
        LastPatchClipped = columns > MaxPatchSide || rows > MaxPatchSide;
        if (columns > MaxPatchSide)
        {
            c0 += (columns - MaxPatchSide) / 2;
            columns = MaxPatchSide;
        }
        if (rows > MaxPatchSide)
        {
            r0 += (rows - MaxPatchSide) / 2;
            rows = MaxPatchSide;
        }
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
