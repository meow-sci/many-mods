using System;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The elevators' cabins, their ladders and the deck.</summary>
internal static class ElevatorChecks
{
    public static readonly (string Name, Action Run)[] All =
    [
        ("a place in a cabin and in the drum are the same place", RoundTrip),
        ("who holds on to a ladder is in the cabin, and it moves no faster than the game's grip", Holds),
        ("two cabins at each spoke, one on each side", Cabins),
        ("the hub is sunk between the spokes to where the elevators stop, with a ramp up in each quarter", Ramp),
        ("boots hold on the spokes and the hub, not beside them", Deck),
    ];

    private static void RoundTrip()
    {
        var at = new CabinPoint(1.2, 0.6, -7.5);
        CabinPoint back = CabinPoint.Of(Dims, at.InDrum(Dims, 105, 90), 105, 90);
        Near(back.Out, 1.2, 1e-9); Near(back.In, 0.6, 1e-9); Near(back.Along, -7.5, 1e-9);
        Near(DrumFrame.ToCylindrical(new CabinPoint(1, 0, 0).InDrum(Dims, 15, 224)).Radius, 224, 1e-9);
    }

    private static void Holds()
    {
        ElevatorSystem e = Dims.Elevators;
        for (int i = 0; i < CabinLadders.PerCabin; i++)
            foreach (int side in new[] { -1, 1 })
            {
                CabinPoint foot = CabinLadders.Foot(e, i, side);
                True(CabinLadders.IsInside(e, foot with { In = 0.5, Along = foot.Along + side * 0.65 }, side));
            }
        Near(CabinLadders.RungAt(0.4), 0, 1e-9); Near(CabinLadders.RungAt(1.0), 2, 1e-9); Near(CabinLadders.RungAt(0.1), 0, 0);
        // The game holds a kitten to a moving rung at 5 m/s at most: half a cosine is pi/2 times the mean at its fastest.
        True(e.SpeedMps * Math.PI / 2.0 < 5.0);
    }

    private static void Cabins()
    {
        ElevatorCabin[] all = ElevatorCabin.All(Dims);
        Equal(all.Length, 8);
        Equal(string.Join(" ", all.Select(c => $"{c.Number}:{c.Spoke}")), "1:1 2:1 3:2 4:2 5:3 6:3 7:4 8:4");
        True(all.All(c => CabinLadders.IsInside(Dims.Elevators, new CabinPoint(1, 0.5, c.Side * 8), c.Side)));
        True(!CabinLadders.IsInside(Dims.Elevators, new CabinPoint(1, 0.5, 8), -1));
    }

    private static void Deck()
    {
        double x = -Dims.SpokeOuterX - 0.5, a = Dims.SpokePhaseDeg * Math.PI / 180.0;
        Vec3 At(double r, double angle, double px) => DrumFrame.FromCylindrical(new Cylindrical(px, r, angle));
        True(FloorStand.IsOverDeck(Dims, At(100, a, x), out double height, out Vec3 up));
        Near(height, 0.5, 1e-9);
        Near(up.X, -1);
        True(FloorStand.IsOverDeck(Dims, At(5, a + 1, x), out _, out _));
        True(FloorStand.IsOverDeck(Dims, At(100, a, -x), out _, out _));
        True(!FloorStand.IsOverDeck(Dims, At(100, a + 0.5, x), out _, out _));
        True(!FloorStand.IsOverDeck(Dims, At(100, a, x + 5), out _, out _));
        True(!FloorStand.IsOverDeck(Dims, At(Dims.FloorRadiusM - 1, a, x), out _, out _));
    }

    private static void Ramp()
    {
        ElevatorSystem e = Dims.Elevators;
        double middle = (Dims.SpokePhaseDeg + 45) * Math.PI / 180;
        (double Height, Vec3 Up) Over(double r, double angle, double out_)
        {
            True(FloorStand.IsOverDeck(Dims, DrumFrame.FromCylindrical(new Cylindrical(-out_, r, angle)), out double height, out Vec3 up));
            return (height, up);
        }
        // Out of a cabin at the hub, along the rim and up the middle.
        Vec3 cabin = new CabinPoint(0.5, 1.5, 8).InDrum(Dims, Dims.SpokePhaseDeg, e.TopRadiusM);
        True(ElevatorCabin.IsInShaft(Dims, cabin));
        Cylindrical at = DrumFrame.ToCylindrical(cabin);
        Near(Over(at.Radius, at.Angle, -cabin.X).Height, 0.5, 1e-9);
        Near(Over(24, middle, e.InnerX + 0.5).Height, 0.5, 1e-9);
        double x = (e.InnerX + Dims.SpokeOuterX) / 2, r = (e.DeckRadiusM + e.RampFootM) / 2;
        var (height, up) = Over(r, middle, x + 0.5);
        True(height is > 0.3 and < 0.5);
        Near(up.Length, 1);
        True(up.X < -0.7 && up.Y * Math.Cos(middle) + up.Z * Math.Sin(middle) > 0.5);
        True(!FloorStand.IsOverDeck(Dims, DrumFrame.FromCylindrical(new Cylindrical(-x + 0.1, r, middle)), out _, out _));
        Near(Over(e.DeckRadiusM - 0.1, middle, Dims.SpokeOuterX + 0.5).Height, 0.5, 1e-9);
        // The other end is flat.
        True(!FloorStand.IsOverDeck(Dims, DrumFrame.FromCylindrical(new Cylindrical(e.InnerX + 1, 24, middle)), out _, out _));
        Cylindrical half = DrumFrame.ToCylindrical(new CabinPoint(1, 1, -8).InDrum(Dims, 105, 120));
        True(ElevatorCabin.IsInShaft(Dims, DrumFrame.FromCylindrical(half)));
        True(!ElevatorCabin.IsInShaft(Dims, DrumFrame.FromCylindrical(half with { X = -345 })));
    }
}
