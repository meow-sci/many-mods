using Brutal.Numerics;
using KSA;

namespace Stargato;

internal static class Placement
{
    internal static bool Separated(Gate gate, Gate? other) =>
        other == null || (gate.Center - other.Value.Center).Length() >= 2 * Gate.HalfWidth + .25;

    internal static double Surface(Celestial body, double3 up) =>
        body.MeanRadius + body.GetTerrainHeightFromDirCcf(up, accurate: true);

    internal static Gate? Pick(double3 shooter, double3 up, double3 eye,
        double3 direction, double3 offset, double3 normal)
    {
        if (!(offset.LengthSquared() > 0) || !double.IsFinite(offset.LengthSquared())) return null;
        var hit = eye + offset;
        if (!(normal.LengthSquared() > .99)) normal = -direction;
        if (double3.Dot(normal, direction) > 0) normal = -normal;
        var toward = shooter - hit;
        if (double3.Cross(toward, normal).LengthSquared() < 1e-8) toward = -direction;
        return Gate.OnFace(hit, normal, up, toward);
    }

    // First contact before any vehicle hit, while waiting for the rendered pixel.
    internal static double3? Aim(Celestial body, double3 eye, double3 direction, double limit)
    {
        double along = -double3.Dot(eye, direction);
        double radius2 = body.MaxTerrainRadius * body.MaxTerrainRadius - (eye + direction * along).LengthSquared();
        if (!(radius2 > 0) || !(direction.LengthSquared() > .99)) return null;
        double radius = Math.Sqrt(radius2);
        double lo = Math.Max(0, along - radius), end = Math.Min(limit, along + radius);
        if (lo >= end) return null;
        double Height(double t)
        {
            var p = eye + direction * t;
            return p.Length() - Surface(body, double3.NormalizeOrZero(p));
        }
        double height = Height(lo);
        if (height <= 0) return eye + direction * lo;
        while (lo < end)
        {
            double hi = Math.Min(end, lo + Math.Max(.4 + lo * .04, height * .75));
            height = Height(hi);
            if (height <= 0)
            {
                for (int i = 0; i < 40 && hi - lo > .001; i++)
                {
                    double mid = (lo + hi) * .5;
                    if (Height(mid) > 0) lo = mid;
                    else hi = mid;
                }
                return eye + direction * hi;
            }
            lo = hi;
        }
        return null;
    }

    internal static double3 TerrainNormal(Celestial body, double3 ground)
    {
        var radial = double3.NormalizeOrZero(ground);
        var x = Gate.Perpendicular(radial) * .25;
        var y = double3.Cross(radial, x);
        double3 Point(double3 offset)
        {
            var dir = double3.NormalizeOrZero(ground + offset);
            return dir * Surface(body, dir);
        }
        return double3.NormalizeOrZero(double3.Cross(Point(x) - Point(-x), Point(y) - Point(-y)));
    }

    // Upright fixture for scripted traversal scenarios only.
    internal static Gate? OnGround(Celestial body, double3 shooter, double3 ground)
    {
        var up = double3.NormalizeOrZero(ground);
        var toShooter = shooter - ground;
        var horizontal = double3.NormalizeOrZero(toShooter - up * double3.Dot(up, toShooter));
        if (!(up.LengthSquared() > .99)) return null;
        if (!(horizontal.LengthSquared() > .99)) horizontal = Gate.Perpendicular(up);
        return new Gate(ground + up * (Gate.HalfHeight + .035), horizontal, up, Hinged: true);
    }
}
