using System;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The light bar's day and night.</summary>
internal static class DayChecks
{
    private static readonly DayCycle Day = new(1200, 30);

    public static readonly (string Name, Action Run)[] All =
    [
        ("noon goes round once a day, also after a thousand years", Turns),
        ("half the floor is lit, with a twilight on both sides", Halves),
        ("the hour is 12 at noon and goes up", Hours),
        ("a new length of day or a set noon moves the light from where it is", Changes),
    ];

    private static void Turns()
    {
        Near(Day.NoonDeg(0), 30);
        Near(Day.NoonDeg(300), 120);
        Near(Day.NoonDeg(1200 * 3 + 1000), 330, 1e-6);
        Near(Day.NoonDeg(1200.0 * 26_000_000 + 300), 120, 1e-2);
    }

    private static void Halves()
    {
        Near(Day.LightAt(30, 0), 1);
        Near(Day.LightAt(210, 0), 0);
        Near(Day.LightAt(120, 0), 0.5);
        Near(Day.LightAt(-60, 0), 0.5);
        Near(Day.LightAt(120 + 12.1, 0), 0);
        Near(Day.LightAt(120 - 12.1, 0), 1);
        double sum = 0;
        for (int i = 0; i < 3600; i++) sum += Day.LightAt(i / 10.0, 777);
        Near(sum / 3600, 0.5, 1e-3);
    }

    private static void Hours()
    {
        Near(Day.HourAt(30, 0), 12);
        Near(Day.HourAt(120, 0), 6);
        Near(Day.HourAt(120, 300), 12);
        Near(Day.HourAt(30, 300), 18);
    }

    private static void Changes()
    {
        Near(Day.WithPeriod(5000, 400).NoonDeg(400), Day.NoonDeg(400), 1e-9);
        Near(Day.WithNoonAt(200, 400).NoonDeg(400), 200, 1e-9);
        Near(Day.WithNoonAt(200, 400).NoonDeg(700), 290, 1e-9);
    }
}
