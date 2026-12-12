using System.Numerics;

namespace SkyFawkes.Geometry;

/// <summary>
/// The axes of a craft's box of gas (<c>GasPlacement</c>): an orthonormal basis (e1, e2) across the flow, obtained by the
/// minimal rotation carrying reference A onto the flow applied to reference B. It turns smoothly with the flow
/// everywhere except near flow == -A, an oblique direction no vehicle axis lines up with.
/// (e1, e2, flow) is right-handed: e2 = cross(flow, e1).
/// </summary>
public static class FlowFrame
{
    /// <summary>The direction whose frame is the reference; unit.</summary>
    public static Vector3 ReferenceA => new(0.36f, 0.48f, 0.8f);

    /// <summary>The first cross-flow axis of that frame; unit, perpendicular to A.</summary>
    public static Vector3 ReferenceB => new(0.8f, -0.6f, 0f);

    /// <param name="flow">Downstream flow direction; normalised here, +Z for a zero or non-finite vector.</param>
    /// <param name="e1">First cross-flow axis.</param>
    /// <param name="e2">Second cross-flow axis, cross(flow, e1).</param>
    public static void Compute(Vector3 flow, out Vector3 e1, out Vector3 e2)
    {
        Vector3 a = ReferenceA, b = ReferenceB;
        Vector3 f = UnitOrZ(flow);
        float k = Vector3.Dot(f, b) / MathF.Max(1f + Vector3.Dot(f, a), 1.0e-4f);
        Vector3 raw = b - (a + f) * k;
        float length = raw.Length();
        if (length > 1.0e-6f && float.IsFinite(length))
        {
            e1 = raw / length;
        }
        else
        {
            // Only reachable in a vanishing neighbourhood of -A, where the rotation is undefined.
            Vector3 helper = MathF.Abs(f.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY;
            e1 = Vector3.Normalize(Vector3.Cross(helper, f));
        }

        e2 = Vector3.Cross(f, e1);
    }

    /// <summary>Unit vector along <paramref name="direction"/>; +Z for a zero or non-finite input.</summary>
    private static Vector3 UnitOrZ(Vector3 direction)
    {
        double x = direction.X, y = direction.Y, z = direction.Z;
        double length = Math.Sqrt(x * x + y * y + z * z);
        return length > 1.0e-12 && double.IsFinite(length)
            ? new Vector3((float)(x / length), (float)(y / length), (float)(z / length))
            : Vector3.UnitZ;
    }
}
