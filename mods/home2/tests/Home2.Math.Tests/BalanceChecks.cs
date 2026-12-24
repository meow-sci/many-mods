using System;
using System.IO;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>The counterweights: where they have to be, how they get there, and the ground over their tubes.</summary>
internal static class BalanceChecks
{
    private const double Deg = Math.PI / 180.0;
    private static readonly DrumDims Dims = DrumDims.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-dims.json")));
    private static readonly WeightRod[] Rods = Dims.Counterweights.Rods;
    private static readonly double Half = Dims.LengthM / 2;

    public static readonly (string Name, Action Run)[] All =
    [
        ("mass sums follow the parallel axis theorem about any place", Sums),
        ("the drum with its weights at rest and both ports on is centred and round", Centred),
        ("weights balance a load anywhere on the floor within their limits, and stay on their rods", Balances),
        ("more than they can carry leaves the weights at their ends and still better than at rest", Saturates),
        ("nothing to balance keeps every weight at rest", Idle),
        ("weights slide no faster than the slew rate and end on their targets", Slides),
        ("weights that move in a free drum keep its angular momentum", KeepsMomentum),
        ("rods at one end never let their weights meet, and none leaves the drum", Clearances),
        ("the ground rises over a tube: flat on the roof, evenly down the ramps", Ground),
        ("a kitten stands on a tube's roof", StandsOnTube),
    ];

    private static MassSum Drum()
    {
        // As in game: the two docking ports hang on it.
        MassSum sum = Dims.Hull();
        const double port = 261.3, offset = 0.3014;
        sum.Add(port, new Vec3(-Half - offset, 0, 0));
        sum.Add(port, new Vec3(Dims.PortInnerMountX + offset, 0, 0));
        return sum;
    }

    private static MassSum Loaded(double tonnes, double x, double angleDeg, double radius = 224)
    {
        MassSum sum = Drum();
        sum.Add(tonnes * 1000, new Vec3(x, radius * Math.Cos(angleDeg * Deg), radius * Math.Sin(angleDeg * Deg)));
        return sum;
    }

    private static void Sums()
    {
        var two = new MassSum();
        two.Add(3, new Vec3(1, 2, 3));
        two.Add(5, new Vec3(-2, 0, 4), new Moments(1, 0, 2, 0, 0, 3));
        Vec3 c = two.Centre;
        Near(c, 1.0 / 8.0 * new Vec3(3 - 10, 6, 9 + 20));
        double xx = 0, yx = 0;
        foreach (var (m, p) in new[] { (3.0, new Vec3(1, 2, 3)), (5.0, new Vec3(-2, 0, 4)) })
        {
            Vec3 d = p - c;
            xx += m * (d.Y * d.Y + d.Z * d.Z);
            yx -= m * d.X * d.Y;
        }
        Near(two.AboutCentre().XX, xx + 1);
        Near(two.AboutCentre().YX, yx);
    }

    private static void Centred()
    {
        MassSum all = Balance.With(Rods, Balance.AtRest(Rods), Drum());
        True(all.Centre.Length < 1e-4);
        Moments i = all.AboutCentre();
        True(Math.Abs(i.YY / i.ZZ - 1) < 1e-9 && Math.Abs(i.YX / i.XX) < 1e-12 && Math.Abs(i.ZY / i.XX) < 1e-12);
        // Neither a flywheel nor a pencil is a trouble to a rigid body, but moments that are nearly equal are.
        True(Math.Abs(i.XX / i.YY - 1) > 0.1);
    }

    private static void Balances()
    {
        var random = new Random(3);
        for (int n = 0; n < 200; n++)
        {
            // 500 t anywhere.
            MassSum others = Loaded(500 * random.NextDouble(), (random.NextDouble() - 0.5) * 660, random.NextDouble() * 360);
            double[] at = Balance.Solve(Rods, others, Half);
            for (int i = 0; i < Rods.Length; i++) True(at[i] >= Rods[i].MinM && at[i] <= Rods[i].MaxM);
            Balance.Left left = Balance.Of(Rods, at, others, Half), rest = Balance.Of(Rods, Balance.AtRest(Rods), others, Half);
            if (left.OffsetM > 1e-3 || left.TiltM > 1e-3) throw new Exception($"load {n}: {left}");
            True(Math.Abs(left.AlongM) <= Math.Abs(rest.AlongM) + 1e-9);
        }
        // Along the axis within the reach of the four trim weights: 1,000 t over 300 m.
        MassSum along = Loaded(1000, 280, 0, 0);
        True(Math.Abs(Balance.Of(Rods, Balance.Solve(Rods, along, Half), along, Half).AlongM) < 1e-3);
    }

    private static void Saturates()
    {
        MassSum others = Loaded(5000, 0, 60);
        double[] at = Balance.Solve(Rods, others, Half);
        Balance.Left left = Balance.Of(Rods, at, others, Half), rest = Balance.Of(Rods, Balance.AtRest(Rods), others, Half);
        True(left.OffsetM > 0.1 && left.OffsetM < 0.7 * rest.OffsetM);
        True(at.Where((v, i) => v == Rods[i].MinM || v == Rods[i].MaxM).Any());
    }

    private static void Idle()
    {
        double[] at = Balance.Solve(Rods, Drum(), Half);
        for (int i = 0; i < Rods.Length; i++) Near(at[i], Rods[i].RestM, 0.05);
    }

    private static void Slides()
    {
        double[] at = [0, 10, -5], to = [3, 10, -5.2];
        True(Balance.Slide(at, to, 0.5));
        Near(at[0], 0.5);
        Equal(at[1], 10.0);
        Equal(at[2], -5.2);
        int steps = 1;
        while (Balance.Slide(at, to, 0.5)) steps++;
        Equal(steps, 6);
        Equal(at[0], 3.0);
    }

    private static void KeepsMomentum()
    {
        MassSum others = Loaded(800, 200, 30);
        double[] at = Balance.AtRest(Rods), to = Balance.Solve(Rods, others, Half);
        var rates = new Vec3(0.2094395, 0, 0);
        Moments now = Balance.With(Rods, at, others).AboutCentre();
        Vec3 before = now.Apply(rates);
        while (Balance.Slide(at, to, 0.5))
        {
            Moments next = Balance.With(Rods, at, others).AboutCentre();
            rates = Balance.Keep(now, next, rates);
            now = next;
        }
        Vec3 after = now.Apply(rates);
        True((after - before).Length < 1e-9 * before.Length);
        // The spin hardly changes: the weights are a thousandth of the drum.
        Near(rates.X / 0.2094395, 1, 2e-3);
    }

    private static void Clearances()
    {
        foreach (WeightRod a in Rods)
        {
            foreach (double place in new[] { a.MinM, a.RestM, a.MaxM })
            {
                Vec3 p = a.At(place);
                True(Math.Abs(p.X) + a.SizeM[0] / 2 < Half);
                double outer = a.IsAlongAxis ? a.RadiusM + a.SizeM[1] / 2 : Math.Abs(place) + a.SizeM[1] / 2;
                True(outer < Dims.FloorRadiusM + Dims.ShellThicknessM);
                True(place >= a.MinM && place <= a.MaxM);
            }
            foreach (WeightRod b in Rods)
            {
                if (ReferenceEquals(a, b) || a.IsAlongAxis || b.IsAlongAxis) continue;
                bool passX = Math.Abs(a.X - b.X) > (a.SizeM[0] + b.SizeM[0]) / 2;
                // Beside each other at the same place along the drum: neither comes near the axis.
                True(passX || (a.MinM > a.SizeM[1] * 2 && b.MinM > b.SizeM[1] * 2));
            }
        }
    }

    private static void Ground()
    {
        WeightSystem w = Dims.Counterweights;
        WeightRod trim = Rods.First(r => r.IsAlongAxis);
        double angle = trim.AngleDeg * Deg;
        double At(double aside, double x = 0) => w.GroundRise(x, angle + aside / Dims.FloorRadiusM, Dims.FloorRadiusM);
        Near(At(0), w.Cover.RoofHeightM);
        Near(At(-w.Cover.RoofHalfWidthM), w.Cover.RoofHeightM);
        Near(At((w.Cover.RoofHalfWidthM + w.Cover.FootHalfWidthM) / 2), w.Cover.RoofHeightM / 2);
        Near(At(w.Cover.FootHalfWidthM + 0.1), 0);
        Near(At(0, w.Cover.MaxX + 0.1), 0);
        Near(w.GroundRise(0, angle + 2 * Math.PI, Dims.FloorRadiusM), w.Cover.RoofHeightM);
        Near(DrumFrame.GroundRadiusAt(Dims, 0, angle), Dims.FloorRadiusM - w.Cover.RoofHeightM);
    }

    private static void StandsOnTube()
    {
        double angle = Rods.First(r => r.IsAlongAxis).AngleDeg * Deg, r = Dims.FloorRadiusM - Dims.Counterweights.Cover.RoofHeightM - 0.6;
        True(FloorStand.IsAtFloor(Dims, new Vec3(0, r * Math.Cos(angle), r * Math.Sin(angle)), 0.7));
        True(!FloorStand.IsAtFloor(Dims, new Vec3(0, r, 0), 0.7));
    }
}
