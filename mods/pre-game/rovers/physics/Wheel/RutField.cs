using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// Soil already pressed by this rover: the largest tread overlap per 0.12 m ground cell, in a fixed hash of 8192 cells.
/// When it is full, new cells replace old ones. Allocates only when built.
/// </summary>
public sealed class RutField
{
    public const float CellSize = 0.12f;
    private const int Capacity = 8192;   // power of two
    private const int MaxProbe = 16;
    private const long Empty = long.MinValue;

    private readonly long[] _keys = new long[Capacity];
    private readonly float[] _deepest = new float[Capacity];

    public RutField() => Clear();

    /// <summary>Largest overlap pressed into the cell that holds this map point (see <see cref="GroundPatch.MapPoint"/>), 0 if none.</summary>
    public float Deepest(Vector2 cell)
    {
        long key = Key(cell, out int home);
        for (int i = 0; i < MaxProbe; i++)
        {
            int slot = (home + i) & (Capacity - 1);
            long k = _keys[slot];
            if (k == key) return _deepest[slot];
            if (k == Empty) return 0;
        }
        return 0;
    }

    /// <summary>Records that the cell holding this map point was pressed to <paramref name="overlap"/>.</summary>
    public void Press(Vector2 cell, float overlap)
    {
        if (!(overlap > 0)) return;
        long key = Key(cell, out int home);
        for (int i = 0; i < MaxProbe; i++)
        {
            int slot = (home + i) & (Capacity - 1);
            long k = _keys[slot];
            if (k == key)
            {
                if (overlap > _deepest[slot]) _deepest[slot] = overlap;
                return;
            }
            if (k == Empty)
            {
                _keys[slot] = key;
                _deepest[slot] = overlap;
                return;
            }
        }
        // Full around here: the new cell takes over its home slot and the soil there is forgotten.
        _keys[home] = key;
        _deepest[home] = overlap;
    }

    public void Clear()
    {
        Array.Fill(_keys, Empty);
        Array.Clear(_deepest);
    }

    /// <summary>True when both map points fall into the same cell.</summary>
    internal static bool SameCell(Vector2 a, Vector2 b) => CellKey(a) == CellKey(b);

    private static long CellKey(Vector2 p) =>
        ((long)(int)MathF.Floor(p.X / CellSize) << 32) | (uint)(int)MathF.Floor(p.Y / CellSize);

    private static long Key(Vector2 p, out int home)
    {
        int x = (int)MathF.Floor(p.X / CellSize), y = (int)MathF.Floor(p.Y / CellSize);
        home = (int)(((uint)x * 73856093u) ^ ((uint)y * 19349663u)) & (Capacity - 1);
        return ((long)x << 32) | (uint)y;
    }
}
