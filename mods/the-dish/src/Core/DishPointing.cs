using System;

namespace MeowSci.TheDish.Core;

/// <summary>What the player asked a dish to do.</summary>
public enum DishMode
{
    /// <summary>Follow the signal: the next hop home, or a craft it relays for.</summary>
    Track,

    /// <summary>Straight up, as the real one parks in high wind.</summary>
    Stow,

    /// <summary>Hold the azimuth and zenith angle the player set.</summary>
    Manual,
}

/// <summary>
/// Where a dish points, in radians. The zenith angle tips the boresight from part +X toward part -Z (a rotation about
/// part +Y); the azimuth then turns it about part +X, the way up the stack.
/// </summary>
public readonly record struct DishAngles(double Azimuth, double Zenith);

/// <summary>
/// The pointing geometry of an alt-azimuth dish whose azimuth axis is the part's +X: part-space directions to angles
/// and back, and the telescope's limit. No game types, so it is checked without the game (tests/TheDish.Tests).
/// </summary>
public static class DishPointing
{
    public const double DegreesToRadians = Math.PI / 180.0;

    /// <summary>Parkes cannot look lower than 30 degrees above its horizon: 60 degrees from the zenith.</summary>
    public const double MaxZenithDegrees = 60.0;

    public const double MaxZenith = MaxZenithDegrees * DegreesToRadians;

    /// <summary>Closer to the zenith than this the azimuth means nothing, so a dish keeps the one it has.</summary>
    private const double ZenithKeyhole = 0.25 * DegreesToRadians;

    /// <summary>The boresight at these angles, in part space.</summary>
    public static (double X, double Y, double Z) Direction(DishAngles angles)
    {
        var (sinZenith, cosZenith) = Math.SinCos(angles.Zenith);
        var (sinAzimuth, cosAzimuth) = Math.SinCos(angles.Azimuth);
        return (cosZenith, sinZenith * sinAzimuth, -sinZenith * cosAzimuth);
    }

    /// <summary>
    /// The angles that point the boresight along a part-space direction (any length), without the limit. Near the
    /// zenith the azimuth stays <paramref name="currentAzimuth"/>. False for a zero or non-finite direction.
    /// </summary>
    public static bool TryFromDirection(double x, double y, double z, double currentAzimuth, out DishAngles angles)
    {
        double length = Math.Sqrt(x * x + y * y + z * z);
        if (!(length > 0.0) || !double.IsFinite(length))
        {
            angles = default;
            return false;
        }
        double sideways = Math.Sqrt(y * y + z * z);
        double zenith = Math.Atan2(sideways, x);
        // Straight down has no azimuth either.
        double azimuth = zenith < ZenithKeyhole || sideways < 1e-9 * length ? currentAzimuth : Math.Atan2(y, -z);
        angles = new DishAngles(WrapTurn(azimuth), zenith);
        return true;
    }

    /// <summary>The nearest pose the mount can take: the azimuth as asked, the zenith angle within 0 to 60 degrees.</summary>
    public static DishAngles Clamp(DishAngles angles)
        => new(WrapTurn(angles.Azimuth), Math.Clamp(angles.Zenith, 0.0, MaxZenith));

    public static bool WithinLimit(DishAngles angles) => angles.Zenith <= MaxZenith + 1e-9;

    /// <summary>An angle as 0 to a full turn.</summary>
    public static double WrapTurn(double angle)
    {
        double wrapped = angle % Math.Tau;
        if (wrapped < 0.0) wrapped += Math.Tau;
        return wrapped >= Math.Tau ? 0.0 : wrapped;
    }

    /// <summary>The shortest way round from one angle to another, -half to +half a turn.</summary>
    public static double ShortestTurn(double from, double to) => Math.IEEERemainder(to - from, Math.Tau);

    /// <summary>The angle between the boresights of two poses.</summary>
    public static double Separation(DishAngles a, DishAngles b)
    {
        var (ax, ay, az) = Direction(a);
        var (bx, by, bz) = Direction(b);
        double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx;
        return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), ax * bx + ay * by + az * bz);
    }
}
