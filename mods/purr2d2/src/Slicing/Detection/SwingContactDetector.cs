using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using Purr2D2.Cutting;

namespace Purr2D2.Slicing.Detection;

/// <summary>
/// Finds the vessel parts a moving blade goes through, in the frame it does so: every mesh near the blade is tested
/// against the exact surface the blade swept since the frame before. A part is reported once in a stroke. A fragment
/// that appears while strokes are still going on is also tested against the strokes after the one that made it, so a
/// swipe made while the last cut was being prepared is not lost.
/// </summary>
internal sealed class SwingContactDetector(SliceStrokeProvenance<Part> made)
{
    /// <summary>Where a blade first touched a part, in the frame of the (sub)part whose mesh it touched.</summary>
    internal sealed record Contact(Part Part, MeshReference Mesh, double3[][] Primitives, double3 PointLocal, double3 NormalLocal, SwingWay WayLocal, double Time, ulong Stroke)
    {
        /// <summary>The same surface is still there to be cut, whatever vessel it belongs to by now.</summary>
        internal bool Current => !Part.StructuralPart.IsAttachedInternal && Part.StructuralPart.Tree?.OwningVehicle is { IsDisposed: false, IsEditedVehicle: false }
            && ReferenceEquals(Mesh.PositionsCompare, Primitives) && Owns(Part, Mesh);

        /// <summary>The blade's way in the coordinates of the part's vessel, and metres through the part on that way.</summary>
        internal (SwingWay Way, double Through) Follow()
        {
            var way = WayLocal.In(Part.MatrixAsmb2VehicleAsmb);
            return (way, Through(Part.StructuralPart, way.Point, way.Heading));
        }
    }

    private sealed class Track { internal BladePose Blade; internal ulong Frame; }
    private sealed class Seen { internal ulong Stroke; internal bool CaughtUp; }

    private readonly Dictionary<Vehicle, Track> _tracks = [];
    private ConditionalWeakTable<Part, Seen> _seen = [];
    private readonly List<Vehicle> _gone = [];
    // Touched a moment ago: their cuts still follow the blade.
    private readonly List<Contact> _followed = [];
    private ulong _frame;

    internal int Vessels { get; private set; }
    internal int Meshes { get; private set; }
    internal int MeshesTested { get; private set; }

    internal void Reset() { _tracks.Clear(); _seen = []; _followed.Clear(); }

    /// <summary>Gets the meshes around a lit blade ready for it.</summary>
    internal static void Prepare(KittenEva owner, Camera camera, double reach)
    {
        if (Universe.CurrentSystem is not { } system) return;
        var origin = camera.GetPositionEgo(owner);
        foreach (var item in system.All.AsSpan())
        {
            if (item is not Vehicle vehicle || !Near(vehicle, owner, camera, origin, reach)) continue;
            foreach (var full in vehicle.Parts.Parts)
            {
                if (full.IsAttachedInternal) continue;
                Each(full, static mesh => TriangleTree.Prepare(mesh.PositionsCompare!));
                foreach (var sub in full.SubParts) Each(sub, static mesh => TriangleTree.Prepare(mesh.PositionsCompare!));
            }
        }
    }

    private static bool Near(Vehicle vehicle, KittenEva owner, Camera camera, double3 center, double reach) =>
        vehicle is not KittenEva && !vehicle.IsDisposed && !vehicle.IsEditedVehicle && ReferenceEquals(vehicle.Parent, owner.Parent)
        && (camera.GetPositionEgo(vehicle) - center).Length() <= vehicle.BoundingSphereRadiusBody + reach;

    /// <summary>The meshes a part is drawn with, or those of its view when it is not drawn itself.</summary>
    private static void Each(Part part, Action<MeshReference> visit)
    {
        var modules = part.Modules;
        bool drawn = false;
        foreach (var model in modules.Get<PartModelModule>()) { drawn = true; Visit(model.PartModel.Template.Mesh?.Value); }
        foreach (var model in modules.Get<PartModelDynamicModule>()) { drawn = true; Visit(model.PartModelDynamic.Template.Mesh?.Value); }
        foreach (var model in modules.Get<PartModelGlassModule>()) { drawn = true; Visit(model.PartModelGlass.Template.Mesh?.Value); }
        if (!drawn) foreach (var model in modules.Get<MeshViewModule>()) Visit(model.MeshView);
        void Visit(MeshReference? mesh) { if (mesh?.PositionsCompare != null) visit(mesh); }
    }

    /// <param name="step">The blade's movement in the kitten's frame; null when it made none that cuts: then only new
    /// fragments are looked at, for the strokes made before they appeared.</param>
    internal void Advance(KittenEva owner, Camera camera, SwingPath path, in BladePose pose, SwingPath.Step? step, double scale, List<Contact> output)
    {
        output.Clear();
        Vessels = Meshes = MeshesTested = 0;
        _frame++;
        double time = pose.Time;
        _followed.RemoveAll(contact => time - contact.Time > SwingWay.Patience || !contact.Current);
        if (Universe.CurrentSystem is not { } system) { Reset(); return; }
        var origin = camera.GetPositionEgo(owner); var rotation = owner.Body2Ego;
        double3 Ego(double3 p) => p.Transform(rotation) + origin;
        double length = (pose.Tip - pose.Base).Length();
        var middle = Ego(pose.At(.5));
        foreach (var item in system.All.AsSpan())
        {
            if (item is not Vehicle vehicle || !Near(vehicle, owner, camera, middle, length * 2 + 2 * scale)
                || !double4x4.Invert(vehicle.GetMatrixAsmb2Ego(camera), out var inverse)) continue;
            Follow(vehicle, pose, inverse);
        }
        foreach (var (vehicle, track) in _tracks) if (track.Frame != _frame) _gone.Add(vehicle);
        foreach (var vehicle in _gone) _tracks.Remove(vehicle);
        _gone.Clear();
        _followed.AddRange(output);
        output.Sort(static (a, b) => a.Time.CompareTo(b.Time));

        // Apart, so that only vessels at hand allocate what it captures.
        void Follow(Vehicle vehicle, BladePose pose, double4x4 inverse)
        {
            BladePose Map(BladePose p) => new(p.Time, Ego(p.Base).Transform(inverse), Ego(p.Tip).Transform(inverse));
            Vessels++;
            var now = Map(pose);
            if (!_tracks.TryGetValue(vehicle, out var track)) _tracks.Add(vehicle, track = new());
            if (step is not { } moved) CatchUp(vehicle, path, null, Map, scale, output);
            else
            {
                // The vessel's own frame of a frame ago also has the walking of the kitten and the drift of the vessel
                // in it. A vessel that is new, or whose frame was moved by a separation, has only the kitten's.
                var previous = Map(moved.From);
                if (track.Frame == _frame - 1 && BladePose.Travel(track.Blade, previous) < .5 * Math.Max(scale, 1)) previous = track.Blade with { Time = moved.From.Time };
                foreach (var contact in _followed)
                    if (contact.Stroke == moved.Stroke && ReferenceEquals(contact.Part.StructuralPart.Tree!.OwningVehicle, vehicle)
                        && double4x4.Invert(contact.Part.MatrixAsmb2VehicleAsmb, out var local)) contact.WayLocal.Add(SwingContactDetector.Map(now, local));
                Test(vehicle, path, moved, previous, now, Map, scale, output);
            }
            track.Blade = now; track.Frame = _frame;
        }
    }

    private void Test(Vehicle vehicle, SwingPath path, SwingPath.Step step, BladePose from, BladePose to,
        Func<BladePose, BladePose> map, double scale, List<Contact> output)
    {
        // What else moved between the last two pictures is taken to have moved the same way before.
        var start = map(step.From); double3 hilt = from.Base - start.Base, tip = from.Tip - start.Tip;
        var before = path.Before(step, SwingWay.Before * scale);
        for (int i = 0; i < before.Count; i++)
        {
            double pictures = (step.To.Time - before[i].Time) / (step.To.Time - step.From.Time);
            var pose = map(before[i]); before[i] = new(pose.Time, pose.Base + hilt * pictures, pose.Tip + tip * pictures);
        }
        CatchUp(vehicle, path, step, map, scale, output);
        foreach (var full in vehicle.Parts.Parts)
            if (!full.IsAttachedInternal && step.Stroke > (made.MadeIn(full.StructuralPart) ?? 0))
                Touch(full, _seen.GetValue(full.StructuralPart, static _ => new()), step.Stroke, from, to, before, [to], output);
    }

    // A fragment appears some frames after the stroke that made it, when the next ones may be over and SWING let go.
    private void CatchUp(Vehicle vehicle, SwingPath path, SwingPath.Step? current, Func<BladePose, BladePose> map, double scale, List<Contact> output)
    {
        foreach (var full in vehicle.Parts.Parts)
        {
            if (full.IsAttachedInternal || made.MadeIn(full.StructuralPart) is not { } origin) continue;
            var seen = _seen.GetValue(full.StructuralPart, static _ => new());
            if (seen.CaughtUp) continue;
            seen.CaughtUp = true;
            foreach (var old in path.Steps)
                if (old.Stroke > origin && old.Stroke > seen.Stroke && (current == null || old.To.Time < current.Value.To.Time))
                    Touch(full, seen, old.Stroke, map(old.From), map(old.To), path.Before(old, SwingWay.Before * scale).Select(map),
                        path.Steps.Where(s => s.Stroke == old.Stroke && s.To.Time >= old.To.Time).Select(s => map(s.To)), output);
        }
    }

    private void Touch(Part full, Seen seen, ulong stroke, BladePose from, BladePose to,
        IEnumerable<BladePose> before, IEnumerable<BladePose> after, List<Contact> output)
    {
        if (seen.Stroke >= stroke) return;
        Contact? first = null;
        var poses = new BladePose[BladePose.Strips(from, to) + 1];
        double3 low = double3.One * double.PositiveInfinity, high = -low;
        for (int i = 0; i < poses.Length; i++)
        {
            poses[i] = i == 0 ? from : i == poses.Length - 1 ? to : BladePose.Between(from, to, i / (poses.Length - 1.0));
            low = double3.Min(low, double3.Min(poses[i].Base, poses[i].Tip)); high = double3.Max(high, double3.Max(poses[i].Base, poses[i].Tip));
        }
        var center = (low + high) * .5; double radius = (high - low).Length() * .5;
        Look(full);
        foreach (var sub in full.SubParts) Look(sub);
        if (first == null) return;
        seen.Stroke = stroke;
        output.Add(first);

        void Look(Part part)
        {
            Each(part, mesh =>
            {
                var primitives = mesh.PositionsCompare!;
                Meshes++;
                var tree = TriangleTree.For(primitives);
                if (tree.Triangles == 0) return;
                var matrix = part.MatrixAsmb2VehicleAsmb;
                var box = (tree.Min + tree.Max) * .5; var half = (tree.Max - tree.Min) * .5;
                double stretch = Math.Sqrt(double3.TransformNormal(double3.UnitX, matrix).LengthSquared()
                    + double3.TransformNormal(double3.UnitY, matrix).LengthSquared() + double3.TransformNormal(double3.UnitZ, matrix).LengthSquared());
                if ((Game(box).Transform(matrix) - center).Length() > half.Length * stretch + radius + .01 || !double4x4.Invert(matrix, out var inverse)) return;
                MeshesTested++;
                Span<BladePose> local = stackalloc BladePose[poses.Length];
                for (int i = 0; i < local.Length; i++) local[i] = Map(poses[i], inverse);
                Span<BladeSweep> strips = stackalloc BladeSweep[local.Length - 1];
                double tolerance = BladeSweep.ApproximationMeters / Math.Max(stretch, 1e-12);
                for (int i = 0; i < strips.Length; i++) strips[i] = new(Point(local[i].Base), Point(local[i].Tip), Point(local[i + 1].Base), Point(local[i + 1].Tip), tolerance);
                if (tree.FirstHit(strips) is not { } hit) return;
                double at = (hit.Strip + hit.Time) / strips.Length, time = from.Time + (to.Time - from.Time) * at;
                if (first != null && time >= first.Time) return;
                var blade = BladePose.Between(local[hit.Strip], local[hit.Strip + 1], hit.Time);
                var way = new SwingWay(before.Select(p => Map(p, inverse)), blade with { Time = time }, hit.Along);
                foreach (var pose in after) way.Add(Map(pose, inverse));
                first = new(part, mesh, primitives, Game(hit.Point), Game(hit.Normal), way, time, stroke);
            });
        }
    }

    // Through the box around the part's meshes.
    private static double Through(Part structural, double3 point, double3 direction)
    {
        var (low, high) = Box(structural);
        double distance = double.PositiveInfinity, length = direction.Length();
        if (!(length > 1e-9) || !(high.X >= low.X)) return 0;
        direction /= length;
        for (int axis = 0; axis < 3; axis++)
            if (Math.Abs(direction[axis]) > 1e-9) distance = Math.Min(distance, ((direction[axis] > 0 ? high : low)[axis] - point[axis]) / direction[axis]);
        return double.IsFinite(distance) ? Math.Max(0, distance) : 0;
    }

    /// <summary>Around the part's meshes, in the coordinates of its vessel.</summary>
    internal static (double3 Low, double3 High) Box(Part structural)
    {
        double3 low = double3.One * double.PositiveInfinity, high = -low;
        Add(structural);
        foreach (var sub in structural.SubParts) Add(sub);
        return (low, high);

        void Add(Part part) => Each(part, mesh =>
        {
            var tree = TriangleTree.For(mesh.PositionsCompare!);
            if (tree.Triangles == 0) return;
            for (int i = 0; i < 8; i++)
            {
                var corner = new double3((i & 1) == 0 ? tree.Min.X : tree.Max.X, (i & 2) == 0 ? tree.Min.Y : tree.Max.Y, (i & 4) == 0 ? tree.Min.Z : tree.Max.Z).Transform(part.MatrixAsmb2VehicleAsmb);
                low = double3.Min(low, corner); high = double3.Max(high, corner);
            }
        });
    }

    private static bool Owns(Part part, MeshReference mesh)
    {
        bool owns = false;
        Each(part, own => owns |= ReferenceEquals(own, mesh));
        return owns;
    }

    private static BladePose Map(in BladePose p, double4x4 matrix) => new(p.Time, p.Base.Transform(matrix), p.Tip.Transform(matrix));
    private static CutPoint Point(double3 v) => new(v.X, v.Y, v.Z);
    private static double3 Game(CutPoint v) => new(v.X, v.Y, v.Z);
}
