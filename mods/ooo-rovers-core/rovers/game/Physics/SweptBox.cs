using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Boxes swept over one step, for the broad phase of docs/rovers/integration.md, "One step" 4: a wheel's from its hub
/// now to its hub after the step, a moving obstacle's by its own velocity and spin, so two craft closing fast see each
/// other in the step before they touch.
/// </summary>
internal static class SweptBox
{
    /// <summary>A wheel's box over the step: both hub places, grown by its reach.</summary>
    public static void Wheel(Vector3 hubNow, Vector3 hubNext, float reach, out Vector3 min, out Vector3 max)
    {
        var grow = new Vector3(reach);
        min = Vector3.Min(hubNow, hubNext) - grow;
        max = Vector3.Max(hubNow, hubNext) + grow;
    }

    /// <summary>
    /// Grows a shape's bounds by where its body takes it in <paramref name="dt"/>: along the velocity, and on all sides
    /// by the spin times the farthest the shape reaches from the body's centre of mass.
    /// </summary>
    public static void Moving(ref Vector3 min, ref Vector3 max, Vector3 linear, Vector3 angular, Vector3 bodyCentre, float dt)
    {
        Vector3 travel = linear * dt;
        Vector3 centre = (min + max) * 0.5f;
        float arm = Vector3.Distance(centre, bodyCentre) + ((max - min) * 0.5f).Length();
        var spin = new Vector3(angular.Length() * arm * dt);
        min += Vector3.Min(travel, Vector3.Zero) - spin;
        max += Vector3.Max(travel, Vector3.Zero) + spin;
    }

    public static bool Overlaps(Vector3 aMin, Vector3 aMax, Vector3 bMin, Vector3 bMax) =>
        aMin.X <= bMax.X && aMin.Y <= bMax.Y && aMin.Z <= bMax.Z && aMax.X >= bMin.X && aMax.Y >= bMin.Y && aMax.Z >= bMin.Z;
}
