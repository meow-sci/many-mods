using System;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The searchlights' disco.</summary>
internal static class DiscoChecks
{
    public static readonly (string Name, Action Run)[] All =
    [
        ("a seed is one show, another seed another", Seeds),
        ("every light has a pace and a way of its own, and all patterns are there", Apart),
        ("a light swings no further than it may, and moves without a jump", Swing),
        ("colours blend without a jump, each takes a few seconds, and none is dark", Colours),
        ("the lights that take part are spread along the drum", Spread),
    ];

    private static DiscoLamp[] Show(int seed) => [.. Enumerable.Range(0, 26).Select(i => new DiscoLamp(seed, i))];

    private static void Seeds()
    {
        DiscoLamp[] a = Show(7), b = Show(7), c = Show(8);
        True(a.Zip(b).All(p => p.First.Look(33.3) == p.Second.Look(33.3) && p.First.Colour(4.2) == p.Second.Colour(4.2)));
        True(a.Zip(c).Count(p => p.First.Look(33.3) != p.Second.Look(33.3)) == a.Length);
    }

    private static void Apart()
    {
        True(Enumerable.Range(1, 5).SelectMany(Show).Select(l => l.Pattern).Distinct().Count() == Enum.GetValues<DiscoPattern>().Length);
        DiscoLamp[] lamps = Show(1);
        True(lamps.Select(l => l.Pattern).Distinct().Count() >= 4);
        double[] ways = [.. lamps.Select(l => Enumerable.Range(0, 1200).Sum(i => Far(l.Look(i * 0.05), l.Look((i + 1) * 0.05))))];
        True(ways.Min() > 1.0 && ways.Max() > 2.0 * ways.Min());
    }

    private static void Swing()
    {
        SpotlightHead[] heads = SpotlightHeads.Places(Dims);
        foreach (DiscoLamp lamp in Show(3))
        {
            SpotlightHead head = heads[5];
            Vec3 last = lamp.Ahead(in head, 0.0, 55.0);
            for (double t = 0.02; t < 120.0; t += 0.02)
            {
                Vec3 ahead = lamp.Ahead(in head, t, 55.0);
                Near(ahead.Length, 1.0, 1e-9);
                True(Vec3.Dot(ahead, head.Outward) > Math.Cos(55.01 * Math.PI / 180.0));
                True((ahead - last).Length < 0.06);
                last = ahead;
            }
        }
    }

    private static void Colours()
    {
        foreach (DiscoLamp lamp in Show(4))
        {
            Rgb last = lamp.Colour(0.0);
            double way = 0.0;
            for (double at = 0.005; at < 20.0; at += 0.005)
            {
                Rgb now = lamp.Colour(at);
                double step = Math.Abs(now.R - last.R) + Math.Abs(now.G - last.G) + Math.Abs(now.B - last.B);
                True(step < 0.05);
                True(Math.Max(now.R, Math.Max(now.G, now.B)) > 0.99);
                way += step;
                last = now;
            }
            True(way > 10.0);
        }
    }

    private static void Spread()
    {
        foreach (int lamps in new[] { 1, 8, 13, 26 })
        {
            int[] on = [.. Enumerable.Range(0, 26).Where(i => (DiscoSettings.Default with { Lamps = lamps }).Has(i, 26))];
            True(on.Length == lamps && on.Zip(on.Skip(1)).All(p => p.Second - p.First <= Math.Ceiling(26.0 / lamps)));
        }
        True(DiscoSettings.Default with { Lamps = 99, Speed = -1 } is { } wild && wild.Within(26) is { Lamps: 26, Speed: DiscoSettings.LeastSpeed });
    }

    private static double Far((double Along, double Round) a, (double Along, double Round) b) => Math.Sqrt(Math.Pow(a.Along - b.Along, 2) + Math.Pow(a.Round - b.Round, 2));
}
