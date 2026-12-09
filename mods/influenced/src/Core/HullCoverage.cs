using System;
using System.Collections.Generic;

namespace MeowSci.Influenced.Core;

/// <summary>A point or direction in the vessel's assembly frame, metres (game-free stand-in for the game's double3).</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    public static Vec3 Cross(Vec3 a, Vec3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    public double Length() => Math.Sqrt(Dot(this, this));
}

/// <summary>
/// One point of a vessel's hull as a ray from the side met it (see the game's <c>HullSampler</c>), in the vessel's
/// assembly frame.
/// </summary>
/// <param name="Position">Where the ray met the hull.</param>
/// <param name="Normal">The hull's outward normal there (unit).</param>
/// <param name="BodyRadius">
/// Half the width of the body the point is on, as that view saw it (a run of neighbouring hits on the same part): the
/// core stage, a side booster, a tank. Logos are sized to it.
/// </param>
/// <param name="Centrality">0 on the middle of that body as the view saw it, 1 at its silhouette edge.</param>
public readonly record struct HullSample(Vec3 Position, Vec3 Normal, double BodyRadius, double Centrality);

/// <summary>
/// A logo's projection box on the hull, as the decal renderer builds it: centred on <see cref="Centre"/>, +z along
/// <see cref="Normal"/>, the image's top along <see cref="Up"/> laid onto the hull and turned <see cref="RollDeg"/>
/// about the normal; <see cref="Width"/> x <see cref="Height"/> x <see cref="Depth"/> metres.
/// </summary>
public readonly record struct LogoBox(Vec3 Centre, Vec3 Normal, Vec3 Up, double RollDeg, double Width, double Height,
    double Depth);

/// <summary>
/// How much of a hull a set of logos covers, measured on <see cref="HullSample"/>s. A sample is covered when it is
/// inside a logo's box and faces the logo closely enough for the decal shader to paint it there (the shader's
/// <c>NormalCutoff</c>). Transparent parts of an image count as covered: this measures where logos are, not pixels.
/// </summary>
public static class HullCoverage
{
    /// <summary>The decal shader's <c>NormalCutoff</c>: it paints a surface only where it faces the box's +z by this much.</summary>
    public const double NormalCutoff = 0.2;

    /// <summary>Whether <paramref name="box"/> paints <paramref name="sample"/>.</summary>
    public static bool Covers(in LogoBox box, in HullSample sample) => Covers(box, sample, 1.0, NormalCutoff);

    /// <summary>
    /// Whether the middle <paramref name="inner"/> share of <paramref name="box"/>'s face reaches
    /// <paramref name="sample"/> where the hull faces the box by at least <paramref name="facing"/>.
    /// </summary>
    public static bool Covers(in LogoBox box, in HullSample sample, double inner, double facing)
    {
        if (!TryAxes(box, out var x, out var y, out var z))
            return false;
        if (Vec3.Dot(sample.Normal, z) < facing)
            return false;
        var d = sample.Position - box.Centre;
        return Math.Abs(Vec3.Dot(d, x)) <= box.Width * 0.5 * inner
               && Math.Abs(Vec3.Dot(d, y)) <= box.Height * 0.5 * inner
               && Math.Abs(Vec3.Dot(d, z)) <= box.Depth * 0.5;
    }

    /// <summary>How far the box reaches either way along <paramref name="axis"/> (unit) from its centre.</summary>
    public static double HalfExtent(in LogoBox box, Vec3 axis)
    {
        if (!TryAxes(box, out var x, out var y, out var z))
            return 0;
        return Math.Abs(Vec3.Dot(x, axis)) * box.Width * 0.5 + Math.Abs(Vec3.Dot(y, axis)) * box.Height * 0.5
               + Math.Abs(Vec3.Dot(z, axis)) * box.Depth * 0.5;
    }

    /// <summary>The share of <paramref name="samples"/> some box covers, 0 to 1 (0 when there are no samples).</summary>
    public static double Fraction(IReadOnlyList<HullSample> samples, IReadOnlyList<LogoBox> boxes)
    {
        if (samples.Count == 0)
            return 0;
        var covered = 0;
        foreach (var sample in samples)
            foreach (var box in boxes)
                if (Covers(box, sample))
                {
                    covered++;
                    break;
                }
        return (double)covered / samples.Count;
    }

    /// <summary>The box's axes: x across the image, y its top, z its normal (the decal renderer's frame).</summary>
    public static bool TryAxes(in LogoBox box, out Vec3 x, out Vec3 y, out Vec3 z)
    {
        x = y = z = default;
        var n = box.Normal.Length();
        if (!(n > 0) || !double.IsFinite(n))
            return false;
        z = box.Normal * (1.0 / n);
        if (!TryTangent(box.Up, z, out var up) && !TryTangent(new Vec3(0, 1, 0), z, out up)
            && !TryTangent(new Vec3(1, 0, 0), z, out up))
            return false;
        var across = Vec3.Cross(up, z);
        var roll = box.RollDeg * Math.PI / 180.0;
        var (cos, sin) = (Math.Cos(roll), Math.Sin(roll));
        x = across * cos + up * sin;
        y = up * cos - across * sin;
        return true;
    }

    private static bool TryTangent(Vec3 reference, Vec3 z, out Vec3 tangent)
    {
        tangent = reference - z * Vec3.Dot(reference, z);
        var length = tangent.Length();
        if (!(length > 1e-6) || !double.IsFinite(length))
            return false;
        tangent *= 1.0 / length;
        return true;
    }
}

/// <summary>One Influencer logo, laid on a hull sample (the game anchors it where that sample's ray met the hull).</summary>
public readonly record struct PlannedPatch(int SampleIndex, int LogoIndex, double Width, double Height, double Depth,
    double RollDeg, bool FlipX, bool FlipY, bool UprightToVessel);

/// <summary>
/// The Influencer level: plaster the whole hull. Rather than spreading logos over the vessel's bounding cylinder
/// (which on a rocket with side boosters mostly lands on the core and leaves the boosters bare), it works from
/// samples of the hull itself and keeps putting a logo on a spot nothing covers yet, sized to the body under it,
/// until nearly all of the hull is covered or it reaches <see cref="MaxLogos"/>. Overlap, odd angles and mirrored
/// logos are the point. Game-free and deterministic for a given seed.
/// </summary>
/// <remarks>
/// It counts a spot covered only inside the middle <see cref="SolidShare"/> of a logo, where the hull faces it by at
/// least <see cref="SolidFacing"/>: a logo's margins are often transparent and its edges fade where the hull curves
/// away, so planning on whole boxes leaves the hull looking bare between logos. No box reaches past either end of the
/// hull along the long axis, so nothing spills onto the launch pad.
/// </remarks>
public static class InfluencerPlanner
{
    /// <summary>The most logos one vessel gets.</summary>
    public const int MaxLogos = 128;

    /// <summary>The fewest (a small craft still looks plastered).</summary>
    public const int MinLogos = 10;

    /// <summary>Stop once this share of the hull is covered.</summary>
    public const double TargetCoverage = 0.97;

    /// <summary>The middle share of a logo's face counted as covering the hull.</summary>
    public const double SolidShare = 0.8;

    /// <summary>How squarely the hull must face a logo for it to count as covered (the shader paints down to 0.2, faded).</summary>
    public const double SolidFacing = 0.4;

    /// <summary>A logo that must shrink below this share of its planned size to keep off the ends is not placed.</summary>
    private const double MinFit = 0.35;

    /// <summary>
    /// Logos for the hull <paramref name="samples"/> describe. <paramref name="longAxis"/> is the vessel's long axis
    /// (logos lie along it); <paramref name="vesselUp"/> is its "up" (square logos stand upright to it);
    /// <paramref name="maxAlong"/> caps a logo's length along the axis, metres.
    /// </summary>
    public static List<PlannedPatch> Plan(IReadOnlyList<HullSample> samples, Vec3 longAxis, Vec3 vesselUp,
        double maxAlong, IReadOnlyList<LogoInfo> logos, int seed, out double coverage)
    {
        var plan = new List<PlannedPatch>();
        coverage = 0;
        if (samples.Count == 0 || logos.Count == 0)
            return plan;
        var random = new Random(seed);
        var covered = new bool[samples.Count];
        var blocked = new bool[samples.Count];
        var (low, high) = AxialRange(samples, longAxis);
        var uncovered = samples.Count;
        var target = (int)Math.Ceiling(samples.Count * (1.0 - TargetCoverage));
        var misses = 0;
        while (plan.Count < MaxLogos && (uncovered > target || plan.Count < MinLogos) && misses < 64)
        {
            // A spot nothing covers yet, preferring the middle of a body as one view saw it (a logo centred there
            // wraps the body; one centred on a silhouette edge mostly hangs in the air). Once all is covered, any
            // spot (so a small craft still gets MinLogos).
            var index = PickSpot(samples, covered, blocked, random, uncovered > 0);
            var sample = samples[index];
            var logo = random.Next(logos.Count);
            var patch = Size(sample, index, logo, logos[logo], maxAlong, random);
            if (!TryKeepWithinEnds(ref patch, sample, longAxis, vesselUp, low, high))
            {
                // Too near an end for a logo to sit there whole: leave the spot to its neighbours' logos.
                blocked[index] = true;
                misses++;
                continue;
            }
            var box = Box(sample, patch, longAxis, vesselUp);
            var newly = 0;
            for (var i = 0; i < samples.Count; i++)
                if (!covered[i] && HullCoverage.Covers(box, samples[i], SolidShare, SolidFacing))
                {
                    covered[i] = true;
                    newly++;
                }
            // A logo that covers nothing new is only worth it while making up MinLogos.
            if (newly == 0 && uncovered > 0 && plan.Count >= MinLogos)
            {
                misses++;
                continue;
            }
            uncovered -= newly;
            plan.Add(patch);
        }
        coverage = 1.0 - (double)uncovered / samples.Count;
        return plan;
    }

    /// <summary>The box a planned patch makes, for coverage (and the game, which composes the same frame).</summary>
    public static LogoBox Box(in HullSample sample, in PlannedPatch patch, Vec3 longAxis, Vec3 vesselUp)
        => new(sample.Position, sample.Normal, patch.UprightToVessel ? vesselUp : longAxis, patch.RollDeg, patch.Width,
            patch.Height, patch.Depth);

    /// <summary>The span of the hull along <paramref name="axis"/>: the lowest and highest sample.</summary>
    public static (double Low, double High) AxialRange(IReadOnlyList<HullSample> samples, Vec3 axis)
    {
        var (low, high) = (double.PositiveInfinity, double.NegativeInfinity);
        foreach (var sample in samples)
        {
            var t = Vec3.Dot(sample.Position, axis);
            low = Math.Min(low, t);
            high = Math.Max(high, t);
        }
        return (low, high);
    }

    /// <summary>Shrinks a patch until its box stays between the hull's ends; false when that leaves too little of it.</summary>
    private static bool TryKeepWithinEnds(ref PlannedPatch patch, in HullSample sample, Vec3 axis, Vec3 vesselUp,
        double low, double high)
    {
        var reach = HullCoverage.HalfExtent(Box(sample, patch, axis, vesselUp), axis);
        var centre = Vec3.Dot(sample.Position, axis);
        var room = Math.Min(centre - low, high - centre);
        if (!(reach > room))
            return true;
        var fit = room / reach;
        if (!(fit >= MinFit))
            return false;
        patch = patch with
        {
            Width = patch.Width * fit, Height = patch.Height * fit, Depth = Math.Max(0.3, patch.Depth * fit),
        };
        // Depth has a floor, so check again rather than trust the scale.
        return !(HullCoverage.HalfExtent(Box(sample, patch, axis, vesselUp), axis) > room * 1.0001);
    }

    private static int PickSpot(IReadOnlyList<HullSample> samples, bool[] covered, bool[] blocked, Random random,
        bool uncoveredOnly)
    {
        // Rejection sampling: uniform over samples, so bodies get logos in proportion to their bare area.
        for (var attempt = 0; attempt < 4096; attempt++)
        {
            var i = random.Next(samples.Count);
            if (blocked[i] || (uncoveredOnly && covered[i]))
                continue;
            if (samples[i].Centrality > 0.6 && attempt < 2048)
                continue;
            return i;
        }
        for (var i = 0; i < samples.Count; i++)
            if (!covered[i] && !blocked[i])
                return i;
        return random.Next(samples.Count);
    }

    /// <summary>
    /// Sizes a logo to the body under the sample: across the body it spans 1.6 to 2.6 body radii (a decal wraps a
    /// cylinder up to about two radii before the curve turns away from it), along the axis as its shape gives,
    /// capped at <paramref name="maxAlong"/>. Turned up to 60 degrees either way, sometimes mirrored.
    /// </summary>
    private static PlannedPatch Size(in HullSample sample, int index, int logoIndex, LogoInfo logo, double maxAlong,
        Random random)
    {
        var aspect = logo.Aspect > 0 && double.IsFinite(logo.Aspect) ? logo.Aspect : 1.0;
        var r = Math.Max(0.05, sample.BodyRadius);
        var across = r * (1.6 + random.NextDouble() * 1.0);
        double width, height, roll;
        var upright = false;
        switch (logo.Orientation)
        {
            case LogoOrientation.Horizontal:
                // Width along the axis, height across it.
                height = across;
                width = Math.Min(height * aspect, maxAlong);
                height = width / aspect;
                roll = 90.0;
                break;
            case LogoOrientation.Vertical:
                width = across;
                height = Math.Min(width / aspect, maxAlong);
                width = height * aspect;
                roll = 0.0;
                break;
            default:
                var side = Math.Min(across, maxAlong);
                width = aspect >= 1 ? side : side * aspect;
                height = aspect >= 1 ? side / aspect : side;
                roll = 0.0;
                upright = true;
                break;
        }
        roll += (random.NextDouble() * 2.0 - 1.0) * 60.0;
        // Deep enough to reach round the body's curve (its far edge sits about a radius behind the centre), never
        // through to its far side, which faces away and is not painted anyway.
        var depth = Math.Max(0.3, 2.0 * r);
        return new PlannedPatch(index, logoIndex, width, height, depth, roll,
            FlipX: random.NextDouble() < 0.15, FlipY: random.NextDouble() < 0.05, upright);
    }
}
