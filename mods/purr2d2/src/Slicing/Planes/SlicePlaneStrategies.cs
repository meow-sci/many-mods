using Purr2D2.Cutting;

namespace Purr2D2.Slicing.Planes;

// Values are captured in the same source-metre coordinates as the copied geometry.
internal readonly record struct SliceRibbonMotion(CutPoint Base0, CutPoint Tip0, CutPoint Base1, CutPoint Tip1,
    double HitTime01, double AlongBlade01)
{
    internal CutPoint Evaluate(double t, double s) =>
        (Base0 * (1 - s) + Tip0 * s) * (1 - t) + (Base1 * (1 - s) + Tip1 * s) * t;
    internal bool Valid => Base0.Finite && Tip0.Finite && Base1.Finite && Tip1.Finite
        && double.IsFinite(HitTime01) && HitTime01 is >= 0 and <= 1
        && double.IsFinite(AlongBlade01) && AlongBlade01 is >= 0 and <= 1;
    internal SliceSweepSamples ToSamples() => new(
        Evaluate(0, 0), Evaluate(0, AlongBlade01), Evaluate(0, 1),
        Evaluate(HitTime01, 0), Evaluate(HitTime01, AlongBlade01), Evaluate(HitTime01, 1),
        Evaluate(1, 0), Evaluate(1, AlongBlade01), Evaluate(1, 1));
}

/// <summary>Where the blade met the target, how it was pointing and which way it was moving.</summary>
internal sealed record SlicePlaneRequest(string StrategyId, string Trigger, string TargetKind,
    CutPoint Anchor, CutPoint BladeAtHit, CutPoint MotionAtHit, SliceRibbonMotion? Ribbon = null,
    SliceSweepSamples? Samples = null);

/// <summary>
/// The one plane of a cut. It always goes through the point that was hit. The blade plane contains the blade and its
/// direction of movement at that moment; the sweep fit is the plane through the hit that is closest to the whole
/// recorded stroke. There is always an answer: a blade that does not move still cuts along itself.
/// </summary>
internal static class SlicePlaneStrategies
{
    internal const string Blade = "blade", SweepFit = "sweep-fit";

    internal static SlicePlane Select(SlicePlaneRequest request)
    {
        if (!request.Anchor.Finite) throw new InvalidDataException("The cut has no position.");
        var blade = Unit(request.BladeAtHit) ?? Unit(request.MotionAtHit) ?? new CutPoint(0, 1, 0);
        var plane = Unit(request.MotionAtHit) is { } motion && CutPoint.Cross(blade, motion) is var cross && cross.Length > 1e-4
            ? cross / cross.Length : (CutPoint?)null;
        var normal = (request.StrategyId == SweepFit ? Fit(request, blade, plane) : null) ?? plane ?? Perpendicular(blade);
        return new(normal, CutPoint.Dot(normal, request.Anchor));
    }

    /// <summary>Least squares over the recorded stroke, keeping the blade in the plane.</summary>
    private static CutPoint? Fit(SlicePlaneRequest request, CutPoint blade, CutPoint? plane)
    {
        SliceSweepSamples samples;
        if (request.Samples is { Valid: true } supplied) samples = supplied;
        else if (request.Ribbon is { Valid: true } ribbon) samples = ribbon.ToSamples();
        else return null;
        SliceSection.Basis(blade, out var u, out var v);
        double a = 0, b = 0, c = 0;
        for (int i = 0; i < 9; i++)
        {
            var q = samples.At(i) - request.Anchor; double x = CutPoint.Dot(q, u), y = CutPoint.Dot(q, v);
            a += x * x; b += x * y; c += y * y;
        }
        double trace = a + c, gap = Math.Sqrt((a - c) * (a - c) + 4 * b * b);
        if (!(trace > 1e-12) || !(gap > 1e-8 * trace) || !double.IsFinite(gap)) return null;
        double lambda = Math.Max(0, (trace - gap) * .5);
        // Pick the longer of two equivalent eigenvector forms to avoid cancellation.
        var first = u * b + v * (lambda - a); var second = u * (lambda - c) + v * b;
        if (Unit(first.Length >= second.Length ? first : second) is not { } normal) return null;
        double sign = plane is { } p ? CutPoint.Dot(normal, p)
            : Math.Abs(normal.X) > 1e-12 ? normal.X : Math.Abs(normal.Y) > 1e-12 ? normal.Y : normal.Z;
        return sign < 0 ? normal * -1 : normal;
    }

    private static CutPoint Perpendicular(CutPoint blade) { SliceSection.Basis(blade, out var u, out _); return u; }

    private static CutPoint? Unit(CutPoint value)
    {
        double length = value.Length;
        return value.Finite && double.IsFinite(length) && length > 1e-12 ? value / length : null;
    }
}
