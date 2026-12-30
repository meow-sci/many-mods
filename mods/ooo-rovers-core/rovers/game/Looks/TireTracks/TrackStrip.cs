using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

internal enum TrackKind : byte { Rolling = 0, Pit = 1, Legacy = 2 }

/// <summary>Contact motion in the strip frame. Positive slip drives, negative slip drags.
/// Suppress the large ratios produced by millimetres per second of resting jitter.</summary>
internal readonly record struct TrackMotion(float Slip, float Side, float DigMetres)
{
    public static TrackMotion FromContact(float ratio, float tread, float along, float across, float seconds)
    {
        float excess = Math.Abs(tread - along);
        float drive = Math.Clamp(ratio, -1, 1) * Math.Clamp((excess - .045f) / .15f, 0, 1);
        // Both axle and rolling direction flip on the opposite wheel. Express
        // sideways motion relative to the path, including while backing up.
        float direction = along < 0 ? -1 : 1;
        float side = direction * across / Math.Max(.35f, Math.Abs(along));
        side = Math.Clamp(side, -1, 1) * Math.Clamp((Math.Abs(across) - .045f) / .16f, 0, 1);
        float dig = drive > .65f && Math.Abs(along) < .15f && Math.Abs(across) < .15f
            ? excess * seconds : 0;
        return new(drive, side, dig);
    }
}

/// <summary>Body-fixed strip of compressed soil. The tread repeats along its length, at metre scale.</summary>
internal readonly struct TrackStrip
{
    public readonly Vec3d Centre;
    public readonly Vector3 Forward, Normal, Right;
    public readonly float Width, Length, Phase, Strength, Slip, Side;
    public readonly TrackKind Kind;
    public readonly byte WearTile;
    public readonly float Period, Overlap, HalfDepth, Radius;

    public TrackStrip(Vec3d centre, Vec3d forward, Vec3d normal, float width, float length, float phase, float strength, float slip,
        float side = 0, TrackKind kind = TrackKind.Rolling)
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
        Side = side;
        Kind = kind;
        Period = Math.Clamp(Width * 0.82f, 0.055f, 0.35f);
        Overlap = Math.Clamp(Width * 0.16f, 0.012f, 0.065f);
        // A dug patch can lie below the visible terrain after the camera changes LOD.
        // This bounds projection only. Surface relief is independent of the box.
        HalfDepth = kind == TrackKind.Pit ? Math.Clamp(Width, .15f, .25f) : Math.Clamp(Width * .45f, .075f, .16f);
        double halfLength = Length * 0.5 + Overlap;
        Radius = MathF.BitIncrement((float)Math.Sqrt(Width * Width * 0.25 + halfLength * halfLength + HalfDepth * HalfDepth));

        // A growing strip's centre moves every sample. Reconstruct its fixed start
        // from the same packed basis on both sides of a save. Quantise away float noise.
        Vec3d seed = Centre;
        if (kind == TrackKind.Rolling)
        {
            var start = Centre - new Vec3d(Forward.X, Forward.Y, Forward.Z) * (Length * .5);
            // Integer millimetres also canonicalise negative zero around the axes.
            seed = new((long)Math.Round(start.X * 1000), (long)Math.Round(start.Y * 1000),
                (long)Math.Round(start.Z * 1000));
        }
        WearTile = (byte)(MeowSci.SurfaceMarks.ContactPolicy.Variation(seed.X, seed.Y, seed.Z) % 5);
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
    private float _phase, _distance, _slip, _side, _dug;
    private Vec3d _digSite;
    private bool _pit;

    private Vec3d _tip;
    private float _length, _period;
    private long _ticket;

    public void Break() => _active = false;

    private void Advance(Vec3d point, Vec3d normal)
    {
        _phase = (_phase + _length / _period) % 1;
        _anchor = point;
        _normal = normal;
        _length = _distance = _slip = _side = 0;
    }

    // A pit gets its own entry, even while a rolling strip is open. An evicted
    // tip stays evicted until this wheel starts its next strip.
    public bool Write<T>(TrackRing<T> ring, T entry, in TrackStrip strip)
    {
        if (strip.Kind == TrackKind.Pit) return ring.Add(entry) != 0;
        if (ReplacedLength > 0) return ring.Replace(_ticket, entry);
        _ticket = ring.Add(entry);
        return _ticket != 0;
    }

    public float ReplacedLength { get; private set; }

    /// <summary>Sample only loaded soil contact. Grow the current strip in place after the initial jitter threshold.</summary>
    public bool Sample(Vec3d point, Vec3d normal, float width, float strength, TrackMotion motion, double maxGap,
        out TrackStrip strip, Vec3d roll = default)
    {
        strip = default;
        ReplacedLength = 0;
        normal = normal.Normalized();
        if (!point.IsFinite || normal == default || !(width > 0) || !float.IsFinite(width)
            || !(strength > 0) || !float.IsFinite(strength) || !float.IsFinite(motion.Slip) || !float.IsFinite(motion.Side)
            || !float.IsFinite(motion.DigMetres) || !(maxGap > 0))
        {
            Break();
            return false;
        }
        double step = (point - _previous).Length();
        if (!_active || step > maxGap || Vec3d.Dot(normal, _normal) < 0.70)
        {
            _active = true;
            _anchor = _previous = point;
            _normal = normal;
            _length = _phase = _distance = _slip = _side = _dug = 0;
            _pit = false;
            _digSite = point;
            return false;
        }
        float travel = (float)step;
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
        // A wheel can excavate a single patch without advancing the strip.
        // Keep the latch until the contact has left it, even across throttle pulses.
        if ((_pit || _dug > 0) && (point - _digSite).Length() > width * (_pit ? .85 : .30))
        {
            _pit = false;
            _dug = 0;
            _digSite = point;
        }
        if (!_pit)
        {
            if (_dug == 0) _digSite = point;
            _dug = motion.DigMetres > 0 ? _dug + motion.DigMetres : 0;
            if (_dug > width * .8f)
            {
                Vec3d axis = (roll - up * Vec3d.Dot(roll, up)).Normalized();
                if (axis != default)
                {
                    _pit = true;
                    _digSite = point;
                    strip = new TrackStrip(point, axis, up, width, width * 1.25f, _phase,
                        Math.Clamp(strength, 0, 1), 1, 0, TrackKind.Pit);
                    return true;
                }
            }
        }

        // Leave the old tip on the ground when the wheel backs up or turns
        // sharply. A little play keeps suspension chatter from drawing new strips.
        double threshold = Math.Clamp(width * .18, .02, .05);
        if (_length > 0)
        {
            Vec3d axis = (_tip - _anchor).Normalized();
            Vec3d move = point - _tip;
            double along = Vec3d.Dot(move, axis);
            if (along < -threshold || Math.Abs(Vec3d.Dot(move, Vec3d.Cross(axis, up))) > threshold)
            {
                Advance(_tip, normal);
                delta = move;
                vertical = Vec3d.Dot(delta, up);
                tangent = delta - up * vertical;
                length = tangent.Length();
            }
        }

        // Integrate over the actual path, so the last frame cannot paint an
        // entire strip. Shorter strips localize brief lockups and loss of grip.
        _distance += travel;
        _slip += travel * motion.Slip;
        _side += travel * motion.Side;
        double target = Math.Clamp(width * 2.4, .30, .95);
        if (Math.Abs(motion.Slip) > .45f || Math.Abs(motion.Side) > .25f
            || Math.Abs(_slip) > .35f * _distance || Math.Abs(_side) > .2f * _distance)
            target *= .5;
        if (!(_distance > 0) || length < threshold) return false;

        // Span the two ground samples, retaining the cross-slope, so the
        // texture stays pinned to the start even on a grade.
        Vec3d span = tangent + up * Math.Clamp(vertical, -.35 * length, .35 * length);
        double metres = span.Length();
        if (metres < _length + .008) return false;
        Vec3d forward = span * (1 / metres);
        Vec3d surface = (up - forward * Vec3d.Dot(up, forward)).Normalized();
        ReplacedLength = _length;
        _length = (float)metres;
        _tip = point;
        strip = new TrackStrip(_anchor + forward * (_length * .5), forward, surface, width, _length, _phase,
            Math.Clamp(strength, 0, 1), Math.Clamp(_slip / _distance, -1, 1), Math.Clamp(_side / _distance, -1, 1));
        _period = strip.Period;
        if (length >= target) Advance(point, normal);
        return true;
    }
}

/// <summary>A global, preallocated FIFO; reducing the limit retains the most recent marks.</summary>
internal sealed class TrackRing<T>(int capacity)
{
    private readonly T[] _entries = new T[capacity];
    private int _start, _count, _limit = capacity;
    private long _newest;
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

    public long Add(T entry)
    {
        if (_limit == 0) return 0;
        if (_count == _limit) DropOldest();
        _entries[(_start + _count) % _entries.Length] = entry;
        _count++;
        return ++_newest;
    }

    // Tickets increase across clears. The retained FIFO always spans the
    // last Count tickets, even after wraparound or a budget reduction.
    public bool Replace(long ticket, T entry)
    {
        long age = _newest - ticket;
        if ((ulong)age >= (ulong)_count) return false;
        _entries[(_start + _count - 1 - (int)age) % _entries.Length] = entry;
        return true;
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
