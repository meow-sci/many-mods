using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// A square grid of terrain heights under one rover for one step, filled by the adapter, on a local plane.
/// Heights are bilinear between grid points; the normal is that of the bilinear surface in the same cell.
/// The buffer is reused: <see cref="Reset"/> only allocates when the grid grows.
/// </summary>
public sealed class GroundPatch
{
    private float[] _heights = new float[24 * 24];
    private float _invSpacing = 1;

    public Vector3 Origin { get; private set; }
    public Vector3 East { get; private set; } = Vector3.UnitZ;
    public Vector3 North { get; private set; } = Vector3.UnitY;
    public Vector3 Up { get; private set; } = Vector3.UnitX;
    public float Spacing { get; private set; } = 1;
    public int Columns { get; private set; } = 1;   // never 0, so Sample stays inside the buffer before Reset
    public int Rows { get; private set; } = 1;

    /// <summary>
    /// Where <see cref="Origin"/> lies on a map that stays put from step to step (metres along East and North).
    /// Ruts are kept on that map, so the adapter sets this when it moves the origin; 0 when nothing keeps ruts.
    /// </summary>
    public Vector2 MapOrigin { get; set; }

    /// <summary>Starts a new grid; heights are zero until written. East, North and Up must be orthonormal.</summary>
    public void Reset(Vector3 origin, Vector3 east, Vector3 north, Vector3 up, float spacing, int columns, int rows)
    {
        Origin = origin;
        East = east;
        North = north;
        Up = up;
        Spacing = spacing;
        _invSpacing = 1 / spacing;
        Columns = Math.Max(columns, 1);
        Rows = Math.Max(rows, 1);
        int count = Columns * Rows;
        if (_heights.Length < count) _heights = new float[count];
        Array.Clear(_heights, 0, count);
    }

    /// <summary>column + row * Columns, metres along Up from the origin.</summary>
    public Span<float> Heights => _heights.AsSpan(0, Columns * Rows);

    /// <summary>
    /// Height of the point above the ground along Up (negative inside), and the ground normal there.
    /// Outside the grid the edge heights continue flat.
    /// </summary>
    public float Sample(Vector3 point, out Vector3 normal)
    {
        Vector3 local = ToGrid(point);
        float height = SampleGrid(local.X, local.Y, out float slopeX, out float slopeY);
        normal = NormalFromSlopes(slopeX, slopeY);
        return local.Z - height;
    }

    /// <summary>The point as (column, row, height along Up): grid units across, metres up.</summary>
    internal Vector3 ToGrid(Vector3 point)
    {
        Vector3 rel = point - Origin;
        return new Vector3(Vector3.Dot(rel, East) * _invSpacing, Vector3.Dot(rel, North) * _invSpacing, Vector3.Dot(rel, Up));
    }

    /// <summary>A direction as (columns, rows, metres up) per metre along it.</summary>
    internal Vector3 DirectionToGrid(Vector3 direction) =>
        new(Vector3.Dot(direction, East) * _invSpacing, Vector3.Dot(direction, North) * _invSpacing, Vector3.Dot(direction, Up));

    /// <summary>Unit normal of a surface with these slopes along East and North.</summary>
    internal Vector3 NormalFromSlopes(float slopeX, float slopeY)
    {
        Vector3 n = Up - slopeX * East - slopeY * North;
        return n * (1 / MathF.Sqrt(1 + slopeX * slopeX + slopeY * slopeY));
    }

    /// <summary>
    /// Ground height along Up at a place in grid units, and its slopes (metres per metre) along East and North.
    /// Outside the grid the edge heights continue flat.
    /// </summary>
    internal float SampleGrid(float x, float y, out float slopeX, out float slopeY)
    {
        int maxColumn = Columns - 1, maxRow = Rows - 1;
        bool insideX = x >= 0 && x <= maxColumn && maxColumn > 0;
        bool insideY = y >= 0 && y <= maxRow && maxRow > 0;
        // Written so that NaN lands on 0 instead of an index out of range: the step must never throw.
        x = x > 0 ? (x < maxColumn ? x : maxColumn) : 0;
        y = y > 0 ? (y < maxRow ? y : maxRow) : 0;
        int c = Math.Min((int)x, Math.Max(maxColumn - 1, 0));
        int r = Math.Min((int)y, Math.Max(maxRow - 1, 0));
        float fx = x - c, fy = y - r;
        int c1 = Math.Min(c + 1, maxColumn), r1 = Math.Min(r + 1, maxRow);

        // c, c1, r and r1 are clamped into the grid above, so the reads skip bounds checks.
        ref float h = ref MemoryMarshal.GetArrayDataReference(_heights);
        float h00 = Unsafe.Add(ref h, c + r * Columns), h10 = Unsafe.Add(ref h, c1 + r * Columns);
        float h01 = Unsafe.Add(ref h, c + r1 * Columns), h11 = Unsafe.Add(ref h, c1 + r1 * Columns);
        float lower = h00 + (h10 - h00) * fx;
        float upper = h01 + (h11 - h01) * fx;

        slopeX = insideX ? ((h10 - h00) * (1 - fy) + (h11 - h01) * fy) * _invSpacing : 0;
        slopeY = insideY ? (upper - lower) * _invSpacing : 0;
        return lower + (upper - lower) * fy;
    }

    /// <summary>
    /// The highest ground anywhere within <paramref name="radius"/> of the point's place on the plane, along Up from
    /// the origin: bilinear heights never exceed their cell's corners, so the corners under that square bound it.
    /// </summary>
    internal float HighestNear(Vector3 point, float radius)
    {
        Vector3 rel = point - Origin;
        float x = Vector3.Dot(rel, East) * _invSpacing, y = Vector3.Dot(rel, North) * _invSpacing;
        float reach = radius * _invSpacing;
        int c0 = Index(x - reach, Columns - 1, false), c1 = Index(x + reach, Columns - 1, true);
        int r0 = Index(y - reach, Rows - 1, false), r1 = Index(y + reach, Rows - 1, true);
        float[] h = _heights;
        float highest = float.MinValue;
        for (int r = r0; r <= r1; r++)
        for (int c = c0; c <= c1; c++)
            highest = MathF.Max(highest, h[c + r * Columns]);
        return highest;
    }

    /// <summary>Height of the point along Up from the origin.</summary>
    internal float HeightOf(Vector3 point) => Vector3.Dot(point - Origin, Up);

    // Grid index at or beyond a coordinate, clamped to the grid; NaN lands on 0.
    private static int Index(float v, int max, bool roundUp)
    {
        v = v > 0 ? (v < max ? v : max) : 0;
        return roundUp ? (int)MathF.Ceiling(v) : (int)v;
    }

    /// <summary>True when the point lies over the grid at least <paramref name="margin"/> from its edges.</summary>
    public bool Covers(Vector3 point, float margin)
    {
        Vector3 rel = point - Origin;
        float x = Vector3.Dot(rel, East), y = Vector3.Dot(rel, North);
        return x >= margin && y >= margin
            && x <= (Columns - 1) * Spacing - margin && y <= (Rows - 1) * Spacing - margin;
    }

    /// <summary>The point's place on the map that ruts are kept on.</summary>
    public Vector2 MapPoint(Vector3 point)
    {
        Vector3 rel = point - Origin;
        return MapOrigin + new Vector2(Vector3.Dot(rel, East), Vector3.Dot(rel, North));
    }
}
