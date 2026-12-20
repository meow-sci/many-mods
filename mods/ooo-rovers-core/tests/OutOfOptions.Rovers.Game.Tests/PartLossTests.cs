using MeowSci.OutOfOptions.Rovers.Lab;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>
/// Damaged rovers (feature P8): when parts go, the new rig is matched to the old one by the game's part ids, so the solver
/// hands over (<see cref="HandOver.Map"/>, RoverSolver.TakeOver). Six-wheel rocker-bogie and corner rovers and a four-wheeler,
/// each wheel, motor and suspension removed in turn, then random sets.
/// </summary>
internal static class PartLossTests
{
    public static readonly (string, Action)[] All =
    [
        ("Parts lost: each wheel, motor and suspension of three rovers removed in turn maps every survivor and nothing else", Each_part_in_turn),
        ("Parts lost: 200 random sets of lost parts map consistently and the solver takes over", Random_sets),
    ];

    private static readonly string[] Designs = ["Surveyor", "Hauler", "Moon Buggy"];

    private static void Each_part_in_turn()
    {
        int cases = 0;
        foreach (string name in Designs)
        {
            Design d = ReadyMade.Find(name) ?? throw new CheckFailed($"no design {name}");
            for (int i = 0; i < d.Parts.Length; i++)
            {
                string id = d.Parts[i].PartId;
                if (LabParts.Catalogue.Wheel(id) is null && LabParts.Catalogue.Motor(id) is null && LabParts.Catalogue.Suspension(id) is null) continue;
                Lose(d, [i], $"{name} without part {i} ({id})");
                cases++;
            }
        }
        Check.True(cases >= 3 * 12, $"cases ({cases})");
    }

    private static void Random_sets()
    {
        var random = new Random(7);
        for (int n = 0; n < 200; n++)
        {
            Design d = ReadyMade.Find(Designs[n % Designs.Length])!;
            var lost = new HashSet<int>();
            int count = 1 + random.Next(4);
            while (lost.Count < count) lost.Add(1 + random.Next(d.Parts.Length - 1));
            Lose(d, lost, $"{d.Name} without {string.Join(",", lost)}");
        }
    }

    private static void Lose(Design d, IReadOnlyCollection<int> lost, string what)
    {
        // The parts that go: those named and everything hanging on them.
        var gone = new bool[d.Parts.Length];
        foreach (int i in lost) gone[i] = true;
        for (int i = 0; i < d.Parts.Length; i++)
            if (d.Parts[i].Parent >= 0 && gone[d.Parts[i].Parent]) gone[i] = true;
        var newIndex = new int[d.Parts.Length];
        var kept = new List<PlacedPart>();
        var keptIds = new List<uint>();
        for (int i = 0; i < d.Parts.Length; i++)
        {
            newIndex[i] = -1;
            if (gone[i]) continue;
            newIndex[i] = kept.Count;
            PlacedPart p = d.Parts[i];
            kept.Add(p with { Index = kept.Count, Parent = p.Parent >= 0 ? newIndex[p.Parent] : -1 });
            keptIds.Add((uint)(1000 + i));
        }
        uint[] oldIds = [.. Enumerable.Range(0, d.Parts.Length).Select(i => (uint)(1000 + i))];
        var warnings = new List<string>();
        RoverRig oldRig = RigBuilder.Build(LabParts.Catalogue, d.Parts, d.Mass, d.Inertia, d.CentreOfMass, 1.62f, warnings, out RigLayout oldLayout);
        RoverRig newRig = RigBuilder.Build(LabParts.Catalogue, kept, d.Mass, d.Inertia, d.CentreOfMass, 1.62f, warnings, out RigLayout newLayout);
        var wheelFrom = new int[newRig.WheelCount];
        var coordFrom = new int[newRig.CoordCount];
        HandOver.Map(oldLayout, oldRig, oldIds, newLayout, newRig, [.. keptIds], wheelFrom, coordFrom);

        // Every surviving wheel continues the old wheel on the same part; none is new, none is taken twice.
        for (int w = 0; w < wheelFrom.Length; w++)
        {
            int o = wheelFrom[w];
            Check.True(o >= 0 && o < oldRig.WheelCount, $"{what}: wheel {w} maps to {o}");
            Check.True(oldIds[oldLayout.WheelParts[o]] == keptIds[newLayout.WheelParts[w]], $"{what}: wheel {w} is the same part");
            Check.True(wheelFrom.Count(x => x == o) == 1, $"{what}: old wheel {o} taken once");
        }
        Check.True(newRig.WheelCount == oldRig.WheelCount - oldLayout.WheelParts.Count(p => gone[p]), $"{what}: wheels left");
        // Every coordinate continues one of the old rig's on the same suspension, each at most once.
        for (int c = 0; c < coordFrom.Length; c++)
        {
            int o = coordFrom[c];
            Check.True(o >= -1 && o < oldRig.CoordCount, $"{what}: coordinate {c} maps to {o}");
            if (o >= 0) Check.True(coordFrom.Count(x => x == o) == 1, $"{what}: old coordinate {o} taken once");
        }
        // Nothing was lost but wheels or motors: every coordinate survives.
        if (newRig.JointCount == oldRig.JointCount)
            Check.True(coordFrom.All(x => x >= 0), $"{what}: every coordinate continues ({string.Join(",", coordFrom)})");
        if (newRig.WheelCount == 0) return;
        var oldSolver = new RoverSolver(oldRig, Soils.Luna);
        var newSolver = new RoverSolver(newRig, Soils.Luna);
        newSolver.TakeOver(oldSolver, wheelFrom, coordFrom);
    }
}
