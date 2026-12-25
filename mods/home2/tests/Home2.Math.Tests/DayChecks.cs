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
        ("any part of the circle can be lit, from none to all", Parts),
        ("the lamps' beams end where the day does, and one or two rows make the same light", Lamps),
        ("the slices of the bar cover the lit part, and lie at noon when it is small", Slices),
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

    private static void Parts()
    {
        foreach (double lit in new[] { 0.0, 10, 60, 180, 270, 330, 360 })
        {
            DayCycle day = Day with { LitDeg = lit };
            double sum = 0;
            for (int i = 0; i < 3600; i++) sum += day.LightAt(i / 10.0, 0);
            Near(sum / 10, lit, 0.5);
        }
        Near((Day with { LitDeg = 360 }).LightAt(210, 0), 1);
        Near((Day with { LitDeg = 60 }).WithPeriod(500, 3).LitDeg, 60);
    }

    private static void Lamps()
    {
        LampRow[] half = LampRow.For(30, 180, 224, 100);
        Equal(half.Length, 1);
        Near(half[0].EdgeDeg, 76, 1);
        Near(half[0].EvenDeg, 48, 1);
        Near(half[0].Strength, 1);
        LampRow[] all = LampRow.For(30, 360, 224, 100);
        Equal(all.Length, 2);
        Near(all[0].AheadDeg, -60);
        Near(all[1].AheadDeg, 120);
        Equal(LampRow.For(30, 0, 224, 100).Length, 0);
        for (double lit = 1; lit <= 360; lit++)
            foreach (LampRow row in LampRow.For(0, lit, 224, 100)) True(row.EvenDeg < row.EdgeDeg && row.EdgeDeg < 90 && row.Strength >= 0.99);
    }

    private static void Slices()
    {
        SunStrip strip = Dims.SunStrip;
        Near(strip.Slices * strip.SliceDeg, 360);
        Near(strip.SliceAt(0, 360), -175);
        Near(strip.SliceAt(strip.Slices - 1, 360), 175);
        Near(strip.SliceAt(0, 90), -40);
        Near(strip.SliceAt(3, 5), 0);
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
