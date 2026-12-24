using System;

namespace MeowSci.Home2.Core;

/// <summary>Mass and inertia per kilogram about the centre; the two transverse moments are one number, so exactly equal.</summary>
internal readonly record struct MassModel(double MassKg, double AxialPerKg, double TransversePerKg);

/// <summary>The steel mass model behind the dimensions file, with the formulas of <c>tools/gen_drum.py</c>.</summary>
internal static class Inertia
{
    private const double ShellKgPerM2 = 1500.0;
    private const double SpokesKg = 14.7e6;
    private const double HubKg = 3.0e6;
    private const double RingLengthM = 8.0;

    /// <summary>
    /// Thin shell at the floor radius; six spokes as rods and the hub as a disc in the slab at one end; at the other the
    /// open ring, as heavy as it must be to put the centre of mass at mid length. Each end mass sits at its real centre and
    /// is as long as it really is.
    /// </summary>
    public static MassModel Compute(DrumDims dims)
    {
        double r = dims.FloorRadiusM, length = dims.LengthM, hub = dims.HubRadiusM;
        double slabX = (dims.SpokeSlabMinX + dims.SpokeSlabMaxX) / 2.0, slab = dims.SpokeSlabMaxX - dims.SpokeSlabMinX;
        double ringX = (length - RingLengthM) / 2.0;
        double shell = 2.0 * Math.PI * r * length * ShellKgPerM2;
        double end = SpokesKg + HubKg;
        double ring = end * -slabX / ringX;
        double lip = r - dims.LipHeightM;
        double spokesAxial = SpokesKg * (r * r * r - hub * hub * hub) / (3.0 * (r - hub));
        double hubAxial = HubKg * hub * hub / 2.0;
        double ringAxial = ring * (lip * lip + r * r) / 2.0;
        double mass = shell + ring + end;
        double axial = shell * r * r + spokesAxial + hubAxial + ringAxial;
        double transverse = shell * (r * r / 2.0 + length * length / 12.0)
                            + (spokesAxial + hubAxial + ringAxial) / 2.0
                            + end * (slabX * slabX + slab * slab / 12.0) + ring * (ringX * ringX + RingLengthM * RingLengthM / 12.0);
        return new MassModel(mass, axial / mass, transverse / mass);
    }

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
