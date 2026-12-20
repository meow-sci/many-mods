using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

public enum RayShapeKind { Box, Cylinder }

/// <summary>
/// A box or an upright cylinder in the site frame, centred on <see cref="Centre"/> and turned by <see cref="Yaw"/>
/// (radians, counter-clockwise about z). <see cref="Size"/> holds full extents: a box's x, y, z; a cylinder's
/// diameter, diameter, height.
/// </summary>
public readonly record struct RayShape(RayShapeKind Kind, Vector3 Centre, Vector3 Size, float Yaw);

/// <summary>
/// Pointing at things on the site (docs/complex/integration.md "Pointing and menus"): a ray from the camera against
/// named boxes and cylinders, nearest first, stopped by collider shapes in front. Sums in double; no allocation.
/// </summary>
public static class SiteRay
{
    /// <summary>
    /// Whether the ray from <paramref name="origin"/> along <paramref name="direction"/> meets the shape ahead, and
    /// how far along it first does (0 when it starts inside).
    /// </summary>
    public static bool Hit(in RayShape shape, Vector3 origin, Vector3 direction, out float distance)
    {
        if (Span(shape, origin, direction, out double enter, out double exit) && exit >= 0)
        {
            distance = (float)Math.Max(enter, 0);
            return true;
        }
        distance = float.PositiveInfinity;
        return false;
    }

    /// <summary>
    /// The index of the nearest target the ray meets within <paramref name="maximumDistance"/>, or -1 when it meets
    /// none or a blocker comes first. A blocker the ray starts inside does not block (the camera is in that building).
    /// </summary>
    public static int Nearest(ReadOnlySpan<RayShape> targets, ReadOnlySpan<RayShape> blockers, Vector3 origin, Vector3 direction,
        float maximumDistance, out float distance)
    {
        int best = -1;
        distance = float.PositiveInfinity;
        for (int i = 0; i < targets.Length; i++)
            if (Hit(targets[i], origin, direction, out float d) && d <= maximumDistance && d < distance)
            {
                best = i;
                distance = d;
            }
        if (best < 0) return -1;
        for (int i = 0; i < blockers.Length; i++)
            if (Span(blockers[i], origin, direction, out double enter, out double exit) && enter > 0 && exit >= enter && enter < distance)
            {
                distance = float.PositiveInfinity;
                return -1;
            }
        return best;
    }

    /// <summary>Where along the line the ray is inside the shape: [enter, exit]; false when the line misses it.</summary>
    private static bool Span(in RayShape shape, Vector3 origin, Vector3 direction, out double enter, out double exit)
    {
        double length = Math.Sqrt((double)direction.X * direction.X + (double)direction.Y * direction.Y + (double)direction.Z * direction.Z);
        enter = double.NegativeInfinity;
        exit = double.PositiveInfinity;
        if (!(length > 0)) return false;
        double c = Math.Cos(shape.Yaw), s = Math.Sin(shape.Yaw);
        double px = origin.X - shape.Centre.X, py = origin.Y - shape.Centre.Y, pz = origin.Z - shape.Centre.Z;
        double dx = direction.X / length, dy = direction.Y / length, dz = direction.Z / length;
        // Into the shape's own axes: turned back by its yaw.
        double ox = c * px + s * py, oy = -s * px + c * py;
        double ux = c * dx + s * dy, uy = -s * dx + c * dy;
        if (!Slab(pz, dz, shape.Size.Z / 2.0, ref enter, ref exit)) return false;
        if (shape.Kind == RayShapeKind.Box)
            return Slab(ox, ux, shape.Size.X / 2.0, ref enter, ref exit) && Slab(oy, uy, shape.Size.Y / 2.0, ref enter, ref exit);

        double r = shape.Size.X / 2.0;
        double a = ux * ux + uy * uy, b = ox * ux + oy * uy, k = ox * ox + oy * oy - r * r;
        if (a < 1e-12) return k <= 0;                     // along the axis: inside the circle or never
        double disc = b * b - a * k;
        if (disc < 0) return false;
        double root = Math.Sqrt(disc);
        enter = Math.Max(enter, (-b - root) / a);
        exit = Math.Min(exit, (-b + root) / a);
        return enter <= exit;
    }

    private static bool Slab(double origin, double direction, double half, ref double enter, ref double exit)
    {
        if (Math.Abs(direction) < 1e-12) return Math.Abs(origin) <= half;
        double t1 = (-half - origin) / direction, t2 = (half - origin) / direction;
        if (t1 > t2) (t1, t2) = (t2, t1);
        enter = Math.Max(enter, t1);
        exit = Math.Min(exit, t2);
        return enter <= exit;
    }
}
