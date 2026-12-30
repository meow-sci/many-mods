using System.Numerics;

namespace MeowSci.SurfaceMarks;

public readonly record struct Point(double X, double Y, double Z)
{
    public Vector3 RelativeTo(Point origin) => new((float)(X-origin.X), (float)(Y-origin.Y), (float)(Z-origin.Z));
}

// A signed one-based tile encodes both handedness and the chosen impression.
public readonly record struct Print(string Body, Point Centre, Vector3 Forward, Vector3 Normal, sbyte Tile, byte Force = 0, byte Slip = 0)
{
    public const sbyte Landing = 11;
    public bool Pair => Math.Abs((int)Tile) == Landing;
    public const int FirstImpact = 12, Layouts = 6, WearPatterns = 3;
    public const int LastImpact = FirstImpact + Layouts * WearPatterns - 1;
    public bool Chain => Tile >= ContactTrail.Chain;
    public bool Vehicle => Tile >= ContactTrail.Pad;
    public bool Scuff => Tile >= FirstImpact;
    // Each set of six cells repeats the same silhouettes with different erosion.
    public static int LayoutOf(int tile) => tile < FirstImpact || tile >= ContactTrail.Pad ? tile : FirstImpact + (tile - FirstImpact) % Layouts;
    public int Layout => LayoutOf(Tile);
    // Static impacts have no slide length. Use the spare high bit to remember
    // which side landed hardest, sharing the boot mirror with the wear mask.
    public const byte Mirror = 128;
    public int AtlasTile => (Slip & Mirror) != 0 && Layout is >= 12 and <= 15 ? -Tile : Tile;
    public Vector2 Size
    {
        get
        {
            if (Vehicle) return ContactTrail.Size(Tile,Slip);
            if (!Scuff) return new Vector2(.20f,.30f) * (Pair ? 1.18f : 1);
            float scale = .76f + .30f * (Force/255f);
            return Layout switch
            {
                12 or 13 => new Vector2(.84f,1.26f)*scale,
                14 or 15 => new Vector2(.84f,.84f)*scale,
                _ => new Vector2(.56f*scale, .74f+.80f*(Slip/255f))
            };
        }
    }
    public bool Valid => Tile is >= -Landing and <= ContactTrail.Last and not 0
        && (!Vehicle || Slip >= (Chain ? 58 : 25))
        && (Scuff ? Force > 0 : Force == 0 && Slip == 0)
        && Centre.RelativeTo(default).LengthSquared() is > 0 and < 1e26f
        && MathF.Abs(Forward.LengthSquared()-1) < .002f && MathF.Abs(Normal.LengthSquared()-1) < .002f
        && MathF.Abs(Vector3.Dot(Forward, Normal)) < .002f;
}

// Changes accumulate until each in-flight vertex buffer has caught up.
public sealed class DirtySlots(int capacity)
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
public struct Chunk
{
    public Point Anchor;
    public int Length;
    public float Radius;
}

public readonly record struct DrawRange(int Start, int Count);

public sealed class Trail(MaskLookup masks)
{
    public const int Max = 8196, Default = 2048;
    private Print[] _prints = [];
    private Overlaps _overlaps = new(0,masks);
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
        _overlaps = new(limit,masks);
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
        if (Limit == 0 || (Limit == 1 && print.Pair)) return;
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
