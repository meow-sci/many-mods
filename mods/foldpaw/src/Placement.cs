using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static class Placement
{
    internal const double Range = 75;

    internal static bool Separated(Gate gate, Gate? other) =>
        other == null || (gate.Center - other.Value.Center).Length() >= 2 * Gate.HalfWidth + .25;

    internal static double Surface(Celestial body, double3 up) =>
        body.MeanRadius + body.GetTerrainHeightFromDirCcf(up, accurate: true);

    // Only march the part of the camera ray within reach of the kitten. Refine the first
    // terrain intersection so shallow shots do not slide when the camera zoom changes.
    internal static Gate? Aim(Celestial body, double3 shooter, double3 eye, double3 direction)
    {
        var offset = shooter - eye;
        double along = double3.Dot(offset, direction);
        double radius2 = Range * Range - (offset - direction * along).LengthSquared();
        if (!(radius2 > 0) || !(direction.LengthSquared() > .99)) return null;
        double radius = Math.Sqrt(radius2);
        double lo = Math.Max(.01, along - radius), end = along + radius;
        if (lo >= end) return null;
        double Height(double t)
        {
            var p = eye + direction * t;
            return p.Length() - Surface(body, p.Normalized());
        }
        double height = Height(lo);
        if (!(height > 0)) return null;
        while (lo < end)
        {
            double hi = Math.Min(end, lo + Math.Clamp(height * .75, .75, 8));
            height = Height(hi);
            if (height <= 0)
            {
                for (int i = 0; i < 10; i++)
                {
                    double mid = (lo + hi) * .5;
                    if (Height(mid) > 0) lo = mid;
                    else hi = mid;
                }
                return OnGround(body, shooter, eye + direction * hi);
            }
            lo = hi;
        }
        return null;
    }

    internal static Gate? OnGround(Celestial body, double3 shooter, double3 ground)
    {
        double3 up = double3.NormalizeOrZero(ground);
        double3 toShooter = shooter - ground;
        double3 horizontal = toShooter - up * double3.Dot(up, toShooter);
        if (!(horizontal.Length() >= 1.2 && toShooter.Length() <= Range)) return null;
        return new Gate(ground + up * (Gate.HalfHeight + .035), horizontal.Normalized(), up);
    }
}
