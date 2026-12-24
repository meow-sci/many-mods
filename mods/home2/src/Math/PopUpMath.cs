using System;

namespace MeowSci.Home2.Core;

/// <summary>
/// The way of a body pushed off the floor of the turning drum. Nothing pulls on it, so it flies straight at constant speed
/// while the drum turns under it; seen from the drum that straight line is a curve, and the body comes down ahead of where
/// it left. Lengths in m, speeds in m/s, seen across the axis; the drum turns the positive way.
/// </summary>
/// <param name="Omega">Of the drum, rad/s, at least 0.</param>
/// <param name="StartRadius">Of the body's centre from the axis.</param>
/// <param name="Inward">Speed towards the axis at the start.</param>
/// <param name="Along">Speed round the axis at the start, not turning with the drum: a body at rest on the floor has omega R.</param>
/// <param name="Axial">Speed along the axis against the drum.</param>
/// <param name="LandingRadius">Of its centre when it lies on the floor.</param>
internal readonly record struct PopUpFlight(double Omega, double StartRadius, double Inward, double Along, double Axial, double LandingRadius)
{
    private double SpeedSquared => Inward * Inward + Along * Along;

    /// <summary>How near the line passes the axis, for a body that starts inwards.</summary>
    public double ClosestRadius => Inward > 0.0 ? StartRadius * Math.Abs(Along) / Math.Sqrt(SpeedSquared) : StartRadius;

    /// <summary>The highest it gets over its start.</summary>
    public double Height => StartRadius - ClosestRadius;

    /// <summary>Until it is highest, s.</summary>
    public double ApexSeconds => Math.Max(StartRadius * Inward / SpeedSquared, 0.0);

    /// <summary>Until it is back at the floor, s.</summary>
    public double Seconds
    {
        get
        {
            // |start + velocity t| = landing radius, the later answer.
            double b = StartRadius * Inward;
            double root = b * b - SpeedSquared * (StartRadius * StartRadius - LandingRadius * LandingRadius);
            return Math.Max((b + Math.Sqrt(Math.Max(root, 0.0))) / SpeedSquared, 0.0);
        }
    }

    /// <summary>How far it has gone round against the drum, rad, positive with the spin.</summary>
    public double AngleAt(double seconds) => Math.Atan2(Along * seconds, StartRadius - Inward * seconds) - Omega * seconds;

    public double RadiusAt(double seconds)
    {
        double height = StartRadius - Inward * seconds, along = Along * seconds;
        return Math.Sqrt(height * height + along * along);
    }

    /// <summary>From the start to the landing along the floor, positive with the spin: what the Coriolis push does.</summary>
    public double OffsetSpinwardM => AngleAt(Seconds) * LandingRadius;

    public double OffsetAxialM => Axial * Seconds;

    /// <summary>Speed into the floor.</summary>
    public double LandingSpeed
    {
        get
        {
            double along = Along * StartRadius / LandingRadius;
            return Math.Sqrt(Math.Max(SpeedSquared - along * along, 0.0));
        }
    }

    /// <summary>Speed along the floor, with the spin, as it lands. A straight push gives 0: it comes down with no slip.</summary>
    public double LandingSlip => Along * StartRadius / LandingRadius - Omega * LandingRadius;
}

internal static class PopUpMath
{
    /// <summary>As a part of the radius: nearer the axis than this the wanted push grows without bound.</summary>
    public const double MostOfRadius = 0.9;

    /// <summary>
    /// The speed towards the axis that takes a body to a height: its line then passes the axis at radius - height.
    /// </summary>
    /// <param name="along">Its speed round the axis, not turning with the drum.</param>
    public static double UpSpeed(double along, double radius, double height)
    {
        double left = 1.0 - height / radius;
        if (!(height > 0.0) || !(left >= 1.0 - MostOfRadius - 1e-9))
            throw new ArgumentException(FormattableString.Invariant($"the height must be over 0 and at most {MostOfRadius * radius:0} m"));
        // Slower than this round the axis it would fly past the axis and not come back for minutes.
        if (!(Math.Abs(along) > 1.0)) throw new ArgumentException("it must go round the axis faster than 1 m/s to come down again");
        return Math.Abs(along) * Math.Sqrt(1.0 / (left * left) - 1.0);
    }
}
