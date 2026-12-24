using System;

namespace MeowSci.Home2.Core;

/// <summary>What the drum's size means for the orbits it may be put in.</summary>
internal static class Inertia
{
    /// <summary>
    /// The lowest circular orbit the drum may be put in. A body on the wall moves up to the rim speed faster or slower
    /// than the drum, so its own orbit dips by 4 a (omega R) / v on the far side and must stay clear of the air.
    /// For a rim faster than <see cref="FastestSafeRim"/> there is none: then the best there is.
    /// </summary>
    public static double MinSafeAltitude(double mu, double meanRadius, double atmosphereHeight, double rimSpeed, double marginM = 50_000.0)
    {
        // What is safe rises up to three times the lowest radius, and falls from there: the dip grows faster than the height.
        double low = atmosphereHeight + marginM, high = 3.0 * (meanRadius + low) - meanRadius;
        for (int i = 0; i < 60; i++)
        {
            double middle = (low + high) / 2.0;
            if (MaxRimSpeed(mu, meanRadius, atmosphereHeight, middle, marginM) < rimSpeed) low = middle;
            else high = middle;
        }
        return high;
    }

    /// <summary>The fastest rim speed that has a safe orbit at all: at three times the lowest radius. For a small body that is slow.</summary>
    public static double FastestSafeRim(double mu, double meanRadius, double atmosphereHeight, double marginM = 50_000.0)
        => MaxRimSpeed(mu, meanRadius, atmosphereHeight, 3.0 * (meanRadius + atmosphereHeight + marginM) - meanRadius, marginM);

    /// <summary>The other way round: the fastest rim speed for which an orbit at this altitude is safe; 0 when none is.</summary>
    public static double MaxRimSpeed(double mu, double meanRadius, double atmosphereHeight, double altitude, double marginM = 50_000.0)
    {
        double a = meanRadius + altitude;
        return Math.Max(altitude - atmosphereHeight - marginM, 0.0) * Math.Sqrt(mu / a) / (4.0 * a);
    }
}
