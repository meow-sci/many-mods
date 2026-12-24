using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>A weight on a rod, from <c>home2-dims.json</c>. Another rod in the file is another weight: nothing else knows how many there are.</summary>
internal sealed record WeightRod
{
    public required string Id { get; init; }

    /// <summary>"radius": the rod lies along the radius at <see cref="AngleDeg"/> and <see cref="X"/>, the place on it is the distance from the
    /// axis, below 0 on the far side. "axis": it lies along the drum at <see cref="AngleDeg"/> and <see cref="RadiusM"/>, the place is x.</summary>
    public required string Along { get; init; }
    public required double AngleDeg { get; init; }
    public double X { get; init; }
    public double RadiusM { get; init; }
    public required double MinM { get; init; }
    public required double MaxM { get; init; }

    /// <summary>Where the weight is when there is nothing to balance.</summary>
    public required double RestM { get; init; }
    public required double MassKg { get; init; }

    /// <summary>Along the drum, along the radius, round the drum.</summary>
    public required double[] SizeM { get; init; }

    public bool IsAlongAxis => Along switch
    {
        "axis" => true,
        "radius" => false,
        _ => throw new FormatException($"counterweight '{Id}': along is axis or radius"),
    };

    /// <summary>The weight's centre in the drum's frame.</summary>
    public Vec3 At(double place)
    {
        double angle = AngleDeg * Math.PI / 180.0, r = IsAlongAxis ? RadiusM : place;
        return new Vec3(IsAlongAxis ? place : X, r * Math.Cos(angle), r * Math.Sin(angle));
    }
}

/// <summary>The tubes along the wall: a flat roof with a ramp on both sides.</summary>
internal sealed record WeightCover
{
    public required double MinX { get; init; }
    public required double MaxX { get; init; }
    public required double RoofHeightM { get; init; }
    public required double RoofHalfWidthM { get; init; }

    /// <summary>From the middle of the tube to where its ramp meets the floor.</summary>
    public required double FootHalfWidthM { get; init; }
}

internal sealed record WeightSystem
{
    /// <summary>How fast a weight slides, m/s.</summary>
    public required double SlewMps { get; init; }
    public required double ColumnWidthM { get; init; }
    public required double ColumnFootWidthM { get; init; }
    public required double ColumnFootHeightM { get; init; }
    public required WeightCover Cover { get; init; }
    public required WeightRod[] Rods { get; init; }

    private double[]? _coverAngles;

    /// <summary>How far the ground stands above the bare floor: on a tube along the wall, or 0.</summary>
    public double GroundRise(double x, double angle, double floorRadius)
    {
        if (x < Cover.MinX || x > Cover.MaxX) return 0.0;
        _coverAngles ??= Rods.Where(r => r.IsAlongAxis).Select(r => r.AngleDeg * Math.PI / 180.0).ToArray();
        double rise = 0.0;
        foreach (double at in _coverAngles)
        {
            double off = floorRadius * Math.Abs(Math.IEEERemainder(angle - at, 2.0 * Math.PI));
            double share = (Cover.FootHalfWidthM - off) / (Cover.FootHalfWidthM - Cover.RoofHalfWidthM);
            rise = Math.Max(rise, Cover.RoofHeightM * Math.Clamp(share, 0.0, 1.0));
        }
        return rise;
    }
}

/// <summary>Mass summed about the drum's centre, in the drum's frame, in doubles.</summary>
internal struct MassSum
{
    public double Mass;
    public Vec3 First;

    /// <summary>The inertia about the drum's centre, not about the centre of mass.</summary>
    public Moments About;

    /// <summary>The same about every axis, for something whose shape hardly matters beside its place.</summary>
    public void AddWeight(WeightRod rod, double place)
    {
        double own = rod.MassKg * rod.SizeM.Sum(s => s * s) / 18.0;
        Add(rod.MassKg, rod.At(place), new Moments(own, 0, own, 0, 0, own));
    }

    public readonly Vec3 Centre => 1.0 / Mass * First;

    /// <param name="own">The body's inertia about its own centre, in the drum's axes.</param>
    public void Add(double mass, Vec3 at, Moments own = default)
    {
        Mass += mass;
        First += mass * at;
        About += own + Shift(mass, at);
    }

    /// <summary>The inertia about the centre of mass.</summary>
    public readonly Moments AboutCentre() => About + Shift(-Mass, Centre);

    private static Moments Shift(double m, Vec3 p) => new(m * (p.Y * p.Y + p.Z * p.Z), -m * p.X * p.Y, m * (p.X * p.X + p.Z * p.Z),
        -m * p.X * p.Z, -m * p.Y * p.Z, m * (p.X * p.X + p.Y * p.Y));
}

/// <summary>
/// Finds where the counterweights have to be. Two things take the spin away from the drum's own axis: a centre of mass beside
/// the axis moves it over, and products of inertia tilt it. Both are measured as metres that the spin axis lies beside the
/// drum's axis at the drum's ends, and the weights go where the sum of the squares is least within what their rods allow.
/// The centre of mass along the axis is brought to the middle in the same way.
/// </summary>
internal static class Balance
{
    private const int Rows = 5, MaxRounds = 20000;
    private const double DoneM = 1e-5;

    /// <summary>What is left over: across the axis at mid length and by tilt at the ends, and along it.</summary>
    /// <param name="OffsetM">Of the centre of mass from the axis.</param>
    /// <param name="TiltM">Of the axis the drum would like to turn about, at the drum's ends.</param>
    /// <param name="AlongM">Of the centre of mass from the middle, along the axis.</param>
    internal readonly record struct Left(double OffsetM, double TiltM, double AlongM);

    /// <param name="others">Everything but the weights: the drum itself and all that is attached to it.</param>
    /// <returns>A place on each rod.</returns>
    public static double[] Solve(IReadOnlyList<WeightRod> rods, in MassSum others, double halfLength)
    {
        int n = rods.Count;
        double[] place = AtRest(rods);
        var slope = new double[n][];
        double[] rest = Errors(rods, place, others, halfLength);
        double steepest = 0.0;
        for (int i = 0; i < n; i++)
        {
            // Straight lines, so one metre of travel shows the whole slope.
            place[i] += 1.0;
            double[] moved = Errors(rods, place, others, halfLength, rest);
            place[i] -= 1.0;
            slope[i] = moved;
            steepest += moved.Sum(v => v * v);
        }
        // Downhill from rest, never past an end: of all places that balance, those nearest to rest.
        double[] last = (double[])place.Clone(), ahead = (double[])place.Clone(), error = new double[Rows];
        double pace = 1.0;
        for (int round = 0; round < MaxRounds; round++)
        {
            for (int k = 0; k < Rows; k++)
            {
                error[k] = rest[k];
                for (int i = 0; i < n; i++) error[k] += slope[i][k] * (ahead[i] - rods[i].RestM);
            }
            double most = 0.0, nextPace = (1.0 + Math.Sqrt(1.0 + 4.0 * pace * pace)) / 2.0, uphill = 0.0;
            for (int i = 0; i < n; i++)
            {
                double gradient = 0.0;
                for (int k = 0; k < Rows; k++) gradient += slope[i][k] * error[k];
                place[i] = Math.Clamp(ahead[i] - gradient / steepest, rods[i].MinM, rods[i].MaxM);
                most = Math.Max(most, Math.Abs(place[i] - ahead[i]));
                uphill += gradient * (place[i] - last[i]);
            }
            // Nesterov's push, started again whenever it leads uphill.
            if (uphill > 0.0) (pace, nextPace) = (1.0, 1.0);
            for (int i = 0; i < n; i++)
            {
                ahead[i] = place[i] + (pace - 1.0) / nextPace * (place[i] - last[i]);
                last[i] = place[i];
            }
            pace = nextPace;
            if (most < DoneM * 1e-2) break;
        }
        return place;
    }

    public static Left Of(IReadOnlyList<WeightRod> rods, double[] place, in MassSum others, double halfLength)
    {
        double[] e = Errors(rods, place, others, halfLength);
        return new Left(Math.Sqrt(e[0] * e[0] + e[1] * e[1]), Math.Sqrt(e[2] * e[2] + e[3] * e[3]), e[4]);
    }

    public static MassSum With(IReadOnlyList<WeightRod> rods, double[] place, MassSum others)
    {
        for (int i = 0; i < rods.Count; i++) others.AddWeight(rods[i], place[i]);
        return others;
    }

    public static double[] AtRest(IReadOnlyList<WeightRod> rods) => rods.Select(r => r.RestM).ToArray();

    /// <summary>One step of the slide towards the targets, no faster than the slew rate.</summary>
    /// <returns>Whether anything moved.</returns>
    public static bool Slide(double[] place, double[] target, double reach)
    {
        bool moved = false;
        for (int i = 0; i < place.Length; i++)
        {
            double step = Math.Clamp(target[i] - place[i], -reach, reach);
            if (step == 0.0) continue;
            place[i] += step;
            moved = true;
        }
        return moved;
    }

    /// <summary>
    /// The rates after mass has moved inside a body that nothing pushes: its angular momentum stays. For a mass that only slides
    /// this is all; the pushes while it moves cancel out between it and the rod.
    /// </summary>
    public static Vec3 Keep(in Moments before, in Moments after, Vec3 rates) => after.Inverse().Apply(before.Apply(rates));

    /// <summary>Metres off: the centre of mass in Y and Z, the tilted axis at the ends in Y and Z, the centre of mass in X.</summary>
    private static double[] Errors(IReadOnlyList<WeightRod> rods, double[] place, in MassSum others, double halfLength, double[]? minus = null)
    {
        MassSum all = With(rods, place, others);
        // Scales from the rest position, so the errors stay straight lines in the places.
        MassSum still = With(rods, AtRest(rods), others);
        double slack = (still.About.YY + still.About.ZZ) / 2.0 - still.About.XX;
        double tilt = halfLength / slack;
        double[] e =
        [
            all.First.Y / still.Mass, all.First.Z / still.Mass,
            // A product of inertia is minus the sum of m x y.
            all.About.YX * tilt, all.About.ZX * tilt,
            all.First.X / still.Mass,
        ];
        if (minus != null)
            for (int k = 0; k < Rows; k++) e[k] -= minus[k];
        return e;
    }
}
