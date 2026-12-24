using System;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The elevators' cabins and how riders change from one floor to the other.</summary>
internal static class ElevatorChecks
{
    public static readonly (string Name, Action Run)[] All =
    [
        ("a place in a cabin and in the drum are the same place", RoundTrip),
        ("a rider stands on the floor below and on the deck above, as deep in the cabin", TurnsOver),
        ("a rider found on the deck goes down to where it would have stood", FoundAbove),
        ("two cabins at each spoke, one on each side", Cabins),
        ("boots hold on the spokes and the hub, not beside them", Deck),
    ];

    private static void RoundTrip()
    {
        var at = new CabinPoint(1.2, 0.6, -7.5);
        CabinPoint back = CabinPoint.Of(Dims, at.InDrum(Dims, 105, 90), 105, 90);
        Near(back.Out, 1.2, 1e-9); Near(back.In, 0.6, 1e-9); Near(back.Along, -7.5, 1e-9);
        Near(DrumFrame.ToCylindrical(new CabinPoint(1, 0, 0).InDrum(Dims, 15, 224)).Radius, 224, 1e-9);
    }

    private static void TurnsOver()
    {
        ElevatorSystem e = Dims.Elevators;
        Near(ElevatorRide.Turned(e, Dims.FloorRadiusM), 0, 0);
        Near(ElevatorRide.Turned(e, e.TopRadiusM), 1, 0);
        CabinPoint top = ElevatorRide.Shift(new CabinPoint(1.5, 0.5, 8), 1);
        Near(top.Out, 0.5, 1e-9); Near(top.In, 1.5, 1e-9); Near(top.Along, 8, 0);
        for (double t = 0; t <= 1; t += 0.05)
        {
            CabinPoint at = ElevatorRide.Shift(new CabinPoint(1.5, 0.5, 8), t);
            True(at.Out > 0.49 && at.In > 0.49);
        }
    }

    private static void FoundAbove()
    {
        var stood = new CabinPoint(1.5, 0.5, 8);
        foreach (double t in new[] { 0, 0.3, 0.7, 1.0 })
        {
            CabinPoint back = ElevatorRide.Unshift(ElevatorRide.Shift(stood, t), t);
            Near(back.Out, 1.5, 1e-9); Near(back.In, 0.5, 1e-9);
        }
    }

    private static void Cabins()
    {
        ElevatorCabin[] all = ElevatorCabin.All(Dims);
        Equal(all.Length, 8);
        Equal(all.Select(c => c.Name).Distinct().Count(), 8);
        True(all.All(c => ElevatorRide.IsInside(Dims.Elevators, new CabinPoint(1, 0.5, c.Side * 8), c.Side)));
        True(!ElevatorRide.IsInside(Dims.Elevators, new CabinPoint(1, 0.5, 8), -1));
    }

    private static void Deck()
    {
        double x = -Dims.SpokeOuterX - 0.5, a = Dims.SpokePhaseDeg * Math.PI / 180.0;
        Vec3 At(double r, double angle, double px) => DrumFrame.FromCylindrical(new Cylindrical(px, r, angle));
        True(FloorStand.IsOverDeck(Dims, At(100, a, x), out double height));
        Near(height, 0.5, 1e-9);
        True(FloorStand.IsOverDeck(Dims, At(5, a + 1, x), out _));
        True(FloorStand.IsOverDeck(Dims, At(100, a, -x), out _));
        True(!FloorStand.IsOverDeck(Dims, At(100, a + 0.5, x), out _));
        True(!FloorStand.IsOverDeck(Dims, At(100, a, x + 5), out _));
        True(!FloorStand.IsOverDeck(Dims, At(Dims.FloorRadiusM - 1, a, x), out _));
    }
}
