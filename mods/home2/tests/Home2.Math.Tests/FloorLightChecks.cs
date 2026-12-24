using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The lights in the roads and along the tubes.</summary>
internal static class FloorLightChecks
{
    private static readonly RoadLightRows Rows = new()
    {
        SizeM = 1, LiftM = 0.025,
        Rows =
        [
            new LightRows { Along = "axis", SideM = 4.388, AnglesDeg = [0, 90, 359], FirstM = -300, LastM = 300, SpacingM = 4 },
            new LightRows { Along = "round", SideM = 4.4885, XsM = [5, 105], SpacingDeg = 1, SpansDeg = [[10, 20], [170, 190]] },
        ],
    };

    private static readonly RoadLightMap Map = new(Dims, Rows);

    public static readonly (string Name, Action Run)[] All =
    [
        ("every pair of road lights is there once, on the floor, one on each side of the road", Counts),
        ("the map finds the pairs near a point that a search of all finds", Finds),
        ("a light goes on for what moves by, and off ten seconds after", Stays),
        ("with more lights due than can be lit the latest stay, each in its place", Few),
        ("the five lamps nearest a weight are lit, the last five at the end", Tubes),
    ];

    private static void Counts()
    {
        Equal(Map.Pairs.Length, 3 * 151 + 2 * (11 + 21));
        foreach (RoadLightPair pair in Map.Pairs)
        {
            foreach (RoadLight light in new[] { pair.One, pair.Other })
            {
                Near(DrumFrame.ToCylindrical(light.Place).Radius, DrumFrame.FloorRadiusAt(Dims, light.Angle));
                True(Math.Abs((light.Place - pair.Centre).Length - 4.44) < 0.07);
            }
            True((pair.One.Place - pair.Other.Place).Length > 8.7);
        }
    }

    private static void Finds()
    {
        var random = new Random(4);
        for (int i = 0; i < 500; i++)
        {
            double reach = 1 + 40 * random.NextDouble();
            Vec3 point = DrumFrame.FromCylindrical(new Cylindrical(700 * random.NextDouble() - 350, 224 - 60 * random.NextDouble() * random.NextDouble(), 7 * random.NextDouble() - 3.5));
            var found = new HashSet<int>();
            Map.Near(point, reach, found);
            int all = Map.Pairs.Count(p => (p.Centre - point).Length <= reach);
            Equal(found.Count, all);
        }
    }

    private static void Stays()
    {
        var lights = new MotionLights(4);
        True(lights.Update(100, [7]));
        True(!lights.Update(105, [7]));
        True(!lights.Update(114.9, []));
        Equal(lights.Slots.Count(s => s == 7), 1);
        True(lights.Update(115, []));
        True(lights.Slots.All(s => s == -1));
        lights.Update(200, [3]);
        True(lights.Update(50, []));
    }

    private static void Few()
    {
        var lights = new MotionLights(3);
        lights.Update(0, [1, 2, 3]);
        int kept = Array.IndexOf(lights.Slots, 3);
        lights.Update(1, [3, 4, 5]);
        Equal(lights.Slots[kept], 3);
        True(new[] { 3, 4, 5 }.All(lights.Slots.Contains));
        Equal(lights.Due, 5);
    }

    private static void Tubes()
    {
        var row = new TubeLightRow { InsetM = 0.25, FirstM = -320, LastM = 320, SpacingM = 5 };
        True(row.Nearest(1).SequenceEqual([-10.0, -5, 0, 5, 10]));
        True(row.Nearest(3).SequenceEqual([-5.0, 0, 5, 10, 15]));
        True(row.Nearest(-319).SequenceEqual([-320.0, -315, -310, -305, -300]));
        True(row.Nearest(400).SequenceEqual([300.0, 305, 310, 315, 320]));
    }
}
