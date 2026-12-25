using System;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>Where a sled can go, and what is in its way.</summary>
internal static class SledPlanChecks
{
    private static readonly SledSystem End = Dims.Sleds;
    private static readonly DrumEnd A = DrumEnd.Of(Dims, EndId.A), B = DrumEnd.Of(Dims, EndId.B);

    public static readonly (string Name, Action Run)[] All =
    [
        ("a free sled goes to the hub in one run and to another spoke in two", Runs),
        ("one on the hub blocks every way but those along a spoke", HubTaken),
        ("a sled does not pass another on its spoke, and is offered no place that another goes to", OneSpoke),
        ("one partly on the turntable keeps it from turning", OnTheEdge),
        ("what stands on the track is in the way, what stands beside it or on the sled is not", OnTheTrack),
        ("the hub has a connector for each spoke, and its track two alike ends", Table),
    ];

    private static void Runs()
    {
        Equal(Way("1-near", "hub"), "hub");
        Equal(Way("1-near", "3-far"), "hub 3-far");
        Equal(Way("1-near", "1-far"), "1-far");
        Equal(Way("hub", "2-far"), "2-far");
        Equal(Way("1-near", "1-near"), "");
        // Stopped between two places.
        Equal(string.Join(" ", SledWay.Runs(End, new SledPose(100, 105), End.Place("2-near")).Select(p => p.Id)), "2-near");
        Equal(Free("1-near"), "hub 1-far 2-near 2-far 3-near 3-far 4-near 4-far");
    }

    private static void HubTaken()
    {
        // As a drum is launched.
        Equal(Free("2-near", "hub", "3-near", "4-near"), "2-far");
        Equal(Free("hub", "2-near", "3-near", "4-near"), "1-near 1-far");
        Equal(Blocked("2-near", "hub", "hub"), "hub");
    }

    private static void OneSpoke()
    {
        Equal(Free("1-far", "1-near"), "");
        Equal(Free("1-near", "1-far"), "hub 2-near 2-far 3-near 3-far 4-near 4-far");
        Equal(Blocked("1-far", "3-near", "1-near"), "1-near");
        Equal(string.Join(" ", SledWay.Reachable(End, Dims.TurntableRadiusM, End.Place("hub").Pose, [], ["1-near", "4-far"]).Select(p => p.Id)), "1-far 2-near 2-far 3-near 3-far 4-near");
    }

    private static void OnTheEdge()
    {
        Blocker leaving = new("b", 16, 195, SledWay.HalfLengthM, true);
        True(SledWay.InWay(End, Dims.TurntableRadiusM, End.Place("1-near").Pose, End.Place("hub"), [leaving])?.Name == "b");
        True(SledWay.InWay(End, Dims.TurntableRadiusM, End.Place("1-near").Pose, End.Place("hub"), [leaving with { RadiusM = 18 }]) == null);
        True(SledWay.InWay(End, Dims.TurntableRadiusM, End.Place("1-near").Pose, End.Place("1-far"), [leaving]) == null);
    }

    private static void OnTheTrack()
    {
        Blocker At(double radius, double aside) => new("kitten", Math.Sqrt(radius * radius + aside * aside), 15 + Math.Atan2(aside, radius) * 180 / Math.PI, 0.5, false);
        Blocker? Out(Blocker what) => SledWay.InWay(End, Dims.TurntableRadiusM, End.Place("1-near").Pose, End.Place("1-far"), [what]);
        True(Out(At(110, 1)) != null);
        True(Out(At(110, -3.4)) != null);
        True(Out(At(110, 3.6)) == null);
        True(Out(At(76, 0)) == null);
        True(Out(At(60, 0)) == null);
        True(Out(At(154, 0)) != null);
        True(Out(At(160, 0)) == null);
    }

    private static void Table()
    {
        Equal(End.Place("hub").ConnectorAt(-75, A), "Hub285");
        Equal(End.Place("hub").ConnectorAt(374.9999, A), "Hub15");
        Equal(End.Place("1-far").ConnectorAt(15, A), "Sled1Far");
        Equal(End.Place("hub").ConnectorAt(-75, B), "HubB285");
        Equal(End.Place("1-far").ConnectorAt(15, B), "Sled1FarB");
        Near(Turntable.Aligned(15, 195), 15);
        Near(Turntable.Aligned(20, 285), 105);
        Near(Turntable.Aligned(-10, 285), -75);
    }

    private static string Way(string from, string to) => string.Join(" ", SledWay.Runs(End, End.Place(from).Pose, End.Place(to)).Select(p => p.Id));

    private static Blocker[] Sleds(string[] places) => [.. places.Select(p => new Blocker(p, End.Place(p).RadiusM, End.Place(p).AngleDeg, SledWay.HalfLengthM, true))];

    private static string Free(string from, params string[] others)
        => string.Join(" ", SledWay.Reachable(End, Dims.TurntableRadiusM, End.Place(from).Pose, Sleds(others), []).Select(p => p.Id));

    private static string? Blocked(string from, string to, params string[] others) => SledWay.InWay(End, Dims.TurntableRadiusM, End.Place(from).Pose, End.Place(to), Sleds(others))?.Name;
}
