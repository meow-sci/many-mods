using System;

namespace MeowSci.Home2.Core;

/// <summary>How a drum's axis is turned to a target: speeds up evenly, goes on at a slow rate, and brakes so that it stops on the target.</summary>
internal static class SteerPlan
{
    /// <summary>The fastest the axis turns, rad/s.</summary>
    public const double MaxRate = 0.1 * Math.PI / 180.0;

    /// <summary>Full rate after half a minute, rad/s^2.</summary>
    public const double Accel = MaxRate / 30.0;
    private const double PieceSeconds = 0.1;

    /// <summary>
    /// Goes through any length of time in small pieces, so that time warp needs no shorter steps for it. The last piece turns what is left,
    /// no more.
    /// </summary>
    /// <param name="angle">What is left to the target, rad, 0 or more.</param>
    /// <returns>How far to turn in <paramref name="seconds"/>, and the rate after that.</returns>
    public static (double Turn, double Rate) Advance(double angle, double rate, double seconds)
    {
        double left = angle;
        while (seconds > 0.0 && left > 0.0)
        {
            double h = Math.Min(PieceSeconds, seconds), wanted = Math.Min(MaxRate, Math.Sqrt(2.0 * Accel * left));
            rate = Math.Min(wanted, rate + Accel * h);
            double step = rate * h;
            // Braking by the root alone would creep up on the target for ever.
            if (step >= left || left < 0.5 * Accel * PieceSeconds * PieceSeconds) return (angle, 0.0);
            left -= step;
            seconds -= h;
        }
        return (angle - left, left > 0.0 ? rate : 0.0);
    }

    /// <summary>About how long the rest takes, for the window.</summary>
    public static double SecondsToGo(double angle, double rate)
    {
        // What a start from 0 would have turned by now is already behind it.
        double ran = rate * rate / (2.0 * Accel), whole = angle + ran, topped = MaxRate * MaxRate / Accel;
        double total = whole >= topped ? whole / MaxRate + MaxRate / Accel : 2.0 * Math.Sqrt(whole / Accel);
        return Math.Max(total - rate / Accel, 0.0);
    }
}

internal static class AxisSteer
{
    /// <summary>Which way a turn from one direction to another goes, and how far. Exactly opposite, any way is as good.</summary>
    /// <param name="from">Of length 1, as <paramref name="to"/>.</param>
    public static (Vec3 About, double Angle) Between(Vec3 from, Vec3 to)
    {
        Vec3 cross = Vec3.Cross(from, to);
        double sin = cross.Length, cos = Vec3.Dot(from, to);
        if (sin < 1e-9) return cos < 0.0 ? (AnyPerpendicular(from), Math.PI) : (AnyPerpendicular(from), 0.0);
        return (1.0 / sin * cross, Math.Atan2(sin, cos));
    }

    public static Vec3 AnyPerpendicular(Vec3 n)
    {
        double x = Math.Abs(n.X), y = Math.Abs(n.Y), z = Math.Abs(n.Z);
        Vec3 least = x <= y && x <= z ? new Vec3(1, 0, 0) : y <= z ? new Vec3(0, 1, 0) : new Vec3(0, 0, 1);
        Vec3 across = Vec3.Cross(n, least);
        return 1.0 / across.Length * across;
    }

    /// <summary>
    /// Where a drum's axis points on average, towards end B: that of the angular momentum, which the axis goes round while the drum wobbles.
    /// Without any spin, the axis itself.
    /// </summary>
    /// <param name="drumX">The drum's axis towards end B in the same axes as the two others.</param>
    public static Vec3 MeanAxis(Vec3 momentum, Vec3 drumX)
    {
        double length = momentum.Length;
        if (!(length > 0.0)) return drumX;
        return (Vec3.Dot(momentum, drumX) < 0.0 ? -1.0 : 1.0) / length * momentum;
    }
}
