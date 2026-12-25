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
        ("a cabin's plates are its walls, open on the side away from the spoke, and a person can step in and out", Plates),
        ("a cabin at rest is clear of the floor's facets and of the hub, by no more than a small step", Rest),
        ("the hub is sunk between the spokes to where the elevators stop, with a ramp up in each quarter", Ramp),
        ("end B is end A turned half round about the first spoke: sleds, cabins and connectors land on spokes", Ends),
        ("boots hold on the spokes and the hub, not beside them", Deck),
    ];

    private static void RoundTrip()
    {
        var at = new CabinPoint(1.2, 0.6, -7.5);
        CabinPoint back = CabinPoint.Of(Dims, at.InEnd(Dims, 105, 90), 105, 90);
        Near(back.Out, 1.2, 1e-9); Near(back.In, 0.6, 1e-9); Near(back.Along, -7.5, 1e-9);
        Near(DrumFrame.ToCylindrical(new CabinPoint(1, 0, 0).InEnd(Dims, 15, 224)).Radius, 224, 1e-9);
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
        // The game holds a kitten to a moving rung at 5 m/s at most: half a cosine is pi/2 times the mean at its fastest.
        True(e.SpeedMps * Math.PI / 2.0 < 5.0);
    }

    private static void Cabins()
    {
        ElevatorCabin[] all = ElevatorCabin.All(Dims);
        Equal(string.Join(" ", all.Select(c => $"{c.Name}:{c.Spoke}")), "1A:1 2A:1 3A:2 4A:2 5A:3 6A:3 7A:4 8A:4 1B:1 2B:1 3B:2 4B:2 5B:3 6B:3 7B:4 8B:4");
        True(all.Select(c => c.Slot).SequenceEqual(Enumerable.Range(0, 16)));
        True(all.All(c => Math.Sign(c.Middle(Dims, 100).X) == (c.End.IsTurned ? 1 : -1) && ElevatorCabin.IsInShaft(Dims, c.Middle(Dims, 100))));
        True(all.All(c => CabinLadders.IsInside(Dims.Elevators, new CabinPoint(1, 0.5, c.Side * 8), c.Side)));
        True(!CabinLadders.IsInside(Dims.Elevators, new CabinPoint(1, 0.5, 8), -1));
    }

    private static void Plates()
    {
        ElevatorSystem e = Dims.Elevators;
        foreach (ElevatorCabin cabin in ElevatorCabin.All(Dims))
        {
            var (across, up, away) = cabin.Axes;
            Near((Vec3.Cross(across, up) - away).Length, 0, 1e-12);
            Vec3 middle = cabin.Middle(Dims, 100);
            Near(cabin.Away(Dims, middle, 100), 0, 0);
            // Half the width further on is the open side, away from the spoke and out of it.
            CabinPoint door = cabin.PointOf(Dims, middle + e.WidthM / 2 * away, 100);
            Near(cabin.Side * door.Along, e.FarM, 1e-9);
            Near(cabin.Away(Dims, middle + (e.WidthM / 2 + 1) * away, 100), 1, 1e-9);
            Near(cabin.Away(Dims, middle + (e.HeightM / 2 + 2) * up, 100), 2, 1e-9);
            bool Solid(Vec3 at) => CabinPlate.All(e).Any(p => p.LeanRad == 0.0 && Math.Abs(at.X - p.Centre.X) <= p.Size.X / 2 && Math.Abs(at.Y - p.Centre.Y) <= p.Size.Y / 2 && Math.Abs(at.Z - p.Centre.Z) <= p.Size.Z / 2);
            double skin = e.WallM / 2;
            True(!Solid(Vec3.Zero) && !Solid(new Vec3(0, 0, e.WidthM / 2 - skin)));
            True(Solid(new Vec3(0, 0, -e.WidthM / 2 + skin)) && Solid(new Vec3(0, -e.HeightM / 2 + skin, 0)) && Solid(new Vec3(0, e.HeightM / 2 - skin, 0)));
            True(Solid(new Vec3(e.DepthM / 2 - skin, 0, 0)) && Solid(new Vec3(-e.DepthM / 2 + skin, 0, 0)));
        }
    }

    private static void Rest()
    {
        ElevatorSystem e = Dims.Elevators;
        foreach (ElevatorCabin cabin in ElevatorCabin.All(Dims))
            for (double along = e.NearM; along <= e.FarM; along += 0.05)
            {
                double c = Math.Sqrt(e.RestRadiusM * e.RestRadiusM + along * along), angle = cabin.AngleDeg * Math.PI / 180 + cabin.Side * Math.Asin(along / c);
                double gap = DrumFrame.FloorRadiusAt(Dims, angle) - c;
                True(gap > 0.01);
                if (along > e.FarM - 0.1) True(gap + e.WallM < 0.12);
            }
        // The sill: from the top of the floor down to just over the drum's floor.
        CabinPlate sill = CabinPlate.All(e).Single(p => p.LeanRad != 0.0);
        (double sin, double cos) = Math.SinCos(sill.LeanRad);
        double Top(double end) => sill.Centre.Y + sill.Size.Y / 2 * cos - end * sill.Size.Z / 2 * sin + e.HeightM / 2;
        double Out(double end) => sill.Centre.Z + sill.Size.Y / 2 * sin + end * sill.Size.Z / 2 * cos;
        Near(Top(-1), e.WallM, 1e-9); Near(Out(-1), e.WidthM / 2, 1e-9);
        Near(Top(1), e.SillEndM, 1e-9); Near(Out(1), e.WidthM / 2 + e.SillM, 1e-9);
        foreach (ElevatorCabin cabin in ElevatorCabin.All(Dims))
        {
            double end = e.FarM + e.SillM, c = Math.Sqrt(e.RestRadiusM * e.RestRadiusM + end * end), angle = cabin.AngleDeg * Math.PI / 180 + cabin.Side * Math.Asin(end / c);
            True(DrumFrame.FloorRadiusAt(Dims, angle) - c + e.SillEndM is > 0.01 and < 0.03);
        }
        True(e.NearM - Dims.SpokeWidthM / 2 is > 0.01 and < 0.1);
        True(e.GapM is > 0.01 and < 0.1);
    }

    private static void Ends()
    {
        DrumEnd a = DrumEnd.Of(Dims, EndId.A), b = DrumEnd.Of(Dims, EndId.B);
        var at = new Vec3(-345, 3, 7);
        Near(a.Turn(at), at);
        Near(b.Turn(b.Turn(at)), at);
        Near(b.Turn(at).X, 345, 1e-9);
        Near(Vec3.Cross(b.Turn(new Vec3(1, 0, 0)), b.Turn(new Vec3(0, 1, 0))), b.Turn(new Vec3(0, 0, 1)));
        foreach (double deg in new[] { 15.0, 105, 195, 285, 40 })
        {
            Cylindrical there = DrumFrame.ToCylindrical(b.Turn(DrumFrame.FromCylindrical(new Cylindrical(-345, 80, deg * Math.PI / 180))));
            Near(there.Radius, 80, 1e-9);
            Near(SledPath.Turn(there.Angle * 180 / Math.PI, b.TurnDeg(deg)), 0, 1e-9);
        }
        Equal(string.Join(" ", new[] { 15.0, 105, 195, 285 }.Select(d => (b.TurnDeg(d) + 360) % 360)), "15 285 195 105");
        Equal(DrumEnd.At(Dims, new Vec3(1, 0, 0)).Letter, 'B');
        SledSystem sleds = Dims.Sleds;
        Equal(string.Join(" ", sleds.NamesAt(b)), "1B 2B 3B 4B");
        Equal(sleds.NameOf(sleds.PartId + "3A"), "3A");
        True(sleds.NameOf(sleds.PartId) == null && sleds.NameOf("Home2_Prefab_Drum") == null);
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
        Vec3 cabin = new CabinPoint(0.5, 1.5, 8).InEnd(Dims, Dims.SpokePhaseDeg, e.TopRadiusM);
        True(ElevatorCabin.IsInShaft(Dims, cabin));
        Cylindrical at = DrumFrame.ToCylindrical(cabin);
        Near(Over(at.Radius, at.Angle, -cabin.X).Height, 0.5 + e.GapM, 1e-9);
        Near(Over(24, middle, e.InnerX + 0.5).Height, 0.5, 1e-9);
        double x = (e.InnerX + Dims.SpokeOuterX) / 2, r = (e.DeckRadiusM + e.RampFootM) / 2;
        var (height, up) = Over(r, middle, x + 0.5);
        True(height is > 0.3 and < 0.5);
        Near(up.Length, 1);
        True(up.X < -0.7 && up.Y * Math.Cos(middle) + up.Z * Math.Sin(middle) > 0.5);
        True(!FloorStand.IsOverDeck(Dims, DrumFrame.FromCylindrical(new Cylindrical(-x + 0.1, r, middle)), out _, out _));
        Near(Over(e.DeckRadiusM - 0.1, middle, Dims.SpokeOuterX + 0.5).Height, 0.5, 1e-9);
        // The other end is the same.
        True(FloorStand.IsOverDeck(Dims, DrumFrame.FromCylindrical(new Cylindrical(x + 0.5, r, middle)), out double there, out Vec3 upThere));
        Near(there, height, 1e-9);
        Near(upThere, new Vec3(-up.X, up.Y, up.Z));
        Cylindrical half = DrumFrame.ToCylindrical(new CabinPoint(1, 1, -8).InEnd(Dims, 105, 120));
        True(ElevatorCabin.IsInShaft(Dims, DrumFrame.FromCylindrical(half)));
        True(!ElevatorCabin.IsInShaft(Dims, DrumFrame.FromCylindrical(half with { X = -345 })));
    }
}
