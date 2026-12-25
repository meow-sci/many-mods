using System;

namespace MeowSci.Home2.Core;

/// <summary>
/// The day of the light bar on the drum's axis: its lit part turns slowly against the drum, so that day and night go round the floor. It
/// follows its own time alone, not the drum's spin and not the sun outside.
/// </summary>
/// <param name="PeriodS">One day and night, in simulated seconds.</param>
/// <param name="PhaseDeg">Where the middle of the day was at time 0.</param>
/// <param name="LitDeg">How much of the circle is lit, 0 to 360.</param>
internal readonly record struct DayCycle(double PeriodS, double PhaseDeg, double LitDeg = 180.0)
{
    /// <summary>From full light to none takes this much of the angle, half on each side of the bar's edge.</summary>
    public const double TwilightDeg = 24.0;

    /// <summary>The angle round the axis, in the drum's frame, under the middle of the lit part: noon. 0 to 360.</summary>
    public double NoonDeg(double time)
    {
        double turns = time / PeriodS;
        double deg = PhaseDeg + 360.0 * (turns - Math.Floor(turns));
        return deg - 360.0 * Math.Floor(deg / 360.0);
    }

    /// <summary>The light at an angle round the axis, 0 at night to 1 by day.</summary>
    public double LightAt(double angleDeg, double time)
    {
        if (!(LitDeg > 0.0)) return 0.0;
        double off = Math.Abs(Math.IEEERemainder(angleDeg - NoonDeg(time), 360.0)), half = LitDeg / 2.0, dusk = Math.Min(TwilightDeg, LitDeg);
        // With next to all of it lit, the light of both edges falls on what is between them.
        return Math.Min(Edge(off) + Edge(360.0 - off), 1.0);

        double Edge(double away)
        {
            double share = Math.Clamp((half + dusk / 2.0 - away) / dusk, 0.0, 1.0);
            return share * share * (3.0 - 2.0 * share);
        }
    }

    /// <summary>The hour of a 24 hour day at an angle: 12 at noon, going up with time.</summary>
    public double HourAt(double angleDeg, double time)
    {
        double hour = 12.0 + Math.IEEERemainder(NoonDeg(time) - angleDeg, 360.0) / 15.0;
        return hour - 24.0 * Math.Floor(hour / 24.0);
    }

    /// <summary>The same cycle with noon at an angle now.</summary>
    public DayCycle WithNoonAt(double angleDeg, double time) => this with { PhaseDeg = PhaseDeg + angleDeg - NoonDeg(time) };

    /// <summary>Another length of day, with the light where it is now.</summary>
    public DayCycle WithPeriod(double periodS, double time) => (this with { PeriodS = periodS }).WithNoonAt(NoonDeg(time), time);
}

/// <summary>What the light bar does.</summary>
internal enum BarLight
{
    /// <summary>A part of the circle is lit, and goes round.</summary>
    DayAndNight,

    /// <summary>All of it, always.</summary>
    AlwaysOn,
    Off,
}

/// <summary>One row of the lamps that make the light bar's light, along the whole drum.</summary>
/// <param name="AheadDeg">The angle round the axis that they shine at; they stand on the other side of it.</param>
/// <param name="EvenDeg">Full light to this angle from the middle of their beam, and none beyond <paramref name="EdgeDeg"/>.</param>
/// <param name="Strength">So that the floor is as bright however narrow the beam: fewer lamps of the row reach a place.</param>
internal readonly record struct LampRow(double AheadDeg, double EvenDeg, double EdgeDeg, int Count, double Strength)
{
    /// <summary>The game's falloff looks even to a little short of where it begins.</summary>
    private const double EvenShare = 0.855;

    /// <summary>The rows for a part of the circle: up to a half one, for more two side by side, which meet at noon.</summary>
    /// <param name="behindM">How far from the axis the lamps stand, away from what they light.</param>
    public static LampRow[] For(double noonDeg, double litDeg, double floorRadiusM, double behindM)
    {
        if (!(litDeg > 0.0)) return [];
        bool two = litDeg > 180.0;
        double half = litDeg / (two ? 4.0 : 2.0), dusk = Math.Min(DayCycle.TwilightDeg, litDeg);
        double even = Math.Max(Seen(Math.Max(half - dusk / 2.0, 0.0)) * EvenShare, 0.5), edge = Seen(half + dusk / 2.0);
        LampRow row = new(noonDeg, even, edge, !two && litDeg < 90.0 ? 20 : 10, Seen(90.0) / Seen(half));
        return two ? [row with { AheadDeg = noonDeg - half }, row with { AheadDeg = noonDeg + half }] : [row];

        double Seen(double fromAxisDeg)
        {
            double a = fromAxisDeg * Math.PI / 180.0;
            return Math.Atan2(floorRadiusM * Math.Sin(a), floorRadiusM * Math.Cos(a) + behindM) * 180.0 / Math.PI;
        }
    }
}
