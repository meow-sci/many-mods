using System;

namespace MeowSci.Home2.Core;

/// <summary>
/// The day of the light bar on the drum's axis: its lit half turns slowly against the drum, so that day and night go round the floor. It
/// follows its own time alone, not the drum's spin and not the sun outside.
/// </summary>
/// <param name="PeriodS">One day and night, in simulated seconds.</param>
/// <param name="PhaseDeg">Where the middle of the day was at time 0.</param>
internal readonly record struct DayCycle(double PeriodS, double PhaseDeg)
{
    /// <summary>From full light to none takes this much of the angle, half on each side of the bar's edge.</summary>
    public const double TwilightDeg = 24.0;

    /// <summary>The angle round the axis, in the drum's frame, under the middle of the lit half: noon. 0 to 360.</summary>
    public double NoonDeg(double time)
    {
        double turns = time / PeriodS;
        double deg = PhaseDeg + 360.0 * (turns - Math.Floor(turns));
        return deg - 360.0 * Math.Floor(deg / 360.0);
    }

    /// <summary>The light at an angle round the axis, 0 at night to 1 by day.</summary>
    public double LightAt(double angleDeg, double time)
    {
        double off = Math.Abs(Math.IEEERemainder(angleDeg - NoonDeg(time), 360.0));
        double share = Math.Clamp((90.0 + TwilightDeg / 2.0 - off) / TwilightDeg, 0.0, 1.0);
        return share * share * (3.0 - 2.0 * share);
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
    public DayCycle WithPeriod(double periodS, double time) => new DayCycle(periodS, PhaseDeg).WithNoonAt(NoonDeg(time), time);
}
