using Brutal.Numerics;

namespace Foldpaw;

/// <summary>A rectangular opening in metres, fixed to the parent body's rotating frame (CCF).
/// Normal faces the shooter. Both axes must be perpendicular unit vectors.</summary>
internal readonly record struct Gate(double3 Center, double3 Normal, double3 Up, double StandOff = 0, bool Ceiling = false)
{
    internal const double HalfWidth = 0.575;
    internal const double HalfHeight = 0.85;
    internal double3 Right => double3.Cross(Up, Normal);

    internal Gate Transform(double3 translation, doubleQuat rotation) => this with
    {
        Center = translation + double3.Transform(Center, rotation),
        Normal = double3.Transform(Normal, rotation), Up = double3.Transform(Up, rotation)
    };

    // Express the previous sample in the current frame of the same moving gate.
    internal double3 Follow(Gate previous, double3 point)
    {
        var v = point - previous.Center;
        return Center + Right * double3.Dot(v, previous.Right) + Up * double3.Dot(v, previous.Up)
            + Normal * double3.Dot(v, previous.Normal);
    }

    // Grow from the sill, from the lintel on ceilings, or around the hit on walls.
    // Only the drawing pass uses this frame. The physical plane never moves.
    internal Gate Visual(double scale) => StandOff > 0 ? this :
        this with { Center = Center + Up * ((scale - 1) * HalfHeight * (Ceiling ? -1 : 1)) };

    // Keep the picture on the wall, but transfer before a solid collider stops the suit.
    internal Gate Transit => StandOff == 0 ? this : this with { Center = Center + Normal * StandOff, StandOff = 0 };

    // n points out of the picked face. Project its yaw into the kitten's horizontal
    // plane. A floor or ceiling has no stable yaw, so face the shooter there.
    internal static Gate? OnFace(double3 hit, double3 n, double3 up, double3 towardShooter)
    {
        n = double3.NormalizeOrZero(n);
        up = double3.NormalizeOrZero(up);
        if (!(n.LengthSquared() > .99 && up.LengthSquared() > .99)) return null;
        double slope = double3.Dot(n, up);
        var planar = n - up * slope;
        bool deck = planar.LengthSquared() < .03;
        var forward = double3.NormalizeOrZero(deck ? towardShooter - up * double3.Dot(towardShooter, up) : planar);
        if (!(forward.LengthSquared() > .99)) forward = Perpendicular(up);

        // Offset by the rectangle's support distance along the face normal. This
        // leaves 5 cm between the nearest edge and a tilted plane, even upside down.
        double reach = HalfHeight * Math.Abs(slope) + HalfWidth * Math.Abs(double3.Dot(n, double3.Cross(up, forward)));
        return new Gate(hit + n * (.05 + reach), forward, up, deck ? 0 : .50, deck && slope < 0);
    }

    internal static double3 Perpendicular(double3 up) =>
        double3.NormalizeOrZero(double3.Cross(up, Math.Abs(up.Z) < .9 ? double3.UnitZ : double3.UnitX));

    // Reverse the horizontal and depth axes together. Flipping only depth would
    // reflect the viewpoint and cannot be represented by a body quaternion.
    internal double3 MapDirection(double3 vector, Gate exit) =>
        exit.Up * double3.Dot(vector, Up)
        - exit.Right * double3.Dot(vector, Right)
        - exit.Normal * double3.Dot(vector, Normal);

    internal double3 MapPoint(double3 point, Gate exit) => exit.Center + MapDirection(point - Center, exit);

    internal doubleQuat RotationTo(Gate exit) =>
        doubleQuat.Normalize(doubleQuat.CreateFromRotationMatrix(new double4x4
        {
            X = new double4(MapDirection(double3.UnitX, exit), 0),
            Y = new double4(MapDirection(double3.UnitY, exit), 0),
            Z = new double4(MapDirection(double3.UnitZ, exit), 0),
            W = double4.UnitW
        }));

    internal double Depth(double3 point) => double3.Dot(point - Center, Normal);

    // Test the centre of mass where the segment actually pierced the aperture.
    // Infinity is a miss, so a long step through both gates chooses the first.
    internal double CrossingFraction(double3 previous, double3 current)
    {
        double start = Depth(previous);
        double end = Depth(current);
        if (!(start > 0 && end <= 0)) return double.PositiveInfinity;
        double t = start / (start - end);
        double3 offset = previous - Center + (current - previous) * t;
        return Math.Abs(double3.Dot(offset, Right)) <= HalfWidth &&
               Math.Abs(double3.Dot(offset, Up)) <= HalfHeight ? t : double.PositiveInfinity;
    }
}

internal readonly record struct Link(Gate Pink, Gate Yellow, Gate? OldPink = null, Gate? OldYellow = null,
    bool EnterPink = true, bool EnterYellow = true);

/// <summary>One segment per traveller. Test every gate before committing the earliest hit.</summary>
internal sealed class Crossing
{
    private double3? _previous;

    internal int LinkIndex { get; private set; }
    internal void Reset() => _previous = null;

    internal int Step(double3 current, Gate first, Gate second, out double3 destination) =>
        Step(current, [new Link(first, second)], out destination, out _, out _);

    internal int Step(double3 current, ReadOnlySpan<Link> links, out double3 destination, out Gate entry, out Gate exit)
    {
        destination = current;
        var previous = _previous;
        _previous = current;
        entry = exit = default;
        if (!previous.HasValue) return 0;
        double best = double.PositiveInfinity;
        int hit = 0;
        for (int i = 0; i < links.Length; i++)
        {
            ref readonly var link = ref links[i];
            var first = link.Pink.Transit;
            var second = link.Yellow.Transit;
            double a = link.EnterPink ? first.CrossingFraction(link.OldPink is { } p
                ? first.Follow(p.Transit, previous.Value) : previous.Value, current) : double.PositiveInfinity;
            double b = link.EnterYellow ? second.CrossingFraction(link.OldYellow is { } y
                ? second.Follow(y.Transit, previous.Value) : previous.Value, current) : double.PositiveInfinity;
            if (!(Math.Min(a, b) < best)) continue;
            LinkIndex = i;
            best = Math.Min(a, b);
            (entry, exit, hit) = a <= b ? (first, second, 1) : (second, first, 2);
        }
        if (hit == 0) return 0;
        destination = entry.MapPoint(current, exit);
        // Keep the remainder of the step. Even an exact plane hit should
        // emerge clear of numerical jitter. Never sweep the teleport itself.
        const double clearance = 0.04;
        destination += exit.Normal * Math.Max(0, clearance - exit.Depth(destination));
        _previous = destination;
        return hit;
    }
}
