using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>A vessel's true direction from the bowl pivot, irrespective of the telescope's travel limits.</summary>
public readonly record struct DishSight(double Azimuth, double Altitude)
{
    public const double AcquisitionTolerance = 0.5;

    public bool BelowHorizon => Altitude < 0;
    public bool OutOfTravel => Altitude < DishMotion.MinimumAltitude;
    public double ReachableAltitude => Math.Clamp(Altitude, DishMotion.MinimumAltitude, 90);

    public static bool TryFromOffset(double east, double north, double up, double azimuthAtZenith, out DishSight sight)
    {
        sight = default;
        if (!double.IsFinite(east) || !double.IsFinite(north) || !double.IsFinite(up)) return false;
        double horizontal = Math.Sqrt(east * east + north * north);
        if (horizontal <= 1 && Math.Abs(up) <= 1) return false;
        double azimuth = horizontal < 1e-6 ? azimuthAtZenith : Math.Atan2(east, north) * 180 / Math.PI;
        azimuth = (azimuth % 360 + 360) % 360;
        sight = new DishSight(azimuth, Math.Atan2(up, horizontal) * 180 / Math.PI);
        return true;
    }

    /// <summary>The angle between the current boresight and the real target, even at the zenith.</summary>
    public double Error(double azimuth, double altitude)
    {
        double target = Altitude * Math.PI / 180, current = altitude * Math.PI / 180;
        double delta = (azimuth - Azimuth) * Math.PI / 180;
        double cosine = Math.Sin(target) * Math.Sin(current) + Math.Cos(target) * Math.Cos(current) * Math.Cos(delta);
        return Math.Acos(Math.Clamp(cosine, -1, 1)) * 180 / Math.PI;
    }

    public bool Acquired(double azimuth, double altitude) => !OutOfTravel && Error(azimuth, altitude) <= AcquisitionTolerance;
}
