using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Body-fixed strip of compressed soil. The tread repeats along its length, at metre scale.</summary>
internal readonly struct TrackStrip
{
    public readonly Vec3d Centre;
    public readonly Vector3 Forward, Normal, Right;
    public readonly float Width, Length, Phase, Strength, Slip;
    public readonly float Period, Overlap, HalfDepth, Radius;

    public TrackStrip(Vec3d centre, Vec3d forward, Vec3d normal, float width, float length, float phase, float strength, float slip)
    {
        Centre = centre;
        // The body-fixed centre needs double precision. Unit directions need only float precision:
        // even at the maximum projection length their rounding is well below one visual pixel.
        Forward = forward.ToFloat();
        Normal = normal.ToFloat();
        Right = Vector3.Cross(Forward, Normal);
        Width = width;
        Length = length;
        Phase = phase;
        Strength = strength;
        Slip = slip;
        Period = Math.Clamp(Width * 0.82f, 0.055f, 0.35f);
        Overlap = Math.Clamp(Width * 0.16f, 0.012f, 0.065f);
        HalfDepth = Math.Clamp(Width * 0.45f, 0.075f, 0.16f);
        double halfLength = Length * 0.5 + Overlap;
        Radius = MathF.BitIncrement((float)Math.Sqrt(Width * Width * 0.25 + halfLength * halfLength + HalfDepth * HalfDepth));
    }

    // Use only the saved centre. Unlike a ring index or runtime RNG, this survives eviction,
    // camera movement and a fresh-process load without adding bytes to the sidecar or ring.
    internal int WearTile
    {
        get
        {
            static uint Bits(double value)
            {
                ulong bits = BitConverter.DoubleToUInt64Bits(value);
                return (uint)(bits ^ (bits >> 32));
            }
            unchecked
            {
                uint h = Bits(Centre.X) * 73856093u ^ Bits(Centre.Y) * 19349663u ^ Bits(Centre.Z) * 83492791u;
                h ^= h >> 16;
                h *= 0x7feb352du;
                h ^= h >> 15;
                return (int)(h % 5);
            }
        }
    }

    // Lightly loaded wheels still leave a visible rut in low gravity. Close at most
    // two thirds of the gap to full compaction, preserving the order of wheel loads.
    internal static float LowGravityLift(double gravity) =>
        double.IsFinite(gravity) && gravity > 0 ? .66f * (float)Math.Clamp((5.0 - gravity) / 3.4, 0, 1) : 0;

    internal float Coverage(float lift) => .38f + .50f * (Strength + lift * (1 - Strength));

    public bool WithinRange(Vec3d cameraOffset, double range)
    {
        double bound = range + Radius;
        return Vec3d.Dot(cameraOffset, cameraOffset) <= bound * bound;
    }
}

/// <summary>One wheel's advancing strip. Rejected contact or a spatial gap starts a new strip.</summary>
internal struct TrackChain
{
    private bool _active;
    private Vec3d _anchor, _normal, _previous;
    private float _phase;

    public void Break() => _active = false;

    /// <summary>Sample only loaded soil contact. Small motions accumulate until one useful segment can be emitted.</summary>
    public bool Sample(Vec3d point, Vec3d normal, float width, float strength, float slip, double maxGap, out TrackStrip strip)
    {
        strip = default;
        normal = normal.Normalized();
        if (!point.IsFinite || normal == default || !(width > 0) || !float.IsFinite(width)
            || !(strength > 0) || !float.IsFinite(strength) || !float.IsFinite(slip) || !(maxGap > 0))
        {
            Break();
            return false;
        }
        if (!_active || (point - _previous).Length() > maxGap || Vec3d.Dot(normal, _normal) < 0.70)
        {
            _active = true;
            _anchor = _previous = point;
            _normal = normal;
            _phase = 0;
            return false;
        }
        _previous = point;
        Vec3d up = (_normal + normal).Normalized();
        Vec3d delta = point - _anchor;
        double vertical = Vec3d.Dot(delta, up);
        Vec3d tangent = delta - up * vertical;
        double length = tangent.Length();
        // A discontinuity in height or contact normal must not stain a wall or bridge a ledge.
        if (Math.Abs(vertical) > Math.Max(0.125, length * 0.35) || length > maxGap)
        {
            Break();
            return false;
        }
        if (length < Math.Clamp(width * 2.4, 0.3, 0.95)) return false;
        strip = new TrackStrip((_anchor + point) * 0.5, tangent * (1 / length), up, width, (float)length, _phase,
            Math.Clamp(strength, 0, 1), Math.Clamp(Math.Abs(slip), 0, 1));
        _phase = (_phase + strip.Length / strip.Period) % 1;
        _anchor = point;
        _normal = normal;
        return true;
    }
}

/// <summary>A global, preallocated FIFO; reducing the limit retains the most recent marks.</summary>
internal sealed class TrackRing<T>(int capacity)
{
    private readonly T[] _entries = new T[capacity];
    private int _start, _count, _limit = capacity;
    public int Count => _count;

    public int Limit
    {
        get => _limit;
        set
        {
            _limit = Math.Clamp(value, 0, _entries.Length);
            while (_count > _limit) DropOldest();
        }
    }

    public void Clear()
    {
        Array.Clear(_entries);
        _start = _count = 0;
    }

    public void Add(T entry)
    {
        if (_limit == 0) return;
        if (_count == _limit) DropOldest();
        _entries[(_start + _count) % _entries.Length] = entry;
        _count++;
    }

    private void DropOldest()
    {
        _entries[_start] = default!;
        _start = (_start + 1) % _entries.Length;
        _count--;
    }

    public ref readonly T At(int i) => ref _entries[(_start + i) % _entries.Length];

    // Fade the oldest eighth as the store fills, without fading a stationary rover's new marks.
    public float Opacity(int index)
    {
        float length = Math.Max(1, _limit / 8f);
        return Math.Clamp((_limit - _count + index + 1) / length, 0, 1);
    }
}
