using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Influenced.Core;

/// <summary>The vessel as the planner sees it: a cylinder around its longest axis.</summary>
/// <param name="Length">Extent along the longest axis, metres.</param>
/// <param name="Radius">Half the larger of the two other extents, metres.</param>
/// <param name="PartCount">How many parts it has (a crowded vessel counts as large).</param>
public readonly record struct VesselShape(double Length, double Radius, int PartCount);

/// <summary>What the planner needs to know about a logo.</summary>
public readonly record struct LogoInfo(double Aspect, LogoOrientation Orientation);

/// <summary>
/// One logo to put on the vessel, in the vessel's cylinder coordinates. The game layer casts a ray at
/// the hull from (<see cref="AxialFraction"/>, <see cref="AzimuthDeg"/>) and lays the logo where it hits.
/// </summary>
/// <param name="LogoIndex">Index into the logos the planner was given.</param>
/// <param name="AxialFraction">Position along the long axis, -0.5 (bottom) to 0.5 (top).</param>
/// <param name="AzimuthDeg">Angle around the long axis; 0 faces the camera.</param>
/// <param name="Width">Image width on the hull, metres.</param>
/// <param name="Height">Image height on the hull, metres.</param>
/// <param name="Depth">Projection depth through the hull, metres (shallower than the hull is wide).</param>
/// <param name="RollDeg">
/// Turn about the hull normal from the reference, where the image's top points along the long axis
/// (towards +0.5). 90 runs the image's width along the axis, reading bottom to top.
/// </param>
/// <param name="UprightToVessel">
/// Square logos: take the image's top from the vessel's own "up" rather than from its long axis (they
/// differ on a vessel built lying down).
/// </param>
public readonly record struct PlannedLogo(
    int LogoIndex,
    double AxialFraction,
    double AzimuthDeg,
    double Width,
    double Height,
    double Depth,
    double RollDeg,
    bool UprightToVessel,
    bool FlipX = false,
    bool FlipY = false);

/// <summary>
/// Decides how many logos go where for "Auto apply brand", by level. Game-free and deterministic for a
/// given seed; the game passes a fresh seed and the logos the vessel wore last time, so every re-brand
/// gives a new layout and, where the brand has others, different logos.
/// </summary>
/// <remarks>
/// <para><b>Orientation rules.</b> A horizontal logo runs its width along the vessel's long axis (the
/// way a name is painted up the side of a rocket); a vertical logo stands with its height along the long
/// axis; a square logo stands upright with the vessel's "up".</para>
/// <para><b>Levels.</b> Tasteful: one logo on a small vessel, two (on opposite sides) on a large one,
/// modestly sized. Not tasteful: rings of bigger logos on several sides, cycling through every logo.
/// Influencer: dozens, anywhere, overlapping, oversized, at random angles and sometimes mirrored.</para>
/// </remarks>
public static class AutoBrandPlanner
{
    /// <summary>A vessel at least this long (metres) is large.</summary>
    public const double LargeLength = 12.0;

    /// <summary>A vessel with at least this many parts is large.</summary>
    public const int LargePartCount = 15;

    /// <summary>How far round the hull a logo may wrap, as a multiple of the radius (beyond it the decal fades on the curve).</summary>
    private const double MaxAcrossPerRadius = 1.2;

    public static bool IsLarge(VesselShape vessel)
        => vessel.Length >= LargeLength || vessel.PartCount >= LargePartCount;

    /// <summary>The logos to apply; empty when there are no logos or the vessel has no size.</summary>
    /// <param name="recent">
    /// Indices of the logos the vessel wore from the last auto-brand. Tasteful picks a logo outside them when
    /// the brand has one; not tasteful starts its cycle with the logos outside them.
    /// </param>
    public static List<PlannedLogo> Plan(VesselShape vessel, IReadOnlyList<LogoInfo> logos, BrandingLevel level, int seed,
        IReadOnlyCollection<int>? recent = null)
    {
        var plan = new List<PlannedLogo>();
        if (logos.Count == 0 || !(vessel.Length > 0) || !(vessel.Radius > 0)
            || !double.IsFinite(vessel.Length) || !double.IsFinite(vessel.Radius))
            return plan;

        var random = new Random(seed);
        var large = IsLarge(vessel);
        switch (level)
        {
            case BrandingLevel.Tasteful:
            {
                // A logo it did not wear last time (the best-fitting shape among those), on the camera
                // side, a little above the middle; a large vessel gets the same again on the far side.
                var index = PickFresh(logos, recent, random);
                plan.Add(Place(vessel, logos, index, 0.12, 0.0, 0.75));
                if (large)
                    plan.Add(Place(vessel, logos, index, 0.12, 180.0, 0.75));
                break;
            }
            case BrandingLevel.NotTasteful:
            {
                // Two rings (three or four logos round each), every logo in turn in a shuffled order that
                // starts with the ones it did not wear last time, full size.
                var perRing = large ? 4 : 3;
                double[] rings = large ? [0.28, -0.05, -0.32] : [0.22, -0.2];
                var order = FreshFirst(logos.Count, recent, random);
                var next = 0;
                foreach (var ring in rings)
                {
                    var twist = random.NextDouble() * 30.0;
                    for (var i = 0; i < perRing; i++)
                        plan.Add(Place(vessel, logos, order[next++ % order.Length], ring,
                            twist + i * 360.0 / perRing, 1.0));
                }
                break;
            }
            case BrandingLevel.Influencer:
            {
                // Plaster it: enough logos to cover the hull about twice over, anywhere, any size up to
                // well past the hull's width, any angle, sometimes mirrored. Overlap is the point.
                var hullArea = vessel.Length * 2.0 * Math.PI * vessel.Radius;
                var typical = Math.Pow(Math.Min(vessel.Length * 0.3, vessel.Radius * MaxAcrossPerRadius), 2);
                var count = (int)Math.Clamp(Math.Round(2.0 * hullArea / Math.Max(typical, 1e-6)), 14, 64);
                for (var i = 0; i < count; i++)
                {
                    var logo = random.Next(logos.Count);
                    var fit = Place(vessel, logos, logo, random.NextDouble() - 0.5, random.NextDouble() * 360.0,
                        0.7 + random.NextDouble() * 1.6);
                    plan.Add(fit with
                    {
                        RollDeg = fit.RollDeg + (random.NextDouble() * 2.0 - 1.0) * 75.0,
                        FlipX = random.NextDouble() < 0.15,
                        FlipY = random.NextDouble() < 0.05,
                        // Oversized logos must still reach the hull through their own box.
                        Depth = Math.Max(fit.Depth, Math.Min(Math.Max(fit.Width, fit.Height) * 0.5, vessel.Radius * 1.5)),
                    });
                }
                break;
            }
        }
        return plan;
    }

    /// <summary>
    /// A logo outside <paramref name="recent"/> (all of them when every logo is recent), choosing at random among
    /// the best-fitting shape (see <see cref="BestFit"/>).
    /// </summary>
    public static int PickFresh(IReadOnlyList<LogoInfo> logos, IReadOnlyCollection<int>? recent, Random random)
    {
        var candidates = new List<int>();
        for (var i = 0; i < logos.Count; i++)
            if (recent == null || !recent.Contains(i))
                candidates.Add(i);
        if (candidates.Count == 0)
            for (var i = 0; i < logos.Count; i++)
                candidates.Add(i);
        var best = candidates.Max(i => FitScore(logos[i]));
        var top = candidates.Where(i => FitScore(logos[i]) == best).ToList();
        return top[random.Next(top.Count)];
    }

    /// <summary>Every logo index once, shuffled, those outside <paramref name="recent"/> first.</summary>
    public static int[] FreshFirst(int count, IReadOnlyCollection<int>? recent, Random random)
    {
        var all = Enumerable.Range(0, count).ToArray();
        random.Shuffle(all);
        return all.Where(i => recent == null || !recent.Contains(i))
            .Concat(all.Where(i => recent != null && recent.Contains(i)))
            .ToArray();
    }

    /// <summary>
    /// The logo that fills a long vessel best: horizontal and vertical logos lie along the long axis, so
    /// on a slender vessel they beat a square one.
    /// </summary>
    public static int BestFit(IReadOnlyList<LogoInfo> logos)
    {
        var best = 0;
        var bestScore = double.NegativeInfinity;
        for (var i = 0; i < logos.Count; i++)
        {
            var score = FitScore(logos[i]);
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// Sizes logo <paramref name="index"/> for the hull: as big as fits (a share of the length along the
    /// axis, a share of the circumference across it) times <paramref name="scale"/>, oriented by its shape.
    /// </summary>
    public static PlannedLogo Place(VesselShape vessel, IReadOnlyList<LogoInfo> logos, int index,
        double axialFraction, double azimuthDeg, double scale)
    {
        var logo = logos[index];
        var aspect = logo.Aspect > 0 && double.IsFinite(logo.Aspect) ? logo.Aspect : 1.0;
        var maxAlong = vessel.Length * 0.35;
        var maxAcross = vessel.Radius * MaxAcrossPerRadius;
        double width, height, roll;
        var upright = false;
        switch (logo.Orientation)
        {
            case LogoOrientation.Horizontal:
            {
                // Width along the axis, height across it, image turned a quarter.
                width = Math.Min(maxAlong, maxAcross * aspect);
                height = width / aspect;
                roll = 90.0;
                break;
            }
            case LogoOrientation.Vertical:
            {
                // Height along the axis, standing up.
                height = Math.Min(maxAlong, maxAcross / aspect);
                width = height * aspect;
                roll = 0.0;
                break;
            }
            default:
            {
                var side = Math.Min(maxAlong, maxAcross);
                width = aspect >= 1 ? side : side * aspect;
                height = aspect >= 1 ? side / aspect : side;
                roll = 0.0;
                upright = true;
                break;
            }
        }

        width *= scale;
        height *= scale;
        // Deep enough to wrap a curved hull, never deep enough to reach through to the far side.
        var depth = Math.Clamp(0.5 * Math.Max(width, height), 0.3, Math.Max(0.3, vessel.Radius * 1.5));
        // Keep a logo's centre far enough from the ends that its bulk lands on the hull.
        var along = logo.Orientation == LogoOrientation.Horizontal ? width : height;
        var margin = Math.Min(0.45, 0.5 * along / vessel.Length);
        var axial = Math.Clamp(axialFraction, -0.5 + margin, 0.5 - margin);
        return new PlannedLogo(index, axial, Normalize(azimuthDeg), width, height, depth, roll, upright);
    }

    private static double FitScore(LogoInfo logo) => logo.Orientation switch
    {
        LogoOrientation.Horizontal => 2.0,
        LogoOrientation.Vertical => 1.5,
        _ => 1.0,
    };

    private static double Normalize(double degrees)
    {
        var d = degrees % 360.0;
        return d < 0 ? d + 360.0 : d;
    }
}
