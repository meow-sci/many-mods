using System;
using System.Collections.Generic;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>Which sleds run so that one gets where it is wanted.</summary>
internal static class SledPlanChecks
{
    private static readonly SledSystem End = new("part", "design", 1, 6, 0.35,
    [
        new SledPlace("hub", "Hub", 0, 15),
        .. from spoke in new[] { 1, 2, 3, 4 } from place in new[] { ("near", 60), ("far", 110) }
           select new SledPlace($"{spoke}-{place.Item1}", $"Sled{spoke}{place.Item1}", place.Item2, 90 * spoke - 75),
    ]);

    public static readonly (string Name, Action Run)[] All =
    [
        ("a free sled goes to the hub in one run and to another spoke in two", Free),
        ("the hub is cleared first, and by the shortest run", ClearsHub),
        ("a sled behind another waits until it is out of the way", Behind),
        ("with every place taken there is no way", Full),
        ("plans put no sled through another, from any start", Sound),
        ("the hub has a connector for each spoke, and its track two alike ends", Table),
    ];

    private static void Free()
    {
        Equal(Text(Plan([("a", "1-near")], "a", "hub")), "a 1-near>hub");
        Equal(Text(Plan([("a", "1-near")], "a", "3-far")), "a 1-near>hub, a hub>3-far");
        Equal(Text(Plan([("a", "1-near")], "a", "1-far")), "a 1-near>1-far");
        Equal(Plan([("a", "1-near")], "a", "1-near")!.Count, 0);
    }

    private static void ClearsHub()
        => Equal(Text(Plan([("a", "hub"), ("b", "2-near"), ("c", "1-near"), ("d", "3-near"), ("e", "4-far")], "b", "hub")), "a hub>4-near, b 2-near>hub");

    private static void Behind()
    {
        // Both on one spoke: the near one steps out to the hub and on to another spoke.
        IReadOnlyList<SledMove> plan = Plan([("a", "1-far"), ("b", "1-near")], "a", "hub")!;
        Equal(plan.Count, 3);
        Equal(plan[0].Sled, "b");
        Equal(Text([plan[2]]), "a 1-far>hub");
    }

    private static void Full()
    {
        var all = End.Places.Select((p, i) => (((char)('a' + i)).ToString(), p.Id)).ToArray();
        True(Plan(all, "b", "hub") == null);
    }

    private static void Sound()
    {
        var random = new Random(7);
        for (int round = 0; round < 60; round++)
        {
            SledPlace[] places = [.. End.Places.OrderBy(_ => random.Next())];
            var at = Enumerable.Range(0, 1 + random.Next(5)).ToDictionary(i => $"s{i}", i => places[i]);
            SledPlace goal = End.Places[random.Next(End.Places.Length)];
            IReadOnlyList<SledMove> plan = SledPlanner.Plan(End, at, "s0", goal)!;
            foreach (SledMove move in plan)
            {
                True(at[move.Sled] == move.From);
                foreach (var (other, place) in at)
                    if (other != move.Sled) True(!Meets(move, place));
                at[move.Sled] = move.To;
            }
            True(at["s0"] == goal);
        }
    }

    private static bool Meets(SledMove move, SledPlace place)
    {
        SledPath path = SledPath.Plan(move.From.Pose, move.To.Pose, 0, 1, 6);
        for (double t = 0; t <= path.EndTime + 1; t += 1)
        {
            SledPose at = path.At(t);
            double turn = (at.AngleDeg - place.AngleDeg) * Math.PI / 180.0;
            double apart = Math.Sqrt(Math.Max(at.RadiusM * at.RadiusM + place.RadiusM * place.RadiusM - 2 * at.RadiusM * place.RadiusM * Math.Cos(turn), 0));
            if (apart < 11) return true;
        }
        return false;
    }

    private static void Table()
    {
        Equal(End.Place("hub").ConnectorAt(-75), "Hub285");
        Equal(End.Place("hub").ConnectorAt(374.9999), "Hub15");
        Equal(End.Place("1-far").ConnectorAt(15), "Sled1far");
        Near(Turntable.Aligned(15, 195), 15);
        Near(Turntable.Aligned(20, 285), 105);
        Near(Turntable.Aligned(-10, 285), -75);
    }

    private static IReadOnlyList<SledMove>? Plan((string Sled, string Place)[] at, string sled, string goal)
        => SledPlanner.Plan(End, at.ToDictionary(a => a.Sled, a => End.Place(a.Place)), sled, End.Place(goal));

    private static string Text(IReadOnlyList<SledMove>? plan) => string.Join(", ", plan!.Select(m => $"{m.Sled} {m.From.Id}>{m.To.Id}"));
}
