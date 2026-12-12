using System.Numerics;
using SkyFawkes.Geometry;

namespace SkyFawkes.Gpu;

/// <summary>
/// The size of a craft as the airflow sees it, from the box its parts fill. The heating and the lights need only that
/// much; the shape of the plasma itself comes from the craft's voxels on the GPU.
/// </summary>
/// <param name="FrontExtent">How far the box reaches upstream of its middle, m (and downstream: a box is symmetric).</param>
/// <param name="MajorRadius">Half-width across the flow the wider way, m.</param>
/// <param name="MinorRadius">Half-width across the flow the narrower way, m.</param>
/// <param name="BodyRadius">Radius of a disc of about the frontal area, m.</param>
/// <param name="Bluntness">0 sharp to 1 flat toward the flow: less for a craft long along it.</param>
public readonly record struct CraftShape(float FrontExtent, float MajorRadius, float MinorRadius, float BodyRadius, float Bluntness)
{
    /// <summary>Share of its box's elliptic cross-section a craft fills.</summary>
    public const float Fill = 0.8f;

    public const float LeastBluntness = 0.45f, MostBluntness = 0.9f;

    /// <summary>The shape of a box of these half extents (m, along the assembly axes) in this airflow.</summary>
    public static CraftShape FromBox(Vector3 half, Vector3 flow)
    {
        half = Vector3.Abs(half);
        if (!float.IsFinite(half.X + half.Y + half.Z)) return default;
        FlowFrame.Compute(flow, out Vector3 e1, out Vector3 e2);
        Vector3 f = Vector3.Cross(e1, e2);
        float along = Vector3.Dot(Vector3.Abs(f), half);
        // Second moments of the box's three half-axes across the flow: end-on they give back its half-widths.
        Vector3 a = e1 * half, b = e2 * half;
        float xx = a.LengthSquared(), yy = b.LengthSquared(), xy = Vector3.Dot(a, b);
        float middle = 0.5f * (xx + yy), spread = MathF.Sqrt(0.25f * (xx - yy) * (xx - yy) + xy * xy);
        float major = MathF.Sqrt(middle + spread), minor = MathF.Sqrt(MathF.Max(middle - spread, 0f));
        float body = MathF.Sqrt(major * minor * Fill);
        float slender = body > 0f ? along / body : 1f;
        return new CraftShape(along, major, minor, body, Math.Clamp(MostBluntness - 0.15f * (slender - 1f), LeastBluntness, MostBluntness));
    }
}
