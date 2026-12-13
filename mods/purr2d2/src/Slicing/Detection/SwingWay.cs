using Brutal.Numerics;
using KSA;

namespace Purr2D2.Slicing.Detection;

/// <summary>
/// The blade's way into one touched thing, in that thing's own frame, and the cut that follows from it. At the moment of
/// the touch a swing has mostly yet to happen, and swings bend, so the cut waits until the blade has gone a little
/// further (a few hundredths of a second) and then lies as the blade will when it is half through, if it goes on
/// bending as it did. See docs/research-slicing.md for the measurements behind the numbers.
/// </summary>
/// <param name="poses">The stroke up to the touch, oldest first; the last one is the picture before it.</param>
/// <param name="along">Which point of the blade touched, from 0 at the hilt to 1 at the tip.</param>
internal sealed class SwingWay(IEnumerable<BladePose> poses, BladePose touch, double along)
{
    /// <summary>Metres and seconds, for a kitten of normal size: how much of the swing before the touch counts, and how
    /// far or how long to watch it afterwards.</summary>
    internal const double Before = .05, After = .2, Patience = .05;
    // How far ahead the bend is continued, how much of it is trusted, and its limits.
    private const double Farthest = .8, Trust = .7, MostTimes = 3, MostTurn = .35;

    private readonly List<BladePose> _poses = [.. poses];
    private int _before = -1;

    internal BladePose Touch { get; } = touch;
    internal double Along { get; } = along;
    internal double3 Point => Touch.At(Along);

    /// <summary>The blade's place in the next picture; the first call is the picture that holds the touch.</summary>
    internal void Add(in BladePose pose)
    {
        if (_before < 0) _before = _poses.Count;
        if (_poses.Count == 0 || pose.Time > _poses[^1].Time) _poses.Add(pose);
    }

    /// <summary>The same way seen from another frame.</summary>
    internal SwingWay In(double4x4 matrix)
    {
        BladePose Map(BladePose p) => new(p.Time, p.Base.Transform(matrix), p.Tip.Transform(matrix));
        return new(_poses.Select(Map), Map(Touch), Along) { _before = _before };
    }

    /// <summary>Which way the touching point of the blade goes.</summary>
    internal double3 Heading => _poses.Count == 0 ? default : _poses[^1].At(Along) - _poses[Start(1)].At(Along);

    /// <param name="through">Metres through the thing along <see cref="Heading"/>: less is watched of a small one.</param>
    internal bool Enough(double now, double through, double scale) => now - Touch.Time >= Patience || _poses.Count == 0
        || BladePose.Travel(Touch, _poses[^1]) >= Math.Min(After * scale, Math.Max(through * .5, .04 * scale));

    /// <summary>How the blade lies and goes in the cut; the cut contains both.</summary>
    internal (double3 Blade, double3 Motion) Cut(double through, double scale)
    {
        var blade = Touch.Tip - Touch.Base;
        if (_poses.Count == 0) return (blade, default);
        int start = Start(scale);
        BladePose from = _poses[start], to = _poses[^1];
        var motion = to.At(Along) - from.At(Along);
        var mean = Unit(from.Tip - from.Base) + Unit(to.Tip - to.Base);
        if (motion.Length() < .01 * scale || mean.LengthSquared() < 1e-6) return (blade, motion);
        // The bend is the difference between the first and the second half of what was seen.
        double whole = 0, gone = 0;
        for (int i = start + 1; i < _poses.Count; i++) whole += BladePose.Travel(_poses[i - 1], _poses[i]);
        var middle = from;
        for (int i = start + 1; i < _poses.Count; i++)
        {
            double next = BladePose.Travel(_poses[i - 1], _poses[i]);
            if (gone + next >= whole * .5) { middle = BladePose.Between(_poses[i - 1], _poses[i], next > 1e-12 ? (whole * .5 - gone) / next : 0); break; }
            gone += next;
        }
        double3 first = Normal(from, middle), second = Normal(middle, to), normal = Normal(from, to);
        if (double3.Dot(first, second) < .7 || normal == default) return (mean, motion);
        double half = motion.Length() * .5, passed = (Point - from.At(Along)).Length();
        double ahead = Math.Min(through, Farthest * scale) * .5 - (half - passed);
        var turn = (second - first) * Math.Clamp(Trust * ahead / Math.Max(half, .01 * scale), -1, MostTimes);
        if (turn.Length() is var size && size > MostTurn) turn *= MostTurn / size;
        normal = Unit(normal + turn);
        var way = double3.Cross(normal, mean);
        if (double3.Dot(way, motion) < 0) way = -way;
        return (double3.Cross(way, normal), way);
    }

    private int Start(double scale)
    {
        int start = Math.Clamp(_before - 1, 0, _poses.Count - 1);
        while (start > 0 && BladePose.Travel(_poses[start], Touch) < Before * scale) start--;
        return start;
    }

    private double3 Normal(in BladePose a, in BladePose b) =>
        Unit(double3.Cross(Unit(a.Tip - a.Base) + Unit(b.Tip - b.Base), b.At(Along) - a.At(Along)));
    private static double3 Unit(double3 v) => v.Length() is var length && length > 1e-12 ? v / length : default;
}
