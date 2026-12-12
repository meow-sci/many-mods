using Brutal.Numerics;
using KSA;
using Purr2D2.Force;

namespace Purr2D2.Slicing.Detection;

/// <summary>
/// Finds the trees and rocks a moving blade goes through, in the frame it does so. They are physics shapes instead of
/// meshes, so the surface the blade swept is covered with rays through them: along the blade, and along the way of
/// points close together on it. Everything on a ray counts, not only the nearest. A thing is reported once in a stroke.
/// </summary>
internal sealed class GroundContactDetector
{
    /// <summary>Where a blade first touched a tree or rock, in that object's own frame.</summary>
    internal sealed record Contact(ClutterForceTarget Target, SwingWay Way, double Time, ulong Stroke)
    {
        internal bool Current(KittenEva owner) => Target.IsValid && Target.IsLocalTo(owner);

        /// <summary>The cut where the object is now: a loose rock may have rolled since.</summary>
        internal bool TryPlace(double scale, out double3 pointCci, out double3 bladeCci, out double3 motionCci)
        {
            pointCci = bladeCci = motionCci = default;
            if (!ClutterForceNative.TryDescribeSlice(Target, out var source) || !ClutterForceNative.TrySliceFrame(source!, out var frame)) return false;
            var (blade, motion) = Way.Cut(Thickness, scale);
            pointCci = frame.PositionCci + Way.Point.Transform(frame.Object2Cci);
            bladeCci = blade.Transform(frame.Object2Cci); motionCci = motion.Transform(frame.Object2Cci);
            return true;
        }
    }
    private readonly record struct Found(ClutterForceTarget Target, BladePose Blade, double Along);

    /// <summary>Metres through an ordinary trunk or rock.</summary>
    internal const double Thickness = .4;
    private const double Spacing = .05;
    private const int MostPaths = 48;

    private readonly List<ClutterForceTargets.AllRayHit> _hits = [];
    private readonly Dictionary<ClutterForceIdentity, ulong> _seen = [];
    private readonly Dictionary<ClutterForceIdentity, Found> _found = [];
    private readonly List<Contact> _followed = [];
    private BladePose _last;
    private PhysicsBubble? _bubble;
    private ulong _frame, _lastFrame;

    internal int Rays { get; private set; }

    internal void Reset() { _seen.Clear(); _followed.Clear(); _bubble = null; }

    /// <param name="pose">In the kitten's frame, as the step; null only keeps the blade's place above the ground up to date.</param>
    internal void Advance(KittenEva owner, SwingPath path, in BladePose pose, SwingPath.Step? step, double scale, List<Contact> output)
    {
        output.Clear(); _found.Clear(); Rays = 0; _frame++;
        if (!ClutterForceTargets.TryAllHitsContext(owner, out var bubble, out _) || bubble == null || bubble.Origin.BubFrame != BubbleFrame.Ccf) { _bubble = null; return; }
        var toCcf = owner.Parent.GetCci2Ccf(bubble.Origin.Time);
        var rotation = owner.GetBody2Cci(); var position = owner.GetPositionCci();
        // The ground's own turning frame: in any other the planet's rotation would look like a very fast swing.
        BladePose Map(BladePose p) => new(p.Time, (position + p.Base.Transform(rotation)).Transform(toCcf), (position + p.Tip.Transform(rotation)).Transform(toCcf));
        var now = Map(pose);
        double time = pose.Time;
        _followed.RemoveAll(contact => time - contact.Time > SwingWay.Patience || !contact.Current(owner));
        if (step is { } moved)
        {
            var toCci = toCcf.Inverse();
            foreach (var contact in _followed)
                if (contact.Stroke == moved.Stroke && Placing(contact.Target, toCci) is { } place) contact.Way.Add(place(now));
            var from = Map(moved.From);
            if (ReferenceEquals(bubble, _bubble) && _lastFrame == _frame - 1 && BladePose.Travel(_last, from) < .5 * Math.Max(scale, 1)) from = _last with { Time = moved.From.Time };
            Cover(bubble, from, now, scale);
            if (_found.Count != 0)
            {
                var start = Map(moved.From); double3 hilt = from.Base - start.Base, tip = from.Tip - start.Tip;
                var before = path.Before(moved, SwingWay.Before * scale);
                for (int i = 0; i < before.Count; i++)
                {
                    double pictures = (moved.To.Time - before[i].Time) / (moved.To.Time - moved.From.Time);
                    var earlier = Map(before[i]); before[i] = new(earlier.Time, earlier.Base + hilt * pictures, earlier.Tip + tip * pictures);
                }
                foreach (var (key, found) in _found)
                {
                    if (Placing(found.Target, toCci) is not { } place) continue;
                    if (_seen.Count > 512) _seen.Clear();
                    _seen[key] = moved.Stroke;
                    var way = new SwingWay(before.Select(place), place(found.Blade), found.Along);
                    way.Add(place(now));
                    output.Add(new(found.Target, way, found.Blade.Time, moved.Stroke));
                }
                _followed.AddRange(output);
                output.Sort(static (a, b) => a.Time.CompareTo(b.Time));
            }
        }
        _last = now; _lastFrame = _frame; _bubble = bubble;

        void Cover(PhysicsBubble bubble, BladePose from, BladePose to, double scale)
        {
            int strips = BladePose.Strips(from, to);
            double length = Math.Max((from.Tip - from.Base).Length(), (to.Tip - to.Base).Length());
            int paths = (int)Math.Clamp(Math.Ceiling(length / (Spacing * Math.Max(scale, 1))), 4, MostPaths);
            var a = from;
            for (int s = 0; s <= strips; s++)
            {
                var b = s == strips ? to : BladePose.Between(from, to, s / (double)strips);
                Cast(b.Base, b.Tip, t => (b, t));
                if (s > 0)
                    for (int p = 0; p <= paths; p++)
                    {
                        double along = p / (double)paths;
                        Cast(a.At(along), b.At(along), t => (BladePose.Between(a, b, t), along));
                    }
                a = b;
            }

            void Cast(double3 start, double3 end, Func<double, (BladePose Blade, double Along)> at)
            {
                double distance = (end - start).Length();
                if (distance < .001) return;
                Rays++;
                if (!ClutterForceTargets.CastAllHits(bubble, start, end, _hits, null, out _, out _)) return;
                foreach (var hit in _hits)
                {
                    if (!ClutterForceTargets.TryAllHitsIdentity(bubble, hit.Collidable, out var key)
                        || _seen.TryGetValue(key, out ulong stroke) && stroke >= moved.Stroke) continue;
                    // A ray that starts inside reports its start, which is as good a place for the cut to go through.
                    var (blade, along) = at(Math.Clamp(hit.Distance / distance, 0, 1));
                    bool known = _found.TryGetValue(key, out var old);
                    if (known && (old.Blade.Time, old.Along).CompareTo((blade.Time, along)) <= 0) continue;
                    var target = old.Target;
                    if (!known && (!ClutterForceTargets.TryAllHitsTarget(bubble, owner.System, hit.Collidable, out target!) || target == null)) continue;
                    _found[key] = new(target, blade, along);
                }
            }
        }
    }

    /// <summary>From the ground's frame to that of the object.</summary>
    private static Func<BladePose, BladePose>? Placing(ClutterForceTarget target, doubleQuat toCci)
    {
        if (!ClutterForceNative.TryDescribeSlice(target, out var source) || !ClutterForceNative.TrySliceFrame(source!, out var frame)) return null;
        var inverse = frame.Object2Cci.Inverse();
        double3 Place(double3 p) => (p.Transform(toCci) - frame.PositionCci).Transform(inverse);
        return pose => new(pose.Time, Place(pose.Base), Place(pose.Tip));
    }
}
