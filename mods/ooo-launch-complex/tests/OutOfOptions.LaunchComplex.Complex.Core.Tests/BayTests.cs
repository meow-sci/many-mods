using System;
using System.Linq;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class BayTests
{
    public static void Twenty_six_bays_three_plaza_carts()
    {
        var bays = new ParkingBays(ModFiles.Layout);
        Check.Equal(26, bays.Count, "bays, as the design says");
        var occupied = bays.All.Where(b => b.StartsWithCart).ToArray();
        Check.Equal(3, occupied.Length, "carts, as the design says");
        for (int i = 0; i < occupied.Length; i++)
        {
            Check.Equal("admin", occupied[i].Row, $"plaza cart {i}");
            Check.Equal(i, occupied[i].Index, $"bay of plaza cart {i}");
        }
        var first = bays.All[0];
        Check.Equal("admin", first.Row, "first row");
        Check.Near(-262 + 0.95, first.Centre.X, 1e-9, "centre of the first bay, x: half a width along");
        Check.Near(-54 - 1.6, first.Centre.Y, 1e-9, "centre of the first bay, y: half a length toward its heading");
        Check.Near(270 * Math.PI / 180, first.Heading, 1e-12, "heading in radians");
        var lastScience = bays.All.Last(b => b.Row == "science");
        Check.Equal(3, lastScience.Index, "index within the row");
        Check.Near(-224 - 1.6, lastScience.Centre.X, 1e-9, "science row runs north, bays point west: x");
        Check.Near(-160 + 3 * 1.9 + 0.95, lastScience.Centre.Y, 1e-9, "science row y");
    }

    public static void Nearest_bay()
    {
        var bays = new ParkingBays(ModFiles.Layout);
        for (int i = 0; i < bays.Count; i++)
        {
            var c = bays.All[i].Centre;
            Check.Equal(i, bays.Nearest(c.X + 0.2, c.Y - 0.3, out double distance), $"bay {i} from beside its centre");
            Check.Near(Math.Sqrt(0.13), distance, 1e-9, "distance to it");
        }
        int pad = bays.Nearest(0, -100, out _);
        Check.Equal("pad", bays.All[pad].Row, "nearest bay to the pad's ramp");
    }
}
