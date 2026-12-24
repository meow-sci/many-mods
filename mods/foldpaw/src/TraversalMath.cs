using Brutal.Numerics;

namespace Foldpaw;

/// <summary>A rectangular opening in metres, fixed to the parent body's rotating frame (CCF).
/// Normal faces the shooter. Both axes must be perpendicular unit vectors.</summary>
internal readonly record struct Gate(double3 Center, double3 Normal, double3 Up)
{
    internal const double HalfWidth = 0.575;
    internal const double HalfHeight = 0.85;
    internal double3 Right => double3.Cross(Up, Normal);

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

/// <summary>Each pair gets its own sample history. No simulation time or frame-rate assumptions.</summary>
internal sealed class Crossing
{
    private double3? _previous;

    internal void Reset() => _previous = null;

    internal int Step(double3 current, Gate first, Gate second, out double3 destination)
    {
        destination = current;
        double3 previous = _previous ?? current;
        _previous = current;
        double a = first.CrossingFraction(previous, current);
        double b = second.CrossingFraction(previous, current);
        if (!double.IsFinite(Math.Min(a, b))) return 0;
        Gate entry = a <= b ? first : second;
        Gate exit = a <= b ? second : first;
        destination = entry.MapPoint(current, exit);
        // Keep the remainder of the step. Even an exact plane hit should
        // emerge clear of numerical jitter. Never sweep the teleport itself.
        const double clearance = 0.04;
        destination += exit.Normal * Math.Max(0, clearance - exit.Depth(destination));
        _previous = destination;
        return a <= b ? 1 : 2;
    }
}
