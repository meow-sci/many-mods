using System;

namespace MeowSci.Home2.Core;

/// <summary>What the drum's size means for the orbits it may be put in.</summary>
internal static class Inertia
{
    /// <summary>
    /// The lowest circular orbit the drum may be put in. A body on the wall moves up to the rim speed faster or slower
    /// than the drum, so its own orbit dips by 4 a (omega R) / v on the far side and must stay clear of the air.
    /// </summary>
    public static double MinSafeAltitude(double mu, double meanRadius, double atmosphereHeight, double rimSpeed, double marginM = 50_000.0)
    {
        double altitude = atmosphereHeight + marginM;
        // The dip grows with the orbit it is taken from; a few rounds settle it.
        for (int i = 0; i < 8; i++)
        {
            double a = meanRadius + altitude;
            altitude = atmosphereHeight + marginM + 4.0 * a * rimSpeed / Math.Sqrt(mu / a);
        }
        return altitude;
    }

    /// <summary>The other way round: the fastest rim speed for which an orbit at this altitude is safe; 0 when none is.</summary>
    public static double MaxRimSpeed(double mu, double meanRadius, double atmosphereHeight, double altitude, double marginM = 50_000.0)
    {
        double a = meanRadius + altitude;
        return Math.Max(altitude - atmosphereHeight - marginM, 0.0) * Math.Sqrt(mu / a) / (4.0 * a);
    }
}
