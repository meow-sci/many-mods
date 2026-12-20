using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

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

    // Journal of the slots changed since Mark, so a failed step can be undone. Far more than one step presses (3 a wheel
    // per tread call); if it ever overflows, the presses past it stay.
    private const int JournalCapacity = 4096;
    private readonly int[] _journalSlot = new int[JournalCapacity];
    private readonly long[] _journalKey = new long[JournalCapacity];
    private readonly float[] _journalDeepest = new float[JournalCapacity];
    private int _journalCount;
    private bool _marked;

    public RutField() => Clear();

    /// <summary>Starts recording presses, so that <see cref="Undo"/> can take back everything pressed from here on.</summary>
    public void Mark()
    {
        _journalCount = 0;
        _marked = true;
    }

    /// <summary>Takes back every press since the last <see cref="Mark"/>, newest first, and stops recording.</summary>
    public void Undo()
    {
        for (int i = _journalCount - 1; i >= 0; i--)
        {
            _keys[_journalSlot[i]] = _journalKey[i];
            _deepest[_journalSlot[i]] = _journalDeepest[i];
        }
        _journalCount = 0;
        _marked = false;
    }

    private void Record(int slot)
    {
        if (!_marked || _journalCount >= JournalCapacity) return;
        _journalSlot[_journalCount] = slot;
        _journalKey[_journalCount] = _keys[slot];
        _journalDeepest[_journalCount] = _deepest[slot];
        _journalCount++;
    }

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

    /// <summary>
    /// <see cref="Deepest"/> blended across cell borders over a quarter of a cell, so that a wheel rolling over a border
    /// feels no step. The cell holding <paramref name="skip"/> (where the reader's own tread leaves the soil) counts as
    /// unpressed, so a wheel never reads what it pressed itself.
    /// </summary>
    public float Blended(Vector2 point, Vector2 skip) => Blended(point, skip, out _);

    /// <summary><see cref="Blended(Vector2, Vector2)"/>, and whether both points fall into the same cell (<see cref="SameCell"/>).</summary>
    internal float Blended(Vector2 point, Vector2 skip, out bool sameCell)
    {
        long skipKey = CellKey(skip);
        float fx = point.X / CellSize, fy = point.Y / CellSize;
        int x = (int)MathF.Floor(fx), y = (int)MathF.Floor(fy);
        sameCell = (((long)x << 32) | (uint)y) == skipKey;
        Weights(fx - x, out int nx, out float wx);
        Weights(fy - y, out int ny, out float wy);
        float value = (1 - wx) * (1 - wy) * Read(x, y, skipKey);
        if (wx > 0) value += wx * (1 - wy) * Read(x + nx, y, skipKey);
        if (wy > 0) value += (1 - wx) * wy * Read(x, y + ny, skipKey);
        if (wx > 0 && wy > 0) value += wx * wy * Read(x + nx, y + ny, skipKey);
        return value;
    }

    // Within an eighth of a cell of a border the neighbour across it is mixed in, half and half on the border itself.
    private static void Weights(float inCell, out int neighbour, out float weight)
    {
        const float Band = 0.125f;
        if (inCell < Band) { neighbour = -1; weight = 0.5f * (1 - inCell / Band); }
        else if (inCell > 1 - Band) { neighbour = 1; weight = 0.5f * (1 - (1 - inCell) / Band); }
        else { neighbour = 0; weight = 0; }
    }

    private float Read(int x, int y, long skipKey)
    {
        long key = ((long)x << 32) | (uint)y;
        if (key == skipKey) return 0;
        int home = Home(x, y);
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
                if (overlap > _deepest[slot])
                {
                    Record(slot);
                    _deepest[slot] = overlap;
                }
                return;
            }
            if (k == Empty)
            {
                Record(slot);
                _keys[slot] = key;
                _deepest[slot] = overlap;
                return;
            }
        }
        // Full around here: the new cell takes over its home slot and the soil there is forgotten.
        Record(home);
        _keys[home] = key;
        _deepest[home] = overlap;
    }

    /// <summary>Takes over every pressed cell of <paramref name="other"/> (the journal starts empty); allocates nothing.</summary>
    public void CopyFrom(RutField other)
    {
        _journalCount = 0;
        _marked = false;
        Array.Copy(other._keys, _keys, Capacity);
        Array.Copy(other._deepest, _deepest, Capacity);
    }

    public void Clear()
    {
        _journalCount = 0;
        _marked = false;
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
        home = Home(x, y);
        return ((long)x << 32) | (uint)y;
    }

    private static int Home(int x, int y) => (int)(((uint)x * 73856093u) ^ ((uint)y * 19349663u)) & (Capacity - 1);
}
