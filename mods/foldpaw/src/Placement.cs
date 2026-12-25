using Brutal.Numerics;
using KSA;

namespace Foldpaw;

internal static class Placement
{
    internal static bool Separated(Gate gate, Gate? other) =>
        other == null || (gate.Center - other.Value.Center).Length() >= 2 * Gate.HalfWidth + .25;

    internal static double Surface(Celestial body, double3 up) =>
        body.MeanRadius + body.GetTerrainHeightFromDirCcf(up, accurate: true);

    internal static Gate? Pick(Celestial body, double3 shooter, double3 up, double3 eye,
        double3 direction, double3 offset, double3 normal)
    {
        if (!(offset.LengthSquared() > 0) || !double.IsFinite(offset.LengthSquared())) return null;
        var hit = eye + offset;
        var radial = double3.NormalizeOrZero(hit);
        double radius = Surface(body, radial);
        // Keep the original sill for the terrain itself. A mesh above it takes
        // precedence even if the camera ray would also reach the ground.
        if (normal.LengthSquared() < .99) normal = -direction;
        if (double3.Dot(normal, direction) > 0) normal = -normal;
        double altitude = hit.Length() - radius;
        if (altitude <= .20 && double3.Dot(normal, radial) > .93)
            return OnGround(body, shooter, radial * Math.Max(hit.Length(), radius));
        return Gate.OnFace(hit, normal, up, shooter - hit);
    }

    // Fallback for a missing shader. Intersect the planet's outer terrain bound,
    // then grow the step with distance to bound the work even on horizon rays.
    internal static Gate? Aim(Celestial body, double3 shooter, double3 eye, double3 direction)
    {
        double along = -double3.Dot(eye, direction);
        double radius2 = body.MaxTerrainRadius * body.MaxTerrainRadius - (eye + direction * along).LengthSquared();
        if (!(radius2 > 0) || !(direction.LengthSquared() > .99)) return null;
        double radius = Math.Sqrt(radius2);
        double lo = Math.Max(0, along - radius), end = along + radius;
        if (lo >= end) return null;
        double Height(double t)
        {
            var p = eye + direction * t;
            return p.Length() - Surface(body, double3.NormalizeOrZero(p));
        }
        double height = Height(lo);
        if (height <= 0) return OnGround(body, shooter, eye + direction * lo);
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
                return OnGround(body, shooter, eye + direction * hi);
            }
            lo = hi;
        }
        return null;
    }

    internal static Gate? OnGround(Celestial body, double3 shooter, double3 ground)
    {
        var up = double3.NormalizeOrZero(ground);
        var toShooter = shooter - ground;
        var horizontal = double3.NormalizeOrZero(toShooter - up * double3.Dot(up, toShooter));
        if (!(up.LengthSquared() > .99)) return null;
        if (!(horizontal.LengthSquared() > .99)) horizontal = Gate.Perpendicular(up);
        return new Gate(ground + up * (Gate.HalfHeight + .035), horizontal, up);
    }
}
