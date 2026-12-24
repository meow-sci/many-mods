using System;

namespace MeowSci.Home2.Core;

/// <summary>How far a sphere is from the drum's solid, and how long it can fly before the two can meet.</summary>
/// <remarks>The solid is taken as a body of revolution, so the drum's spin moves no surface towards the sphere and the
/// closing speed is the speed against the drum's centre alone. The gaps between spokes count as solid.</remarks>
internal static class WallDistance
{
    /// <summary>The game's own margin (<c>PairFreeFlight.ContactMarginMeters</c>).</summary>
    public const double MarginM = 2.0;

    /// <summary>Distance from a sphere's surface to the nearest solid; negative when the sphere reaches into it.</summary>
    public static double FromSphere(DrumDims dims, Vec3 centre, double sphereRadius)
    {
        double r = Math.Sqrt(centre.Y * centre.Y + centre.Z * centre.Z);
        double nearest = double.PositiveInfinity;
        foreach (ProfileRect rect in dims.Profile) nearest = Math.Min(nearest, rect.Distance(centre.X, r));
        return nearest - sphereRadius;
    }

    /// <summary>The stock free-flight estimate (<c>PairFreeFlight.ComputeApproach</c>), from the distance to the wall.</summary>
    public static double FreeFlightTime(double distance, double closingSpeed, double relativeAcceleration)
    {
        double gap = Math.Max(distance - MarginM, 0.0);
        double rate = closingSpeed + Math.Sqrt(closingSpeed * closingSpeed + 2.0 * relativeAcceleration * gap);
        return rate > 0.0 ? 2.0 * gap / rate : double.PositiveInfinity;
    }

    /// <summary>Whether the contact solver has to look at the pair.</summary>
    public static bool IsNear(double distance, double sphereRadius, double closingSpeed, double contactStep)
        => Math.Max(distance - MarginM, 0.0) <= Math.Max(Math.Max(10.0, 4.0 * sphereRadius), closingSpeed * contactStep);
}
