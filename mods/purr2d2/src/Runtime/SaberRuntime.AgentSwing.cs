using System.Text.Json.Nodes;
using Brutal.GlfwApi;
using Brutal.Numerics;
using KSA;
using Purr2D2.Cutting;
using Purr2D2.Force;
using Purr2D2.Slicing.Detection;

namespace Purr2D2.Runtime;

// A scripted SWING drag for the harness (purr2d2.swing, purr2d2.swings). It presses, moves and releases through the
// overlay's own handlers at the point of the frame where mouse events arrive. While it runs it records the blade and
// the vessels around it, and afterwards works out without any budget which movements went through a mesh, so that a
// run can tell a swing that found nothing from one that was missed.
internal sealed partial class SaberRuntime
{
    private sealed class AgentSwingRun
    {
        internal required (double Time, float2 Offset)[] Path;
        internal required double MouseInterval;
        internal required float2 Center;
        internal required float Radius;
        internal double Time, Tail;
        internal bool Pressed, Released;
        internal string? Error;
        internal readonly List<SwingFrame> Frames = [];
        internal readonly List<SwingView> Views = [];
        // Hilt and tip in the kitten's frame, for the frames that had a pose.
        internal readonly Dictionary<int, BladePose> Blades = [];
        internal readonly List<SwingCut> Cuts = [];
        internal readonly JsonArray Events = [];
        // Trees and rocks are asked of the game's physics frame by frame, with far more rays than the detector uses.
        internal readonly Dictionary<int, string> Ground = [];
        internal (double3 Base, double3 Tip, PhysicsBubble Bubble, int Frame)? GroundBlade;
        internal long LastTicks;
        internal double SlowestFrame;
        internal long Confirmed, Admitted, Declined;
        internal string Status = "";
        // Strokes that went far enough to cut, and those that were seen to touch something.
        internal readonly HashSet<ulong> Counted = [], Seen = [];
        internal bool Summed;
        internal bool Done => Error != null || Released && Tail <= 0;
        internal float2 At(double time)
        {
            if (MouseInterval > 0) time = Math.Floor(time / MouseInterval) * MouseInterval;
            int i = 0;
            while (i < Path.Length - 1 && Path[i + 1].Time <= time) i++;
            if (i == Path.Length - 1) return Path[i].Offset;
            var (from, to) = (Path[i], Path[i + 1]);
            return from.Offset + (to.Offset - from.Offset) * (float)Math.Clamp((time - from.Time) / Math.Max(to.Time - from.Time, 1e-9), 0, 1);
        }
    }

    private readonly record struct SwingFrame(double Time, double Dt, bool Held, float2 Offset, string State, double DetectMs, int MeshesTested, ulong Stroke, double WallMs, int Cuts);

    // Where a part was cut: the plane and the box around the part, and the way there from the kitten's frame.
    private sealed record SwingCut(string Part, ulong Stroke, double Touched, SlicePlane Plane, (double3 Low, double3 High) Box, double4x4 FromKitten);

    // One vessel with the parts it had; a cut that changes them starts a new view.
    private sealed class SwingView(Vehicle vehicle, Part[] parts)
    {
        internal readonly Vehicle Vehicle = vehicle;
        internal readonly Part[] Parts = parts;
        internal readonly string Id = vehicle.Id;
        internal readonly List<(string Part, double3[][] Mesh, double4x4 Inverse)> Meshes = [];
        internal readonly List<(int Frame, double3 Base, double3 Tip)> Blades = [];
    }

    private sealed class SwingTotals
    {
        internal int Swings, Touched, Seen, Missed, Cuts, Errors;
        internal readonly List<double> Waits = [], Costs = [], Degrees = [], Centimetres = [];
    }

    private AgentSwingRun? _agentSwing;
    private SwingTotals _agentSwingTotals = new();
    private bool AgentSwinging => _agentSwing is { Pressed: true, Released: false };

    internal string? AgentSwing((double Time, float2 Offset)[] path, double mouseInterval, double tail)
    {
        if (_agentSwing is { Done: false }) return "A scripted swing is still running.";
        if (!_overlayLayoutAvailable || !OverlayCanStartSwing) return "The SWING circle is not available.";
        if (_overlayDrag.Held) return "SWING is already held.";
        _agentSwing = new() { Path = path, MouseInterval = mouseInterval, Center = _overlayLayout.SwingCenter,
            Radius = _overlayLayout.SwingTravelRadius, Tail = tail, Confirmed = _confirmedVesselContacts,
            Admitted = _admittedVesselCuts, Declined = _declinedVesselContacts, Status = _sliceStatus };
        return null;
    }

    // Before the settled update, where the window's events of this frame have just arrived.
    private void PumpAgentSwing(double playerDt)
    {
        if (_agentSwing is not { Done: false } run) return;
        if (run.Released) { run.Tail -= playerDt; return; }
        if (!run.Pressed)
        {
            _overlayPointerCapture.Consume((int)GlfwMouseButton.Left, true, true, false, Program.FrameNumber, out _);
            BeginOverlaySwing(run.Center);
            if (!_overlayDrag.Held) { run.Error = "SWING could not be pressed."; _overlayPointerCapture.Consume((int)GlfwMouseButton.Left, false, false, false, Program.FrameNumber); return; }
            run.Pressed = true;
            return;
        }
        if (!_overlayDrag.Held) { run.Error = "SWING was let go by the game: the kitten, saber or overlay became unavailable."; return; }
        run.Time += playerDt;
        if (run.Time <= run.Path[^1].Time) { MoveManualSwing(run.Center + run.At(run.Time) * run.Radius); return; }
        _overlayPointerCapture.Consume((int)GlfwMouseButton.Left, false, false, false, Program.FrameNumber);
        ReleaseManualSwing();
        run.Released = true;
    }

    private string AgentSwingState() => !_freshPoseThisTick ? "no-pose"
        : _cuts.Count != 0 ? "cutting"
        : _swingCutting == SwingCutting.None ? "not-allowed"
        : _pendingContacts.Count != 0 ? "waiting" : "watching";

    private void TraceAgentSwing(double playerDt)
    {
        if (_agentSwing is not { Pressed: true, Done: false } run) return;
        int index = run.Frames.Count;
        long ticks = System.Diagnostics.Stopwatch.GetTimestamp();
        double wall = run.LastTicks == 0 ? 0 : System.Diagnostics.Stopwatch.GetElapsedTime(run.LastTicks, ticks).TotalMilliseconds;
        run.SlowestFrame = Math.Max(run.SlowestFrame, wall);
        run.LastTicks = ticks;
        if (index == 0) _swingCost.Clear();
        run.Frames.Add(new(run.Time, playerDt, _overlayDrag.Held, _overlayDrag.Offset, AgentSwingState(),
            _swingStep == null ? 0 : _swingCost.LastOrDefault(), Contacts.MeshesTested, _swingStep?.Stroke ?? 0, wall, _cuts.Count));
        if (_swingStep is { } step)
        {
            if (_swingPath.Counts(step.Stroke)) run.Counted.Add(step.Stroke);
            foreach (var contact in _vesselHits) run.Seen.Add(contact.Stroke);
            foreach (var contact in _groundHits) run.Seen.Add(contact.Stroke);
        }
        void Event(string kind) => run.Events.Add(new JsonObject { ["frame"] = index, ["time"] = Math.Round(run.Time, 4), ["event"] = kind });
        if (_confirmedVesselContacts != run.Confirmed) { run.Confirmed = _confirmedVesselContacts; Event("contact"); }
        if (_admittedVesselCuts != run.Admitted) { run.Admitted = _admittedVesselCuts; Event("cut started"); }
        if (_declinedVesselContacts != run.Declined) { run.Declined = _declinedVesselContacts; Event("declined: " + _lastContactDecline); }
        if (_sliceStatus != run.Status) { run.Status = _sliceStatus; if (run.Status.Length != 0) Event(run.Status); }
        if (_owner == null || !_freshPoseThisTick || !_pose.TryGetBladeSegment(Length, out var a, out var b)
            || Program.GetMainCamera() is not { } camera || Universe.CurrentSystem is not { } system) return;
        run.Blades[index] = new(_playerTime, a, b);
        TraceGround(run, index, a, b);
        var origin = camera.GetPositionEgo(_owner); var rotation = _owner.Body2Ego;
        a = a.Transform(rotation) + origin; b = b.Transform(rotation) + origin;
        foreach (var item in system.All.AsSpan())
        {
            if (item is not Vehicle vehicle || vehicle is KittenEva || vehicle.IsDisposed || vehicle.IsEditedVehicle
                || !ReferenceEquals(vehicle.Parent, _owner.Parent)
                || (camera.GetPositionEgo(vehicle) - origin).Length() > vehicle.BoundingSphereRadiusBody + 6) continue;
            SwingView? view = null;
            for (int i = run.Views.Count - 1; i >= 0 && view == null; i--)
                if (ReferenceEquals(run.Views[i].Vehicle, vehicle)) view = run.Views[i];
            if (view == null || !view.Parts.AsSpan().SequenceEqual(vehicle.Parts.Parts))
                run.Views.Add(view = ViewVessel(vehicle));
            if (double4x4.Invert(vehicle.GetMatrixAsmb2Ego(camera), out var inverse))
                view.Blades.Add((index, a.Transform(inverse), b.Transform(inverse)));
        }
    }

    private void TraceGround(AgentSwingRun run, int index, double3 a, double3 b)
    {
        if (!ClutterForceTargets.TryAllHitsContext(_owner!, out var bubble, out _) || bubble == null) { run.GroundBlade = null; return; }
        var toCcf = _owner!.Parent.GetCci2Ccf(bubble.Origin.Time);
        var rotation = _owner.GetBody2Cci(); var position = _owner.GetPositionCci();
        a = (position + a.Transform(rotation)).Transform(toCcf); b = (position + b.Transform(rotation)).Transform(toCcf);
        if (run.GroundBlade is { } last && last.Frame == index - 1 && ReferenceEquals(last.Bubble, bubble) && run.Frames[index].Held)
        {
            var hits = new List<ClutterForceTargets.AllRayHit>();
            int count = (int)((b - a).Length() / .01) + 1;
            for (int i = 0; i <= count && !run.Ground.ContainsKey(index); i++)
            {
                double s = i / (double)count;
                if (ClutterForceTargets.CastAllHits(bubble, last.Base + (last.Tip - last.Base) * s, a + (b - a) * s, hits, null, out _, out _) && hits.Count != 0
                    && ClutterForceTargets.TryAllHitsTarget(bubble, _owner.System, hits[0].Collidable, out var target) && target != null)
                    run.Ground[index] = "ground/" + target.DisplayName;
            }
        }
        run.GroundBlade = (a, b, bubble, index);
    }

    private void TraceCut(Part part, SlicePlane plane, ulong stroke, double touched)
    {
        if (_agentSwing is not { Pressed: true, Done: false } run || !TryAssemblyToBody(part.Tree!.OwningVehicle!, out var toBody)
            || !double4x4.Invert(toBody, out var fromBody)) return;
        run.Cuts.Add(new(part.StructuralPart.Template?.Id ?? "", stroke, touched, plane, SwingContactDetector.Box(part.StructuralPart), fromBody));
    }

    // Degrees between a cut and the flattest plane through everything the blade did inside the part after the touch, and
    // centimetres the blade was off the cut on its way; null when it only touched the edge, which has no direction.
    private static (double Degrees, double Centimetres)? CutError(AgentSwingRun run, SwingCut cut)
    {
        var points = new List<CutPoint>();
        for (int i = 1; i < run.Frames.Count; i++)
        {
            if (run.Frames[i].Stroke != cut.Stroke || !run.Blades.TryGetValue(i - 1, out var from) || !run.Blades.TryGetValue(i, out var to)) continue;
            int steps = (int)(BladePose.Travel(from, to) / .02) + 1;
            for (int s = 1; s <= steps; s++)
            {
                var pose = BladePose.Between(from, to, s / (double)steps);
                if (pose.Time < cut.Touched) continue;
                for (int k = 0; k <= 40; k++)
                {
                    var p = pose.At(k / 40d).Transform(cut.FromKitten); var (low, high) = cut.Box;
                    if (p.X >= low.X && p.Y >= low.Y && p.Z >= low.Z && p.X <= high.X && p.Y <= high.Y && p.Z <= high.Z) points.Add(Point(p));
                }
            }
        }
        if (points.Count < 30) return null;
        var middle = points.Aggregate((p, q) => p + q) * (1d / points.Count);
        double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
        foreach (var p in points) { var d = p - middle; xx += d.X * d.X; xy += d.X * d.Y; xz += d.X * d.Z; yy += d.Y * d.Y; yz += d.Y * d.Z; zz += d.Z * d.Z; }
        CutPoint Spread(CutPoint v) => new(xx * v.X + xy * v.Y + xz * v.Z, xy * v.X + yy * v.Y + yz * v.Z, xz * v.X + yz * v.Y + zz * v.Z);
        // Power iteration: the longest direction, then the longest across it; the plane holds both.
        CutPoint Longest(CutPoint? across)
        {
            var v = new CutPoint(.37, .61, .7);
            for (int i = 0; i < 200; i++) { if (across is { } o) v -= o * CutPoint.Dot(o, v); v = Spread(v); if (v.Length < 1e-15) break; v /= v.Length; }
            if (across is { } last) { v -= last * CutPoint.Dot(last, v); v /= Math.Max(v.Length, 1e-15); }
            return v;
        }
        var first = Longest(null); var second = Longest(first);
        if (Math.Sqrt(CutPoint.Dot(second, Spread(second)) / points.Count) < .04) return null;
        var normal = CutPoint.Cross(first, second); normal /= normal.Length;
        double off = Math.Sqrt(points.Sum(p => cut.Plane.Distance(p) * cut.Plane.Distance(p)) / points.Count);
        return (Math.Acos(Math.Clamp(Math.Abs(CutPoint.Dot(normal, cut.Plane.Normal)), 0, 1)) * 180 / Math.PI, off * 100);
    }

    private static SwingView ViewVessel(Vehicle vehicle)
    {
        var view = new SwingView(vehicle, vehicle.Parts.Parts.ToArray());
        foreach (var full in view.Parts)
        {
            if (full.IsAttachedInternal) continue;
            Add(full);
            foreach (var sub in full.SubParts) Add(sub);
            void Add(Part part)
            {
                bool render = false;
                foreach (var model in part.Modules.Get<PartModelModule>()) { render = true; Mesh(model.PartModel.Template.Mesh?.Value); }
                foreach (var model in part.Modules.Get<PartModelDynamicModule>()) { render = true; Mesh(model.PartModelDynamic.Template.Mesh?.Value); }
                foreach (var model in part.Modules.Get<PartModelGlassModule>()) { render = true; Mesh(model.PartModelGlass.Template.Mesh?.Value); }
                if (!render) foreach (var model in part.Modules.Get<MeshViewModule>()) Mesh(model.MeshView);
                void Mesh(MeshReference? mesh)
                {
                    if (mesh?.PositionsCompare is { } points && double4x4.Invert(part.MatrixAsmb2VehicleAsmb, out var inverse))
                        view.Meshes.Add((full.Template?.Id ?? "", points, inverse));
                }
            }
        }
        return view;
    }

    /// <summary>The last scripted swing: its frames, events, and the movements that really went through a mesh.</summary>
    internal JsonObject AgentSwingResult(bool frames)
    {
        if (_agentSwing is not { } run) return new JsonObject { ["done"] = true, ["error"] = "No swing was scripted." };
        if (!run.Done) return new JsonObject { ["done"] = false, ["time"] = run.Time, ["tail"] = run.Tail, ["frames"] = run.Frames.Count, ["slowestWallMs"] = run.SlowestFrame };
        // Frame by frame: what the blade went through since the frame before.
        var touched = new Dictionary<int, string>();
        foreach (var view in run.Views)
            for (int i = 1; i < view.Blades.Count; i++)
            {
                var (from, to) = (view.Blades[i - 1], view.Blades[i]);
                if (!run.Frames[to.Frame].Held || touched.ContainsKey(to.Frame)) continue;
                foreach (var (part, mesh, inverse) in view.Meshes)
                {
                    if (!Touches(new(0, from.Base, from.Tip), new(1, to.Base, to.Tip), inverse, mesh)) continue;
                    touched[to.Frame] = view.Id + "/" + part;
                    break;
                }
            }
        foreach (var (frame, name) in run.Ground) touched.TryAdd(frame, name);
        var states = new JsonObject();
        foreach (var group in touched.Keys.GroupBy(f => run.Frames[f].State)) states[group.Key] = group.Count();
        int first = touched.Count == 0 ? -1 : touched.Keys.Min();
        // A stroke is one way across: everything it goes through counts as one, since it may be one part.
        var strokes = touched.Keys.Select(f => run.Frames[f].Stroke).Where(run.Counted.Contains).ToHashSet();
        int missed = strokes.Count(stroke => !run.Seen.Contains(stroke));
        var errors = run.Cuts.Select(cut => (cut.Part, Error: CutError(run, cut))).ToArray();
        if (!run.Summed)
        {
            run.Summed = true;
            var totals = _agentSwingTotals;
            totals.Swings++; totals.Touched += strokes.Count; totals.Missed += missed; totals.Seen += strokes.Count - missed;
            if (run.Error != null) totals.Errors++;
            var cuts = run.Events.Where(e => (string?)e!["event"] == "cut started").ToArray();
            totals.Cuts += cuts.Length;
            if (first >= 0 && cuts.Length != 0) totals.Waits.Add((double)cuts[0]!["time"]! - run.Frames[first].Time);
            foreach (var (_, error) in errors) if (error is { } e) { totals.Degrees.Add(e.Degrees); totals.Centimetres.Add(e.Centimetres); }
            totals.Costs.AddRange(run.Frames.Where(f => f.DetectMs > 0).Select(f => f.DetectMs));
        }
        var cutTouches = run.Cuts.Select(cut => cut.Touched).Order().ToArray();
        var dts = run.Frames.Select(f => f.Dt).Order().ToArray();
        var result = new JsonObject
        {
            ["done"] = true, ["error"] = run.Error, ["frames"] = run.Frames.Count,
            ["frameMs"] = dts.Length == 0 ? 0 : Math.Round(dts[dts.Length / 2] * 1000, 2),
            ["slowestFrameMs"] = dts.Length == 0 ? 0 : Math.Round(dts[^1] * 1000, 2),
            ["vessels"] = run.Views.Select(v => v.Vehicle).Distinct().Count(), ["meshes"] = run.Views.Sum(v => v.Meshes.Count),
            ["slowestWallMs"] = Math.Round(run.SlowestFrame, 1), ["detectMs"] = new JsonArray(Math.Round(SwingCost.Median, 3), Math.Round(SwingCost.Worst, 3)),
            ["groundFrames"] = run.Ground.Count, ["touchedFrames"] = touched.Count, ["touchedStates"] = states, ["strokes"] = strokes.Count, ["missedStrokes"] = missed,
            ["firstTouch"] = first < 0 ? null : new JsonObject { ["frame"] = first, ["time"] = Math.Round(run.Frames[first].Time, 4), ["part"] = touched[first] },
            ["lastTouch"] = first < 0 ? null : Math.Round(run.Frames[touched.Keys.Max()].Time, 4),
            ["partCuts"] = cutTouches.Length, ["shortestCutGapMs"] = cutTouches.Length < 2 ? null : Math.Round(cutTouches.Zip(cutTouches.Skip(1), (a, b) => b - a).Min() * 1000, 2),
            ["cutErrors"] = new JsonArray(errors.Select(e => (JsonNode)new JsonObject { ["part"] = e.Part,
                ["degrees"] = e.Error is { } x ? Math.Round(x.Degrees, 1) : null, ["centimetres"] = e.Error is { } y ? Math.Round(y.Centimetres, 1) : null }).ToArray()),
            ["events"] = run.Events.DeepClone(),
        };
        if (frames)
            result["trace"] = new JsonArray(run.Frames.Select((f, i) => (JsonNode)new JsonArray(Math.Round(f.Time, 4), Math.Round(f.Dt * 1000, 2),
                f.Held, Math.Round(f.Offset.X, 3), Math.Round(f.Offset.Y, 3), f.State, touched.GetValueOrDefault(i), Math.Round(f.DetectMs, 3), f.MeshesTested, Math.Round(f.WallMs, 1), f.Cuts,
                run.Blades.TryGetValue(i, out var blade) ? new JsonArray(new[] { blade.Base.X, blade.Base.Y, blade.Base.Z, blade.Tip.X, blade.Tip.Y, blade.Tip.Z }.Select(v => (JsonNode)Math.Round(v, 5)).ToArray()) : null)).ToArray());
        return result;
    }

    /// <summary>All swings whose result was read since the last reset.</summary>
    internal JsonObject AgentSwingTotals(bool reset)
    {
        var totals = _agentSwingTotals;
        if (reset) _agentSwingTotals = new();
        static double At(List<double> values, double share) => values.Count == 0 ? 0 : Math.Round(values.Order().ElementAt((int)((values.Count - 1) * share)), 4);
        return new JsonObject
        {
            ["swings"] = totals.Swings, ["errors"] = totals.Errors, ["strokesThrough"] = totals.Touched, ["strokesSeen"] = totals.Seen,
            ["strokesMissed"] = totals.Missed, ["cuts"] = totals.Cuts, ["waitSeconds"] = new JsonArray(At(totals.Waits, .5), At(totals.Waits, 1)),
            ["detectMs"] = new JsonArray(At(totals.Costs, .5), At(totals.Costs, .99), At(totals.Costs, 1)),
            ["cutDegrees"] = new JsonArray(At(totals.Degrees, .5), At(totals.Degrees, .9), At(totals.Degrees, 1)), ["cutCentimetres"] = new JsonArray(At(totals.Centimetres, .5), At(totals.Centimetres, .9)),
        };
    }

    // Finer than the detector looks, and over every triangle.
    private static bool Touches(BladePose from, BladePose to, double4x4 inverse, double3[][] mesh)
    {
        const int pieces = 40;
        var sweeps = new BladeSweep[pieces];
        for (int i = 0; i < pieces; i++)
        {
            BladePose a = BladePose.Between(from, to, i / (double)pieces), b = BladePose.Between(from, to, (i + 1) / (double)pieces);
            sweeps[i] = new(Point(a.Base.Transform(inverse)), Point(a.Tip.Transform(inverse)), Point(b.Base.Transform(inverse)), Point(b.Tip.Transform(inverse)));
        }
        foreach (var primitive in mesh)
            for (int i = 0; primitive != null && i + 2 < primitive.Length; i += 3)
            {
                var triangle = new CutTriangle(Point(primitive[i]), Point(primitive[i + 1]), Point(primitive[i + 2]));
                foreach (var sweep in sweeps) if (sweep.TryHit(triangle, out _, out _)) return true;
            }
        return false;
    }
}
