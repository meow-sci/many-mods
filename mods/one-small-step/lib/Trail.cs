using System.Numerics;

namespace MeowSci.OneSmallStepLib;

internal readonly record struct Point(double X, double Y, double Z)
{
    public Vector3 RelativeTo(Point origin) => new((float)(X-origin.X), (float)(Y-origin.Y), (float)(Z-origin.Z));
}

// A signed one-based tile encodes both handedness and the chosen impression.
internal readonly record struct Print(string Body, Point Centre, Vector3 Forward, Vector3 Normal, sbyte Tile, byte Force = 0, byte Slip = 0)
{
    public const sbyte Landing = 11;
    public bool Pair => Math.Abs((int)Tile) == Landing;
    public const int FirstImpact = 12, Layouts = 6, WearPatterns = 3;
    public const int LastImpact = FirstImpact + Layouts * WearPatterns - 1;
    public bool Scuff => Tile >= FirstImpact;
    // Each set of six cells repeats the same silhouettes with different erosion.
    public static int LayoutOf(int tile) => tile < FirstImpact ? tile : FirstImpact + (tile - FirstImpact) % Layouts;
    public int Layout => LayoutOf(Tile);
    // Static impacts have no slide length. Use the spare high bit to remember
    // which side landed hardest, sharing the boot mirror with the wear mask.
    public const byte Mirror = 128;
    public int AtlasTile => (Slip & Mirror) != 0 && Layout is >= 12 and <= 15 ? -Tile : Tile;
    public Vector2 Size
    {
        get
        {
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
    public bool Valid => Tile is >= -Landing and <= LastImpact and not 0
        && (Scuff ? Force > 0 : Force == 0 && Slip == 0)
        && Centre.RelativeTo(default).LengthSquared() is > 0 and < 1e26f
        && MathF.Abs(Forward.LengthSquared()-1) < .002f && MathF.Abs(Normal.LengthSquared()-1) < .002f
        && MathF.Abs(Vector3.Dot(Forward, Normal)) < .002f;
}

// Velocity is the last published surface-relative sample before the solver
// resolves contact. The normal component drives the bowl and the tangent the furrow.
internal struct Impact
{
    private Vector3 _incoming;
    private bool _armed;
    public void Air(Vector3 velocity)
    {
        _incoming = velocity;
        _armed = true;
    }

    public bool Consume(out Vector3 incoming)
    {
        incoming = _incoming;
        bool armed = _armed;
        _armed = false;
        return armed;
    }

    public static Print Shape(in Print surface, Vector3 velocity, float upright, float faceDown, int variant,
        out float downward, out float sideways)
    {
        float normalSpeed = Vector3.Dot(velocity,surface.Normal);
        downward = Math.Max(0,-normalSpeed);
        Vector3 tangent = velocity-surface.Normal*normalSpeed;
        sideways = tangent.Length();
        bool sliding = sideways > 1.15f && sideways > downward*.32f;
        bool facePlant = MathF.Abs(upright) < .80f && faceDown > .50f;
        // One uniform roll selects layout, mirror and wear independently.
        int tile = (sliding ? 16 : facePlant ? 14 : 12) + (variant & 1) + (variant >> 2) * Print.Layouts;
        byte force = (byte)Math.Clamp(48 + 33*downward + 4*sideways, 48, 255);
        byte slip = sliding ? (byte)Math.Clamp((sideways-1)*32, 0, 255)
            : (variant & 2) != 0 ? Print.Mirror : (byte)0;
        var p = surface with { Tile = (sbyte)tile, Force = force, Slip = slip };
        if (!sliding && !facePlant) return p;
        // The visor is ahead of the suit centre. A skid starts at the impact
        // and extends along the direction of travel regardless of attitude.
        Vector3 forward = sliding ? tangent / sideways : p.Forward;
        Vector3 shift = forward * (sliding ? p.Size.Y*.24f : .14f);
        var c = p.Centre;
        return p with { Forward = forward, Centre = new(c.X+shift.X,c.Y+shift.Y,c.Z+shift.Z) };
    }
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
