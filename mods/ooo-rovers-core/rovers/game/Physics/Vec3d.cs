using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// A double precision vector for positions on a body (centre-to-surface distances need more digits than a float has).
/// Game-free so the height cache can be tested headless; the adapter converts from the game's own vectors.
/// </summary>
internal readonly record struct Vec3d(double X, double Y, double Z)
{
    public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3d operator *(Vec3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static Vec3d operator -(Vec3d a) => new(-a.X, -a.Y, -a.Z);

    public static double Dot(Vec3d a, Vec3d b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static Vec3d Cross(Vec3d a, Vec3d b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    public double Length() => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>The unit vector, or zero for a zero or non-finite vector.</summary>
    public Vec3d Normalized()
    {
        double length = Length();
        return length > 0 && double.IsFinite(length) ? this * (1 / length) : default;
    }

    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);

    public Vector3 ToFloat() => new((float)X, (float)Y, (float)Z);

    /// <summary>Rotates by a unit quaternion, in double precision.</summary>
    public Vec3d Rotate(Quaternion q)
    {
        double qx = q.X, qy = q.Y, qz = q.Z, qw = q.W;
        // t = 2 q.xyz x v; v' = v + w t + q.xyz x t
        double tx = 2 * (qy * Z - qz * Y), ty = 2 * (qz * X - qx * Z), tz = 2 * (qx * Y - qy * X);
        return new(X + qw * tx + (qy * tz - qz * ty), Y + qw * ty + (qz * tx - qx * tz), Z + qw * tz + (qx * ty - qy * tx));
    }
}
