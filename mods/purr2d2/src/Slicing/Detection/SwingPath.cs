using Brutal.Numerics;
using Purr2D2.Cutting;

namespace Purr2D2.Slicing.Detection;

/// <summary>Where the blade was at one moment: hilt end and tip.</summary>
internal readonly record struct BladePose(double Time, double3 Base, double3 Tip)
{
    internal bool Finite => double.IsFinite(Time) && double.IsFinite(Base.LengthSquared()) && double.IsFinite(Tip.LengthSquared());
    internal double3 At(double along) => Base + (Tip - Base) * along;
    internal static double Travel(in BladePose a, in BladePose b) => Math.Max((a.Base - b.Base).Length(), (a.Tip - b.Tip).Length());

    /// <summary>The hilt moves straight and the blade turns: the tip follows its arc instead of the chord.</summary>
    internal static BladePose Between(in BladePose a, in BladePose b, double t)
    {
        double3 from = a.Tip - a.Base, to = b.Tip - b.Base;
        double lengthA = from.Length(), lengthB = to.Length(), length = lengthA + (lengthB - lengthA) * t, angle = Angle(a, b);
        var blade = angle is > 1e-6 and < 3.1
            ? (from / lengthA * Math.Sin((1 - t) * angle) + to / lengthB * Math.Sin(t * angle)) / Math.Sin(angle) * length
            : from + (to - from) * t;
        var hilt = a.Base + (b.Base - a.Base) * t;
        return new(a.Time + (b.Time - a.Time) * t, hilt, hilt + blade);
    }
    internal static double Angle(in BladePose a, in BladePose b)
    {
        double3 from = a.Tip - a.Base, to = b.Tip - b.Base;
        double product = from.Length() * to.Length();
        return product > 1e-12 ? Math.Acos(Math.Clamp(double3.Dot(from, to) / product, -1, 1)) : 0;
    }
    /// <summary>How many flat strips stand in for the surface the blade sweeps from a to b.</summary>
    internal static int Strips(in BladePose a, in BladePose b) => Math.Clamp((int)Math.Ceiling(Angle(a, b) / .12), 1, 26);
}

/// <summary>
/// The recent path of a cutting blade, divided into strokes. A stroke ends when the blade turns back, has gone round,
/// rests or stops cutting. Each thing is cut once in a stroke, and a stroke counts once it has gone a little way, so
/// neither a swipe that is still passing through the pieces it made nor a trembling hand cuts again, while the next
/// swipe does, however soon it comes.
/// </summary>
internal sealed class SwingPath
{
    internal readonly record struct Step(BladePose From, BladePose To, ulong Stroke);

    internal const double HistorySeconds = 2, MaximumGap = .5, RestSeconds = .12;
    /// <summary>Metres at the tip, for a kitten of normal size.</summary>
    internal const double MinimumStroke = .08, TurnBack = .04;

    private readonly List<Step> _steps = [];
    private readonly List<ulong> _counted = [];
    private BladePose _last, _lastMeasured, _start, _turn;
    private bool _hasLast;
    private double _travel, _against, _lastMotion;
    private double3 _direction, _reference;

    /// <summary>Never repeats, so it also orders strokes.</summary>
    internal ulong Stroke { get; private set; } = 1;
    internal IReadOnlyList<Step> Steps => _steps;
    internal bool Counts(ulong stroke) => _counted.Contains(stroke);

    /// <summary>The blade stopped cutting: what comes next is another stroke and does not join up with this one.</summary>
    internal void Break()
    {
        if (_hasLast) NextStroke();
        _hasLast = false;
    }
    internal void Clear() { Break(); _steps.Clear(); _counted.Clear(); }

    /// <summary>Lets go of movements too long ago to matter for what appears now.</summary>
    internal void Forget(double now)
    {
        int old = 0;
        while (old < _steps.Count && now - _steps[old].To.Time > HistorySeconds) old++;
        _steps.RemoveRange(0, old);
    }

    /// <param name="pose">In the kitten's frame, in which the path is kept.</param>
    /// <param name="measured">The same pose in the frame that says how far and which way the blade moves.</param>
    /// <param name="moving">Whether this movement was meant: a still hand can hold the blade inside something.</param>
    /// <returns>The movement since the pose before, when it can cut.</returns>
    internal Step? Observe(in BladePose pose, in BladePose measured, bool moving, double scale)
    {
        if (!pose.Finite || !measured.Finite) { Break(); return null; }
        if (_hasLast && (pose.Time <= _last.Time || pose.Time - _last.Time > MaximumGap)) Break();
        if (!_hasLast)
        {
            _last = pose; _lastMeasured = measured; _hasLast = true; _lastMotion = pose.Time;
            return null;
        }
        var previous = _last; var before = _lastMeasured;
        _last = pose; _lastMeasured = measured;
        Forget(pose.Time);
        if (!moving) return null;
        double3 tip = measured.Tip - before.Tip, hilt = measured.Base - before.Base;
        var motion = tip.LengthSquared() >= hilt.LengthSquared() ? tip : hilt;
        double travel = motion.Length(), unit = Math.Max(scale, 1e-3);
        if (travel > 1e-9)
        {
            if (travel > .002 * unit) { if (pose.Time - _lastMotion > RestSeconds + (pose.Time - previous.Time)) NextStroke(); _lastMotion = pose.Time; }
            var heading = motion / travel;
            if (_travel == 0) { _direction = _reference = heading; _start = _turn = before; }
            double forward = double3.Dot(heading, _direction);
            if (_against == 0) _turn = before;
            _against = forward < 0 ? _against - forward * travel : Math.Max(0, _against - forward * travel);
            bool back = _against >= TurnBack * unit;
            if (back || _travel > 4 * TurnBack * unit && double3.Dot(_direction, _reference) < -.86)
            { NextStroke(); _direction = _reference = heading; _start = back ? _turn : before; _turn = _start; }
            else if (forward >= 0)
            {
                // Follows the bend of a swing over about 10 cm.
                var turned = _direction + heading * Math.Min(1, travel / (.1 * unit));
                _direction = turned / Math.Max(turned.Length(), 1e-12);
            }
            _travel += travel;
            // How far it got, not how long its way was: trembling on the spot also makes a long way.
            if (BladePose.Travel(_start, measured) >= MinimumStroke * unit && !Counts(Stroke))
            { _counted.Add(Stroke); if (_counted.Count > 64) _counted.RemoveAt(0); }
        }
        var step = new Step(previous, pose, Stroke);
        _steps.Add(step);
        return step;
    }

    /// <summary>Where a step's blade came from in its stroke: at least this far back, oldest first, the step's own start last.</summary>
    internal List<BladePose> Before(in Step step, double distance)
    {
        List<BladePose> way = [step.From];
        for (int i = _steps.Count - 1; i >= 0 && BladePose.Travel(way[^1], step.From) < distance; i--)
            if (_steps[i].Stroke == step.Stroke && _steps[i].To.Time <= step.From.Time) way.Add(_steps[i].From);
        way.Reverse();
        return way;
    }

    private void NextStroke()
    {
        Stroke++; _travel = _against = 0;
    }
}
