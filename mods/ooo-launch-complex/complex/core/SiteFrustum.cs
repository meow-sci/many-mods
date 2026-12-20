using System;
using System.Numerics;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>The six planes of a camera's view in the site frame, normals pointing inward, for <see cref="ZoneCuller"/>.</summary>
public static class SiteFrustum
{
    /// <summary>
    /// Planes of a perspective camera: near, far, left, right, bottom, top. <paramref name="verticalFov"/> in radians,
    /// <paramref name="aspect"/> width over height.
    /// </summary>
    public static void FromCamera(Vector3 position, Vector3 forward, Vector3 up, float verticalFov, float aspect, float near, float far, Span<Plane> planes)
    {
        if (planes.Length < 6) throw new ArgumentException("needs room for six planes", nameof(planes));
        forward = Vector3.Normalize(forward);
        var right = Vector3.Cross(forward, up);
        if (right.LengthSquared() < 1e-12f) right = Vector3.Cross(forward, Math.Abs(forward.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY);
        right = Vector3.Normalize(right);
        var top = Vector3.Cross(right, forward);
        float tanY = MathF.Tan(verticalFov / 2), tanX = tanY * aspect;
        planes[0] = Through(forward, position + forward * near);
        planes[1] = Through(-forward, position + forward * far);
        planes[2] = Through(Vector3.Normalize(forward * tanX + right), position);
        planes[3] = Through(Vector3.Normalize(forward * tanX - right), position);
        planes[4] = Through(Vector3.Normalize(forward * tanY + top), position);
        planes[5] = Through(Vector3.Normalize(forward * tanY - top), position);
    }

    /// <summary>
    /// Could the shadow of a sphere reach this view? The light travels along <paramref name="lightDirection"/>.
    /// Clip the ray from the centre against the inward planes expanded by the sphere and filter radius. If the
    /// intervals never overlap, no point of the sphere can shadow a receiver in the view. Corners err on keeping it.
    /// </summary>
    public static bool CanCastInto(ReadOnlySpan<Plane> planes, Vector3 centre, float radius, Vector3 lightDirection)
    {
        float enter = 0, exit = float.PositiveInfinity;
        foreach (var plane in planes)
        {
            // distance + t * slope >= 0 for some t >= 0 shared by every plane.
            float distance = Plane.DotCoordinate(plane, centre) + radius;
            float slope = Vector3.Dot(plane.Normal, lightDirection);
            if (slope > 0) enter = MathF.Max(enter, -distance / slope);
            else if (slope < 0) exit = MathF.Min(exit, -distance / slope);
            else if (distance < 0) return false;
            if (enter > exit) return false;
        }
        return true;
    }

    private static Plane Through(Vector3 normal, Vector3 point) => new(normal, -Vector3.Dot(normal, point));
}
