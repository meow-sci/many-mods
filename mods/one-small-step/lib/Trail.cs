using System.Numerics;

namespace MeowSci.OneSmallStepLib;

internal readonly record struct Point(double X, double Y, double Z)
{
    public Vector3 RelativeTo(Point origin) => new((float)(X-origin.X), (float)(Y-origin.Y), (float)(Z-origin.Z));
}

// A signed one-based tile encodes both handedness and the chosen impression.
internal readonly record struct Print(string Body, Point Centre, Vector3 Forward, Vector3 Normal, sbyte Tile)
{
    public const sbyte Landing = 11;
    public float Scale => Math.Abs((int)Tile) == Landing ? 1.18f : 1;
    public bool Valid => Tile is >= -Landing and <= Landing and not 0
        && Centre.RelativeTo(default).LengthSquared() is > 0 and < 1e26f
        && MathF.Abs(Forward.LengthSquared()-1) < .002f && MathF.Abs(Normal.LengthSquared()-1) < .002f
        && MathF.Abs(Vector3.Dot(Forward, Normal)) < .002f;
}

internal static class Impressions
{
    public const int DefaultFullPercent = 70;
    // Choose the class first. Excluding the previous tile within that class preserves the class weights.
    public static int Pick(Random random, int fullPercent, int previous)
    {
        int roll = random.Next(300);
        ReadOnlySpan<byte> tiles = roll < 3*fullPercent ? [1,2,8,10]
            : roll < 200+fullPercent ? [3,5,6,7] : [4,9];
        int skip = tiles.IndexOf((byte)previous);
        if (skip < 0) return tiles[random.Next(tiles.Length)];
        int i = random.Next(tiles.Length-1);
        return tiles[i >= skip ? i+1 : i];
    }
}

// A change in physics jump time survives a one-tick JumpFired pulse between render frames.
// Never arm from an initial spawn, free flight alone or recovery after a tumble.
internal struct Jump
{
    private bool _seen, _armed, _flew;
    private double _time;

    public bool Touchdown(double time, bool fired, bool flight, bool grounded, bool contact, bool upright, double liftoff = 0)
    {
        // On the first pose after a reset we may already be airborne. KSA records
        // both timestamps from the same physics tick only for an actual jump.
        bool firstFlight = !_seen && flight && time > 0 && time == liftoff;
        if (fired || firstFlight || (_seen && time > _time))
        {
            _armed = true;
            _flew = false;
        }
        _time = time;
        _seen = true;
        if (!_armed) return false;
        if (flight)
        {
            _flew = true;
            return false;
        }
        if (grounded && (!_flew || !contact)) return false;
        _armed = false;
        return grounded && upright && contact && _flew;
    }
}

internal struct Foot
{
    private bool _down, _marked;
    private Point _last;

    // Hysteresis between the sole resting flat and rising into the swing.
    public bool Planted(float ankleX, float ankleZ, float toeZ, float toeReach, bool sprint)
    {
        if (ankleX < -.04f) _down = false;
        if (_down || !(ankleX > -.025f && toeReach > .035f && ankleZ >= (sprint ? -.108f : -.100f)
            && toeZ >= (sprint ? -.060f : -.050f))) return false;
        return _down = true;
    }

    public bool Moved(Point point)
    {
        if (_marked && point.RelativeTo(_last).LengthSquared() < .12f*.12f) return false;
        _last = point;
        return _marked = true;
    }
}

// Changes accumulate until each in-flight vertex buffer has caught up.
internal sealed class DirtySlots(int capacity)
{
    public readonly ulong[] Words = new ulong[(capacity + 63) / 64];
    public bool Any { get; private set; }

    public void Mark(int slot)
    {
        Words[slot >> 6] |= 1UL << (slot & 63);
        Any = true;
    }

    public void Merge(DirtySlots changes)
    {
        for (int i = 0; i < Words.Length; i++) Words[i] |= changes.Words[i];
        Any |= changes.Any;
    }

    public void Clear()
    {
        Array.Clear(Words);
        Any = false;
    }
}

// Groups occupy consecutive physical slots and never cross the end of the ring.
// Retaining the anchor when the oldest mark expires keeps removal constant-time.
internal struct Chunk
{
    public Point Anchor;
    public int Length;
    public float Radius;
}

internal readonly record struct DrawRange(int Start, int Count);

internal sealed class Trail
{
    public const int Max = 8196, Default = 2048;
    private Print[] _prints = [];
    private Overlaps _overlaps = new(0);
    private Chunk[] _chunks = [];
    private int _first, _tail;
    public int First => _first;
    public DirtySlots Changes => _overlaps.Changes;
    public ref readonly Chunk Group(int slot) => ref _chunks[slot];
    public ref readonly Print Physical(int slot) => ref _prints[slot];
    public ref readonly Wear PhysicalWear(int slot) => ref _overlaps.At(slot);
    public ref readonly Wear WearAt(int i) => ref _overlaps.At((_first+i) % Limit);
    public int Limit => _prints.Length;
    public int Count { get; private set; }
    public ref readonly Print this[int i] => ref _prints[(_first+i) % Limit];

    public void Resize(int limit)
    {
        limit = Math.Clamp(limit, 0, Max);
        if (limit == Limit) return;
        var next = new Print[limit];
        int keep = Retained(limit);
        for (int i = 0; i < keep; i++) next[i] = this[Count-keep+i];
        _overlaps = new(limit);
        _chunks = new Chunk[limit];
        _prints = next;
        _tail = _first = Count = 0;
        for (int i = 0; i < keep; i++) Add(next[i]);
    }

    // Landing pairs enter left (-11) then right (+11). Never retain just the right boot.
    public int Retained(int budget)
    {
        int keep = Math.Clamp(budget, 0, Count);
        return keep > 0 && this[Count-keep].Tile == Print.Landing ? keep-1 : keep;
    }

    private void RemoveFirst()
    {
        var oldest = _chunks[_first];
        if (--oldest.Length > 0)
        {
            _chunks[_first+1] = oldest;
            if (_tail == _first) _tail++;
        }
        _first = (_first+1) % Limit;
        Count--;
    }

    public void Add(in Print print)
    {
        if (Limit == 0 || (Limit == 1 && print.Scale > 1)) return;
        int slot = (_first+Count) % Limit;
        if (Count == Limit)
        {
            bool pair = _prints[_first].Tile == -Print.Landing;
            RemoveFirst();
            if (pair) RemoveFirst();
        }
        ref Chunk last = ref _chunks[_tail];
        float radius;
        if (Count == 0 || slot == 0 || last.Length >= 64 || _prints[_tail].Body != print.Body
            || (radius = print.Centre.RelativeTo(last.Anchor).LengthSquared()) > 16*16)
        {
            _tail = slot;
            _chunks[slot] = new Chunk { Anchor = print.Centre, Length = 1 };
        }
        else
        {
            last.Length++;
            last.Radius = Math.Max(last.Radius, MathF.Sqrt(radius));
        }
        _overlaps.Add(_prints, slot, print);
        _prints[slot] = print;
        Count++;
    }

    public void Clear()
    {
        Array.Clear(_prints);
        _overlaps.Clear();
        _tail = _first = Count = 0;
    }
}
