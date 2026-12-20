using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>A symmetric 3 x 3 matrix: an inertia tensor, kg m2.</summary>
internal struct Sym3
{
    public float XX, YY, ZZ, XY, XZ, YZ;

    public Sym3(float xx, float yy, float zz, float xy, float xz, float yz)
    {
        XX = xx; YY = yy; ZZ = zz; XY = xy; XZ = xz; YZ = yz;
    }

    public static Sym3 Iso(float v) => new(v, v, v, 0, 0, 0);

    /// <summary>A body symmetric about <paramref name="axis"/> (unit): polar about it, transverse across.</summary>
    public static Sym3 Axial(Vector3 axis, float polar, float transverse)
    {
        float d = polar - transverse;
        return new Sym3(transverse + d * axis.X * axis.X, transverse + d * axis.Y * axis.Y, transverse + d * axis.Z * axis.Z,
            d * axis.X * axis.Y, d * axis.X * axis.Z, d * axis.Y * axis.Z);
    }

    /// <summary>Inertia of a point mass at <paramref name="r"/> about the origin: m (|r|^2 1 - r r^T).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Sym3 PointMass(float m, Vector3 r) => new(m * (r.Y * r.Y + r.Z * r.Z), m * (r.X * r.X + r.Z * r.Z),
        m * (r.X * r.X + r.Y * r.Y), -m * r.X * r.Y, -m * r.X * r.Z, -m * r.Y * r.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 Mul(Vector3 v) =>
        new(XX * v.X + XY * v.Y + XZ * v.Z, XY * v.X + YY * v.Y + YZ * v.Z, XZ * v.X + YZ * v.Y + ZZ * v.Z);

    public static Sym3 operator +(Sym3 a, Sym3 b) =>
        new(a.XX + b.XX, a.YY + b.YY, a.ZZ + b.ZZ, a.XY + b.XY, a.XZ + b.XZ, a.YZ + b.YZ);

    public static Sym3 operator -(Sym3 a, Sym3 b) =>
        new(a.XX - b.XX, a.YY - b.YY, a.ZZ - b.ZZ, a.XY - b.XY, a.XZ - b.XZ, a.YZ - b.YZ);

    public static Sym3 operator *(Sym3 a, float s) => new(a.XX * s, a.YY * s, a.ZZ * s, a.XY * s, a.XZ * s, a.YZ * s);

    /// <summary>R I R^T for the rotation <paramref name="q"/>: the same body turned.</summary>
    public readonly Sym3 Rotate(Quaternion q)
    {
        var m = Matrix4x4.CreateFromQuaternion(q);   // row vectors: v' = v M, so R = M^T
        // Columns of R are the rows of M.
        var c0 = new Vector3(m.M11, m.M12, m.M13);
        var c1 = new Vector3(m.M21, m.M22, m.M23);
        var c2 = new Vector3(m.M31, m.M32, m.M33);
        // R I R^T = sum_ij I_ij c_i c_j^T; with t_i = R I e_i = sum_j I_ij c_j it is sum_i t_i c_i^T.
        Vector3 t0 = XX * c0 + XY * c1 + XZ * c2;
        Vector3 t1 = XY * c0 + YY * c1 + YZ * c2;
        Vector3 t2 = XZ * c0 + YZ * c1 + ZZ * c2;
        return new Sym3(
            t0.X * c0.X + t1.X * c1.X + t2.X * c2.X,
            t0.Y * c0.Y + t1.Y * c1.Y + t2.Y * c2.Y,
            t0.Z * c0.Z + t1.Z * c1.Z + t2.Z * c2.Z,
            t0.X * c0.Y + t1.X * c1.Y + t2.X * c2.Y,
            t0.X * c0.Z + t1.X * c1.Z + t2.X * c2.Z,
            t0.Y * c0.Z + t1.Y * c1.Z + t2.Y * c2.Z);
    }

    public static Sym3 FromMatrix(in Matrix4x4 m) => new(m.M11, m.M22, m.M33, 0.5f * (m.M12 + m.M21), 0.5f * (m.M13 + m.M31),
        0.5f * (m.M23 + m.M32));

    public readonly Matrix4x4 ToMatrix() => new(XX, XY, XZ, 0, XY, YY, YZ, 0, XZ, YZ, ZZ, 0, 0, 0, 0, 1);

    public readonly float Trace => XX + YY + ZZ;

    /// <summary>True when every eigenvalue is above <paramref name="floor"/> (a Cholesky of I - floor).</summary>
    public readonly bool AllAbove(float floor)
    {
        double a = XX - floor, b = YY - floor, c = ZZ - floor;
        if (!(a > 0)) return false;
        double l10 = XY / a, l20 = XZ / a;
        double d1 = b - l10 * XY;
        if (!(d1 > 0)) return false;
        double l21 = (YZ - l20 * XY) / d1;
        double d2 = c - l20 * XZ - l21 * l21 * d1;
        return d2 > 0;
    }

    public readonly bool IsFinite => float.IsFinite(XX + YY + ZZ + XY + XZ + YZ);
}
