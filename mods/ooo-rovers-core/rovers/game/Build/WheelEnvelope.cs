using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>The axis-aligned half extents of a cylindrical wheel in the assembly frame.</summary>
internal static class WheelEnvelope
{
    public static Vector3 HalfExtents(Vector3 axis, float radius, float width)
    {
        Vector3 along = Vector3.Abs(axis);
        Vector3 radial = new(
            MathF.Sqrt(MathF.Max(0, 1 - along.X * along.X)),
            MathF.Sqrt(MathF.Max(0, 1 - along.Y * along.Y)),
            MathF.Sqrt(MathF.Max(0, 1 - along.Z * along.Z)));
        return radius * radial + (width * 0.5f) * along;
    }
}
