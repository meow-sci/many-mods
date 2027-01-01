using Brutal.Numerics;

namespace Stargato;

/// <summary>A trapezoidal opening in metres, fixed to the parent body's rotating frame (CCF).
/// Normal faces the shooter. Both axes must be perpendicular unit vectors.</summary>
internal readonly record struct Gate(double3 Center, double3 Normal, double3 Up,
    double StandOff = 0, float Scale = 1, bool Hinged = false, double3 Support = default)
{
    internal const double HalfWidth = 0.71875;
    internal const double HalfHeight = 1.0625;
    internal double3 Right => double3.Cross(Up, Normal);

    internal Gate Transform(double3 translation, doubleQuat rotation) => this with
    {
        Center = translation + double3.Transform(Center, rotation),
        Normal = double3.Transform(Normal, rotation), Up = double3.Transform(Up, rotation),
        Support = double3.Transform(Support, rotation)
    };

    // Express the previous sample in the current frame of the same moving gate.
    internal double3 Follow(Gate previous, double3 point)
    {
        var v = point - previous.Center;
        return Center + Right * double3.Dot(v, previous.Right) + Up * double3.Dot(v, previous.Up)
            + Normal * double3.Dot(v, previous.Normal);
    }

    internal double3 Bottom => Center - Up * (HalfHeight * Scale);

    // Work in the owning mount frame. After any pivot or tilt, these are
    // still the two tangents of the visible plane, including on moving decks.
    internal Gate Move(double right, double up) => this with { Center = Center + Right * right + Up * up };

    internal double3 Axis(int index) => index switch { 0 => Right, 1 => Up, _ => Normal };

    // Project the displacement onto the same axes as the visible arrows.
    internal double3 OffsetsFrom(Gate placed)
    {
        var d = Center - placed.Center;
        return new(double3.Dot(d, Right), double3.Dot(d, Up), double3.Dot(d, Normal));
    }

    // Intrinsic XYZ Euler angles of the current basis relative to placement.
    // At a quarter turn about Y, X and Z coincide. Fold Z into X there.
    internal double3 AnglesFrom(Gate placed)
    {
        var right = placed.Right;
        double sinY = double3.Dot(right, Normal);
        double ny = double3.Dot(placed.Up, Normal), nz = double3.Dot(placed.Normal, Normal);
        double cosY = Math.Sqrt(ny * ny + nz * nz);
        double y = Math.Atan2(sinY, cosY);
        double x, z;
        if (cosY < 1e-8)
        {
            x = Math.Atan2(sinY * double3.Dot(placed.Up, Right), double3.Dot(placed.Up, Up));
            z = 0;
        }
        else
        {
            x = Math.Atan2(-ny, nz);
            z = Math.Atan2(-double3.Dot(right, Up), double3.Dot(right, Right));
            // Prefer the equivalent solution that keeps a lone Y turn on Y
            // as it passes 90 degrees, avoiding two spurious half turns.
            if (Math.Abs(x) + Math.Abs(z) > Math.PI)
            {
                x -= Math.CopySign(Math.PI, x);
                y = Math.CopySign(Math.PI, y) - y;
                z -= Math.CopySign(Math.PI, z);
            }
        }
        return new double3(x, y, z) * (180 / Math.PI);
    }

    internal Gate Translate(int axis, double metres)
    {
        var delta = Axis(axis) * metres;
        // When lifting a flush gate away from its support, consume the
        // collision clearance so a floating gate transfers at its image.
        double clearance = Math.Max(0, StandOff - Math.Max(0, double3.Dot(delta, Normal)));
        return this with
        {
            Center = Center + delta, StandOff = clearance,
            Support = StandOff > 0 ? Support * (clearance / StandOff) : Support
        };
    }

    // Editor rings turn about the opening's centre. The placement hinge is separate.
    internal Gate Turn(int axis, float degrees)
    {
        if (degrees == 0) return this;
        var rotation = doubleQuat.CreateFromAxisAngle(Axis(axis), degrees * Math.PI / 180);
        var normal = double3.NormalizeOrZero(double3.Transform(Normal, rotation));
        var up = double3.NormalizeOrZero(double3.Transform(Up, rotation));
        return this with
        {
            Normal = normal, Up = up, StandOff = Math.Max(0, double3.Dot(Support, normal)),
            Hinged = Hinged && double3.Dot(up, Up) > .99999
        };
    }

    internal Gate Resize(float scale) => this with
    {
        Center = Hinged ? Bottom + Up * (HalfHeight * scale) : Center,
        Scale = scale
    };

    // The image is on the surface. The traveller's centre must reach the
    // transfer plane before the solid wall or floor arrests the suit.
    internal Gate Transit => StandOff == 0 ? this : this with { Center = Center + Normal * StandOff, StandOff = 0 };

    internal static Gate? OnFace(double3 hit, double3 n, double3 up, double3 towardShooter)
    {
        n = double3.NormalizeOrZero(n);
        up = double3.NormalizeOrZero(up);
        if (!(n.LengthSquared() > .99 && up.LengthSquared() > .99)) return null;
        double slope = double3.Dot(n, up);
        // On a deck the near edge is the hinge. Pulling up raises the far
        // edge and leaves the open side facing the shooter.
        var vertical = Math.Abs(slope) > .85 ? -towardShooter : up;
        var tangent = double3.NormalizeOrZero(vertical - n * double3.Dot(n, vertical));
        if (!(tangent.LengthSquared() > .99)) tangent = Perpendicular(n);
        double clearance = Math.Abs(slope) > .65 ? .7 : .5;
        return new Gate(hit + n * .05, n, tangent, clearance, Support: n * clearance);
    }

    // Stand the gate on the picked point. The surface normal becomes its
    // up axis and the front faces the shooter along the surface.
    internal Gate StandAtHit(double3 towardShooter)
    {
        var front = towardShooter - Normal * double3.Dot(towardShooter, Normal);
        front = front.LengthSquared() > 1e-8 ? double3.NormalizeOrZero(front) : -Up;
        return this with
        {
            Center = Center + Normal * (HalfHeight * Scale),
            Normal = front, Up = Normal, StandOff = 0, Hinged = true
        };
    }

    internal static float Snap(float degrees)
    {
        degrees = Math.Clamp(degrees, -180, 180);
        float stop = MathF.Round(degrees / 90) * 90;
        return Math.Abs(degrees - stop) <= 6 ? stop : degrees;
    }

    // Always rotate the initial frame, never the previous mouse sample.
    internal Gate Rotate(float degrees, bool pivot)
    {
        if (degrees == 0) return this;
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        var up = pivot ? Up * cos + Normal * sin : Up;
        var normal = Normal * cos + (pivot ? -Up : Right) * sin;
        // Recompute from the original support so lowering a standing gate
        // to the deck restores its clearance, even across separate drags.
        double clearance = double3.Dot(Support, normal);
        return this with
        {
            Normal = normal,
            Up = up,
            Center = pivot ? Bottom + up * (HalfHeight * Scale) : Center,
            Hinged = (pivot || Hinged) && (Support.LengthSquared() == 0 || double3.Dot(up, Support) > .001),
            StandOff = clearance > .001 ? clearance : 0
        };
    }

    internal bool Contains(double3 offset)
    {
        double y = double3.Dot(offset, Up) / (HalfHeight * Scale);
        return Math.Abs(y) <= 1 && Math.Abs(double3.Dot(offset, Right)) <= HalfWidth * Scale * (1.1 - .1 * y);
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
        return Contains(offset) ? t : double.PositiveInfinity;
    }
}

internal readonly record struct Link(Gate Solid, Gate Dashed, Gate? OldSolid = null, Gate? OldDashed = null,
    bool EnterSolid = true, bool EnterDashed = true);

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
            var first = link.Solid.Transit;
            var second = link.Dashed.Transit;
            double a = link.EnterSolid ? first.CrossingFraction(link.OldSolid is { } p
                ? first.Follow(p.Transit, previous.Value) : previous.Value, current) : double.PositiveInfinity;
            double b = link.EnterDashed ? second.CrossingFraction(link.OldDashed is { } y
                ? second.Follow(y.Transit, previous.Value) : previous.Value, current) : double.PositiveInfinity;
            if (!(Math.Min(a, b) < best)) continue;
            LinkIndex = i;
            best = Math.Min(a, b);
            (entry, exit, hit) = a <= b ? (first, second, 1) : (second, first, 2);
        }
        if (hit == 0) return 0;
        destination = entry.MapPoint(current, exit);
        if (entry.Scale != exit.Scale)
        {
            // Scale the contact point within the aperture, never velocity,
            // the traveller's body or the rest of the physics step.
            ref readonly var link = ref links[LinkIndex];
            var old = hit == 1 ? link.OldSolid : link.OldDashed;
            var start = old is { } g ? entry.Follow(g.Transit, previous.Value) : previous.Value;
            var contact = start - entry.Center + (current - start) * best;
            destination += entry.MapDirection(contact, exit) * ((double)exit.Scale / entry.Scale - 1);
        }
        // Keep the remainder of the step. Even an exact plane hit should
        // emerge clear of numerical jitter. Never sweep the teleport itself.
        const double clearance = 0.04;
        destination += exit.Normal * Math.Max(0, clearance - exit.Depth(destination));
        _previous = destination;
        return hit;
    }
}

internal static class TransitPitch
{
    // Gate-relative m/s. Keep a walking crossing full and a fast flyby intelligible.
    internal static float At(double speed) =>
        double.IsFinite(speed) ? (float)Math.Clamp(.88 + .04 * speed, .88, 2) : 1f;
}
