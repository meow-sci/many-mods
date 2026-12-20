using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>
/// The ground station dish's two axes (docs/complex/design.md "Ground station"): azimuth 0 to 360 degrees the short
/// way round, zenith angle 0 to 60 degrees, each with eased speed after the Parkes telescope's slew rates
/// (25 and 10 degrees a minute) sped up four times. Steps of any length give the same end. No allocation.
/// </summary>
public sealed class DishMotion
{
    public const double MaximumZenith = 60;
    public const double MinimumAltitude = 90 - MaximumZenith;
    public const double AzimuthRate = 4 * 25 / 60.0;            // degrees per second
    public const double ZenithRate = 4 * 10 / 60.0;
    public const double AzimuthAcceleration = 0.5;              // degrees per second squared
    public const double ZenithAcceleration = 0.25;

    /// <summary>Degrees clockwise from north as a compass reads, 0 to 360.</summary>
    public double Azimuth;

    /// <summary>Degrees from straight up, 0 to <see cref="MaximumZenith"/>.</summary>
    public double Zenith;

    private double _azimuthSpeed, _zenithSpeed;
    private bool _aimed;

    public double TargetAzimuth { get; private set; }

    public double TargetZenith { get; private set; }

    public double Altitude => 90 - Zenith;

    public double TargetAltitude => 90 - TargetZenith;

    public bool IsMoving => _aimed && (_azimuthSpeed != 0 || _zenithSpeed != 0 || Azimuth != TargetAzimuth || Zenith != TargetZenith);

    public void Aim(double azimuth, double zenith)
    {
        if (!double.IsFinite(azimuth) || !double.IsFinite(zenith)) return;
        TargetAzimuth = Wrap360(azimuth);
        TargetZenith = Math.Clamp(zenith, 0, MaximumZenith);
        _aimed = true;
    }

    public void Advance(double seconds)
    {
        if (!_aimed || !(seconds > 0)) return;
        double azimuth = Wrap360(Azimuth);
        double target = azimuth + Wrap180(TargetAzimuth - azimuth);
        Motion.Advance(ref azimuth, ref _azimuthSpeed, target, AzimuthRate, AzimuthAcceleration, seconds);
        Azimuth = azimuth == target ? TargetAzimuth : Wrap360(azimuth);
        double zenith = Math.Clamp(Zenith, 0, MaximumZenith);
        Motion.Advance(ref zenith, ref _zenithSpeed, TargetZenith, ZenithRate, ZenithAcceleration, seconds);
        Zenith = Math.Clamp(zenith, 0, MaximumZenith);
    }

    private static double Wrap360(double degrees)
    {
        double wrapped = degrees % 360;
        if (wrapped < 0) wrapped += 360;
        return wrapped >= 360 ? 0 : wrapped;
    }

    /// <summary>Into (-180, 180].</summary>
    private static double Wrap180(double degrees)
    {
        double wrapped = Wrap360(degrees);
        return wrapped > 180 ? wrapped - 360 : wrapped;
    }
}
