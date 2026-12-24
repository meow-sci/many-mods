using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The searchlights on the axis: where they are, what each sees, and who gets which.</summary>
internal static class SpotlightChecks
{
    private const double Deg = Math.PI / 180.0;
    private static readonly DrumDims Dims = DrumDims.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-dims.json")));
    private static readonly SpotlightHead[] Heads = SpotlightHeads.Places(Dims);

    public static readonly (string Name, Action Run)[] All =
    [
        ("searchlights: 13 stations 50 m apart, two opposite heads each, every other one turned by 90 degrees", Places),
        ("everything on the floor and halfway up is seen by a head within 60 m along the drum, past the last station within 100", Covered),
        ("a target gets the nearest head on its side, and the next one the next nearest", NextNearest),
        ("no more than 8 are lit; who asked first keeps the light, and a freed one goes to who waits", MostLit),
        ("a target that moves along the drum changes heads once per station, 10 m past the middle, and does not hop back", NoHopping),
        ("a target that goes round the drum is always lit from its side", GoesRound),
        ("a target that leaves the drum or is let go frees its head; one whose place is unknown keeps it", Frees),
        ("what is behind or at the spine gets no light", NoSight),
        ("a beam is 7 m wide on the floor, wider for a large craft, and ends at the floor", Beams),
    ];

    private static Vec3 At(double x, double angleDeg, double radius = 223) => DrumFrame.FromCylindrical(new Cylindrical(x, radius, angleDeg * Deg));

    private static double AngleOf(SpotlightHead head) => Math.Round(DrumFrame.ToCylindrical(head.Outward).Angle / Deg);

    private static void Places()
    {
        True(Heads.Length == 26);
        double[] x = Heads.Select(h => h.Lamp.X).Distinct().ToArray();
        True(x.SequenceEqual(Enumerable.Range(-6, 13).Select(i => 50.0 * i)));
        foreach (IGrouping<int, SpotlightHead> station in Heads.GroupBy(h => h.Station))
        {
            SpotlightHead[] pair = station.ToArray();
            True(pair.Length == 2);
            Near(Vec3.Dot(pair[0].Outward, pair[1].Outward), -1);
            foreach (SpotlightHead head in pair) Near(DrumFrame.ToCylindrical(head.Lamp).Radius, Dims.Spotlights.LampRadiusM);
            SpotlightHead other = Heads.FirstOrDefault(h => h.Station == station.Key + 1, pair[0] with { Outward = new Vec3(1, 0, 0) });
            Near(Vec3.Dot(pair[0].Outward, other.Outward), 0);
        }
    }

    private static void Covered()
    {
        foreach (double radius in new[] { 112.0, 223.0 })
            for (double x = -330; x <= 345; x += 15)
                for (double angle = 0; angle < 360; angle += 7.5)
                {
                    SpotlightRota<string> rota = Asked("a");
                    rota.Update(_ => At(x, angle, radius));
                    True(rota.Lit.Count == 1 && Math.Abs(Heads[rota.Lit["a"]].Lamp.X - x) < (Math.Abs(x) <= 300 ? 60 : 100));
                }
    }

    private static void NextNearest()
    {
        SpotlightRota<string> rota = Asked("a", "b", "c", "d");
        rota.Update(_ => At(3, 5));
        var lit = rota.Lit.ToDictionary(p => p.Key, p => Heads[p.Value]);
        True(lit["a"].Lamp.X == 0 && AngleOf(lit["a"]) == 0);
        // The stations beside it are turned and see it only over their edge, at 5 degrees: too low. The next with a head on this side are 100 m off.
        True(lit["b"].Lamp.X == 100 && lit["c"].Lamp.X == -100 && lit["d"].Lamp.X == 200);
        rota = Asked("a", "b", "c");
        rota.Update(_ => At(3, 40));
        lit = rota.Lit.ToDictionary(p => p.Key, p => Heads[p.Value]);
        True(lit["a"].Lamp.X == 0 && lit["b"].Lamp.X == 50 && AngleOf(lit["b"]) == 90 && lit["c"].Lamp.X == -50);
    }

    private static void MostLit()
    {
        string[] names = Enumerable.Range(0, 10).Select(i => $"t{i}").ToArray();
        SpotlightRota<string> rota = Asked(names);
        Vec3? Place(string name) => At(-200 + 40 * int.Parse(name[1..]), 45);
        rota.Update(Place);
        True(rota.Lit.Count == 8 && rota.Lit.Values.Distinct().Count() == 8 && names[..8].All(rota.Lit.ContainsKey));
        rota.Release("t3");
        rota.Update(Place);
        True(rota.Lit.Count == 8 && rota.Lit.ContainsKey("t8") && !rota.Lit.ContainsKey("t9") && rota.Wanted.Count == 9);
        True(!rota.Ask("t0") && !rota.Release("t3"));
    }

    private static void NoHopping()
    {
        SpotlightRota<string> rota = Asked("a");
        var changes = new List<double>();
        int last = -1;
        for (double x = -100; x <= 100; x += 0.5) Step(x);
        // At 45 degrees every station sees it alike.
        True(changes.Count == 5 && changes.Skip(1).Zip([-65.0, -15.0, 35.0, 85.0]).All(p => Math.Abs(p.First - p.Second) <= 1.0));
        changes.Clear();
        for (int i = 0; i < 200; i++) Step(85 + 8 * Math.Sin(i));
        True(changes.Count == 0);

        void Step(double x)
        {
            rota.Update(_ => At(x, 45));
            if (rota.Lit["a"] != last) changes.Add(x);
            last = rota.Lit["a"];
        }
    }

    private static void GoesRound()
    {
        SpotlightRota<string> rota = Asked("a");
        int last = -1, changes = 0;
        for (double angle = 0; angle <= 360; angle += 0.5)
        {
            rota.Update(_ => At(10, angle));
            True(rota.Lit.Count == 1 && SpotlightHeads.Elevation(Heads[rota.Lit["a"]], At(10, angle)) >= 5);
            if (rota.Lit["a"] != last) changes++;
            last = rota.Lit["a"];
        }
        True(changes is >= 3 and <= 9);
    }

    private static void Frees()
    {
        SpotlightRota<string> rota = Asked("a", "b");
        rota.Update(_ => At(0, 45));
        int head = rota.Lit["a"];
        rota.Update(name => name == "a" ? null : At(0, 45));
        True(rota.Lit["a"] == head);
        rota.Update(name => name == "a" ? At(365, 45) : At(0, 45));
        True(rota.Lit.ContainsKey("a"));
        rota.Update(name => name == "a" ? At(375, 45) : At(0, 45));
        True(!rota.Lit.ContainsKey("a") && !rota.Wanted.Contains("a") && rota.Lit["b"] == head);
        True(rota.Release("b") && rota.Lit.Count == 0);
    }

    private static void NoSight()
    {
        True(SpotlightHeads.Elevation(Heads[0], At(Heads[0].Lamp.X, 0)) == 90 && SpotlightHeads.Elevation(Heads[0], At(Heads[0].Lamp.X, 180)) == -90);
        SpotlightRota<string> rota = Asked("a");
        rota.Update(_ => new Vec3(20, 1, 0));
        True(rota.Lit.Count == 0 && rota.Wanted.Count == 1);
        rota.Update(_ => At(20, 45));
        True(rota.Lit.Count == 1);
    }

    private static void Beams()
    {
        SpotlightHead head = Heads.First(h => h.Lamp.X == 0 && AngleOf(h) == 0);
        SpotlightAim aim = SpotlightAim.At(Dims, head, At(0, 0), 0.6)!.Value;
        Near(aim.Direction, new Vec3(0, 1, 0));
        Near(aim.Distance, 214.8);
        Near(aim.Reach, 215.8);
        Near(2 * aim.Radius, 7);
        Near(Math.Tan(aim.HalfAngle) * aim.Distance, 3.5);
        True(SpotlightAim.At(Dims, head, At(0, 0), 5)!.Value.Radius == 7 && SpotlightAim.At(Dims, head, At(0, 0), 400)!.Value.Radius == 15);
        // Past something halfway up, aslant, on to the floor.
        aim = SpotlightAim.At(Dims, head, At(60, 20, 112), 1)!.Value;
        Near(DrumFrame.ToCylindrical(aim.Lamp + aim.Reach * aim.Direction).Radius, Dims.FloorRadiusM);
        True(SpotlightAim.At(Dims, head, head.Lamp, 1) == null);
        // Along the axis there is no floor.
        True(SpotlightAim.At(Dims, head, new Vec3(100, Dims.Spotlights.LampRadiusM, 0), 1)!.Value.Reach == Dims.LengthM);
    }

    private static SpotlightRota<string> Asked(params string[] targets)
    {
        var rota = new SpotlightRota<string>(Dims);
        foreach (string target in targets) True(rota.Ask(target));
        return rota;
    }
}
