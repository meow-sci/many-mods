using Brutal.Numerics;
using KSA;
using Purr2D2.Cutting;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Detection;

internal static class SwingDetectionChecks
{
    internal static void Run()
    {
        Geometry(); Trees(); Strokes(); Crossings(); Ways(); RandomSwings(); SeveralParts(); OncePerStroke(); Fragments(); Frames(); Evidence();
    }

    private static void Geometry()
    {
        var wall = new CutTriangle(new(0, -.2, -.2), new(0, .2, -.2), new(0, 0, .2));
        var sweep = new BladeSweep(new(-.1, -1, 0), new(-.1, 1, 0), new(.1, -1, 0), new(.1, 1, 0));
        Check(sweep.TryHit(wall, out var hit, out double along, out double time)
            && Math.Abs(hit.X) < 1e-8 && Math.Abs(along - .45) < 1e-7 && Math.Abs(time - .5) < 1e-8,
            "swept blade reports earliest time and lowest blade position on a thin surface");
        Check(!BladeSweep.Segment(sweep.Base0, sweep.Tip0, wall, out _) && !BladeSweep.Segment(sweep.Base1, sweep.Tip1, wall, out _),
            "thin-surface fixture really requires swept detection");
        var coplanar = new CutTriangle(new(-.02, -.1, 0), new(.02, -.1, 0), new(0, .1, 0));
        Check(sweep.TryHit(coplanar, out _, out _, out time) && Math.Abs(time - .4) < 1e-7,
            "coplanar ribbon reports its earliest overlap endpoint");
        var endpoint = new BladeSweep(new(0, -1, 0), new(0, 1, 0), new(.1, -1, 0), new(.1, 1, 0));
        Check(endpoint.TryHit(wall, out _, out _, out time) && Math.Abs(time) < 1e-8,
            "sweep includes the initial endpoint contact at time zero");
        Check(BladeSweep.Segment(new(-1, .2, -.2), new(1, .2, -.2), wall, out _), "triangle vertex graze is inclusive");
        Check(new BladeSweep(new(-2, 0, 0), new(-1, 0, 0), new(1, 0, 0), new(2, 0, 0))
            .TryHit(wall, out _, out along, out time) && Math.Abs(time - 1d / 3) < 1e-8 && along == 1,
            "axial thrust reports its earliest tip crossing when ribbon triangles are degenerate");
        Check(new BladeSweep(new(0, 0, 0), new(0, 2, 0), new(.3, 0, 0), new(1.5, 1.5, 0)).Subdivisions == 1,
            "large planar rotation does not exhaust the nonplanarity budget");
        Check(new BladeSweep(default, new(0, 1, 0), new(1, 0, 0), new(1, 1, .05)).Subdivisions > 1,
            "nonplanar ribbons subdivide their checked triangle approximation");
        var twisted = new BladeSweep(new(-1, -1, -1), new(-1, 1, 1), new(1, -1, 1), new(1, 1, -1), 1e-9);
        Check(twisted.Subdivisions == BladeSweep.MaximumSubdivisions && twisted.TryHit(wall, out _, out _), "a movement too twisted to be followed closely is still followed");
        Check(!new BladeSweep(new(double.NaN, 0, 0), default, default, default).TryHit(wall, out _, out _), "nonfinite sweep refuses safely");
        Check(!sweep.TryHit(new(new(5, 0, 0), new(5, 1, 0), new(5, 0, 1)), out _, out _), "bounds-space proximity cannot authorize a missed triangle");
    }

    private static CutPoint P(double3 v) => new(v.X, v.Y, v.Z);
    private static double3 Any(Random r, double size) => new((r.NextDouble() - .5) * size, (r.NextDouble() - .5) * size, (r.NextDouble() - .5) * size);

    private static double3[] Soup(Random random, int triangles, double size, double edge)
    {
        var positions = new double3[triangles * 3];
        for (int i = 0; i < positions.Length; i += 3)
        {
            var at = Any(random, size);
            for (int v = 0; v < 3; v++) positions[i + v] = at + Any(random, edge);
        }
        return positions;
    }

    private static void Trees()
    {
        var random = new Random(3);
        double3[][] mesh = [Soup(random, 3000, 4, .2), [], Soup(random, 1500, 4, .4)];
        var built = new TriangleTree(mesh); var brute = new TriangleTree(mesh, build: false);
        built.Building.Wait();
        Check(built.Ready && !brute.Ready && built.Triangles == 4500, "a tree is built away from the caller, and its mesh can be asked before that");
        int hits = 0; bool same = true;
        for (int i = 0; i < 400; i++)
        {
            var a = new BladePose(0, Any(random, 5), Any(random, 5)); var b = new BladePose(1, a.Base + Any(random, .5), a.Tip + Any(random, .5));
            BladeSweep[] strips = [new(P(a.Base), P(a.Tip), P(b.Base), P(b.Tip), .01), new(P(b.Base), P(b.Tip), P(a.Base), P(a.Tip), .01)];
            var one = built.FirstHit(strips); var two = brute.FirstHit(strips);
            same &= one == two; if (one != null) hits++;
        }
        Check(same && hits > 200, $"the tree and every triangle in turn name the same first contact ({hits} of 400 sweeps)");
        Check(ReferenceEquals(TriangleTree.For(mesh), TriangleTree.For(mesh)) && !ReferenceEquals(TriangleTree.For(mesh), TriangleTree.For([mesh[0]])),
            "a mesh keeps its tree, and replaced geometry gets its own");
        Check(new TriangleTree([[new(double.NaN, 0, 0), new(0, 1, 0), new(0, 0, 1)]], build: false).FirstHit([new(new(-1, 0, 0), new(-1, 1, 0), new(1, 0, 0), new(1, 1, 0))]) == null,
            "a broken triangle is never a contact");
    }

    private static BladePose Pose(double x, double time) => new(time, new(x, -1, 0), new(x, 1, 0));

    // Feeds the path one x position of an upright blade after another, at 60 a second.
    private static List<ulong> Walk(SwingPath path, IEnumerable<double> xs, double time = 0, bool moving = true)
    {
        var strokes = new List<ulong>();
        foreach (double x in xs) { var pose = Pose(x, time); strokes.Add(path.Observe(pose, pose, moving, 1)?.Stroke ?? 0); time += 1 / 60d; }
        return strokes;
    }

    private static void Strokes()
    {
        var path = new SwingPath();
        var strokes = Walk(path, Enumerable.Range(0, 21).Select(i => i * .05).Concat(Enumerable.Range(0, 21).Select(i => 1 - i * .05)));
        Check(strokes[0] == 0 && strokes.Skip(1).Take(20).Distinct().Count() == 1 && strokes[^1] == strokes[1] + 1 && path.Counts(strokes[1]) && path.Counts(strokes[^1]),
            "swinging there and back is two strokes, with no pause needed between them");
        path = new(); strokes = Walk(path, Enumerable.Range(0, 120).Select(i => .01 * Math.Sin(i * .9)));
        Check(strokes.Skip(1).All(s => !path.Counts(s)), "a hand that trembles by a centimetre never makes a stroke that counts");
        path = new(); strokes = Walk(path, Enumerable.Range(0, 10).Select(i => i * .03).Concat(Enumerable.Repeat(.27, 12)).Concat(Enumerable.Range(0, 10).Select(i => .3 + i * .03)));
        Check(strokes[^1] > strokes[5] && path.Counts(strokes[^1]), "going on after a rest is another stroke");
        path = new(); strokes = Walk(path, Enumerable.Range(0, 20).Select(i => i * .05 + (i % 2 == 0 ? .004 : 0)));
        Check(strokes.Skip(1).Distinct().Count() == 1, "an uneven hand does not divide a stroke");
        path = new(); ulong last = 0; int count = 0;
        for (int i = 0; i < 200; i++)
        {
            double angle = i * Math.Tau / 50; var pose = new BladePose(i / 60d, default, new(Math.Cos(angle), Math.Sin(angle), 1));
            if (path.Observe(pose, pose, true, 1) is { } step && step.Stroke != last) { last = step.Stroke; count++; }
        }
        Check(count is >= 5 and <= 9, $"going round and round is a new stroke about every half turn ({count} in four turns)");
        path = new(); Walk(path, [0, .1, .2]); ulong before = path.Stroke; path.Break(); Walk(path, [.3, .4], 1);
        Check(path.Stroke > before && path.Steps.Count == 3, "a blade that stopped cutting starts another stroke, which does not join up with the one before");
        Check(Walk(new(), [0, .1, .2], moving: false).All(s => s == 0), "a blade that is held still does not cut what moves into it");
        path = new(); Walk(path, [0, .1]); var late = Pose(.2, 3);
        Check(path.Observe(late, late, true, 1) == null, "a long gap between two pictures is no movement");
        var turn = BladePose.Between(new(0, default, new(1, 0, 0)), new(1, default, new(0, 1, 0)), .5);
        Check(Math.Abs(turn.Tip.Length() - 1) < 1e-9, "between two pictures the tip follows its arc");
    }

    private sealed class Field
    {
        internal readonly KittenEva Owner = new();
        internal readonly Camera Camera = new();
        internal readonly SliceStrokeProvenance<Part> Made = new();
        internal readonly SwingPath Path = new();
        internal readonly SwingContactDetector Detector;
        internal readonly List<SwingContactDetector.Contact> All = [], Last = [];
        internal double Time;
        internal Field() { Detector = new(Made); Universe.CurrentSystem = new(); Universe.CurrentSystem.All.Items = [Owner]; }
        internal Vehicle Vessel() { var v = new Vehicle { Parent = Owner.Parent }; Universe.CurrentSystem!.All.Items = [..Universe.CurrentSystem.All.Items, v]; return v; }
        internal Part Add(Vehicle vessel, double3[] positions, Part? parent = null)
        {
            var part = new Part { Tree = vessel.Parts };
            part.Modules.Add(new MeshViewModule(new() { PositionsCompare = [positions] }));
            if (parent != null) { part.PartParent = parent; parent.SubParts.Add(part); } else vessel.Parts.Parts.Add(part);
            return part;
        }
        internal void Move(double3 hilt, double3 tip, double dt = 1 / 60d, bool moving = true)
        {
            Time += dt; var pose = new BladePose(Time, hilt, tip);
            Detector.Advance(Owner, Camera, Path, pose, Path.Observe(pose, pose, moving, 1), 1, Last); All.AddRange(Last);
        }
        internal void Rest() { Detector.Advance(Owner, Camera, Path, new(Time, new(5, 0, 0), new(5, 1, 0)), null, 1, Last); All.AddRange(Last); }
        internal void Sweep(double from, double to, int steps, bool moving = true)
        { for (int i = 0; i <= steps; i++) { double x = from + (to - from) * i / steps; Move(new(x, -1, 0), new(x, 1, 0), moving: moving); } }
    }
    private static double3[] Wall(double x) => [new(x, -.2, -.2), new(x, .2, -.2), new(x, 0, .2)];

    private static void Crossings()
    {
        // The whole swing takes a tenth of a second, so that at 10 pictures a second it lies between two of them.
        foreach (int fps in new[] { 10, 20, 30, 60, 144, 500 })
        {
            var field = new Field(); var part = field.Add(field.Vessel(), Wall(.013));
            int steps = Math.Max(1, fps / 10);
            for (int i = 0; i <= steps + 1; i++)
            {
                double a = Math.Min(i, steps) / (double)steps * 1.6 - .8;
                field.Move(default, new(Math.Sin(a) * 1.4, Math.Cos(a) * 1.4, 0), 1d / fps);
            }
            Check(field.All.Count == 1 && field.All[0].Part == part && Math.Abs(field.All[0].PointLocal.X - .013) < .003 && field.Path.Counts(field.All[0].Stroke),
                $"a quick swing through a thin sheet touches it at {fps} pictures a second");
            var hit = field.All[0]; var (blade, motion) = hit.WayLocal.Cut(.1, 1); var normal = double3.NormalizeOrZero(double3.Cross(blade, motion));
            Check(Math.Abs(Math.Abs(normal.Z) - 1) < 1e-6 && double3.Dot(motion, double3.UnitX) > 0, $"and the cut lies the way the blade went at {fps} pictures a second");
        }
    }

    // Any contact that a thousandfold finer look at the movement finds, the detector finds in that same movement.
    // The cut follows from how the blade came to the touched thing and went on for a moment.
    private static void Ways()
    {
        static double Degrees(double3 a, double3 b) => Math.Acos(Math.Min(1, Math.Abs(double3.Dot(double3.NormalizeOrZero(a), double3.NormalizeOrZero(b))))) * 180 / Math.PI;
        static double3 Normal((double3 Blade, double3 Motion) cut) => double3.Cross(cut.Blade, cut.Motion);
        // An upright blade goes to the right at 5 m/s while its way bends upwards.
        static BladePose At(double time, double bend)
        {
            double angle = time * 5 * bend, x = bend == 0 ? time * 5 : Math.Sin(angle) / bend, z = bend == 0 ? 0 : (1 - Math.Cos(angle)) / bend;
            return new(time, new(x, -.7, z), new(x, .7, z));
        }
        static SwingWay Seen(double bend, int before, int after, double frame = 1 / 60d)
        {
            var way = new SwingWay(Enumerable.Range(-before, before).Select(i => At((i + .5) * frame, bend)), At(0, bend), .5);
            for (int i = 0; i < after; i++) way.Add(At((i + .5) * frame, bend));
            return way;
        }
        foreach (int before in new[] { 1, 4 })
            foreach (int after in new[] { 1, 3 })
                Check(Degrees(Normal(Seen(0, before, after).Cut(.6, 1)), double3.UnitZ) < 1e-5, $"a straight swing is cut as it goes, seen {before} pictures before and {after} after the touch");
        foreach (double bend in new[] { .5, 1, 2 })
        {
            const double through = .6;
            double middle = Math.Asin(bend * through * .5);
            var wanted = new double3(-Math.Sin(middle), 0, Math.Cos(middle));
            double atTouch = Degrees(double3.UnitZ, wanted), used = Degrees(Normal(Seen(bend, 2, 3).Cut(through, 1)), wanted);
            Check(used < atTouch * .6, $"a swing that bends is cut as the blade lies half way through: {used:F1} degrees off instead of {atTouch:F1}");
        }
        var turn = doubleQuat.CreateFromAxisAngle(double3.NormalizeOrZero(new(1, 2, 3)), 1.1);
        var matrix = double4x4.CreateFromQuaternion(turn) * double4x4.CreateTranslation(new(4, 5, 6));
        var here = Seen(1, 2, 3); var there = here.In(matrix);
        Check(Degrees(Normal(here.Cut(.6, 1)).Transform(turn), Normal(there.Cut(.6, 1))) < 1e-5 && (there.Point - here.Point.Transform(matrix)).Length() < 1e-9, "and the same seen from a thing that is turned");
        var few = Seen(0, 1, 1);
        Check(!few.Enough(.01, 1, 1) && few.Enough(SwingWay.Patience, 1, 1), "the cut waits a twentieth of a second at most");
        Check(few.Enough(.01, .05, 1) && !few.Enough(.01, .05, 3), "less for a thin thing, in proportion to the kitten");
        Check(Seen(0, 1, 4).Enough(.01, 5, 1), "and no longer than 20 cm of way");
        var still = new SwingWay([At(0, 0)], At(0, 0), .5); still.Add(At(0, 0) with { Time = .02 }); var lone = new SwingWay([], At(0, 0), .5);
        Check(Finite(still.Cut(.5, 1)) && Finite(lone.Cut(.5, 1)) && lone.Enough(0, 1, 1) && lone.Cut(.5, 1).Blade.Length() > 1, "a blade that does not move, or of which nothing more is known, still says how it lies");
        static bool Finite((double3 Blade, double3 Motion) cut) => double.IsFinite(cut.Blade.LengthSquared()) && double.IsFinite(cut.Motion.LengthSquared());

        var path = new SwingPath(); SwingPath.Step? step = null;
        for (int i = 0; i < 12; i++) step = path.Observe(At(i / 60d, 0), At(i / 60d, 0), true, 1) ?? step;
        var way20 = path.Before(step!.Value, .2);
        Check(way20.Count is >= 3 and <= 4 && way20[^1] == step.Value.From && way20.Zip(way20.Skip(1)).All(p => p.First.Time < p.Second.Time), "the path gives back the last bit of the stroke, oldest first");
        path.Break(); path.Observe(At(1, 0), At(1, 0), true, 1); step = path.Observe(At(1.02, 0), At(1.02, 0), true, 1);
        Check(path.Before(step!.Value, 5).Count == 1, "and nothing of the stroke before it");
    }

    private static void RandomSwings()
    {
        var random = new Random(8); int touched = 0, missed = 0, grazed = 0;
        for (int round = 0; round < 150; round++)
        {
            var field = new Field(); var vessel = field.Vessel(); var part = field.Add(vessel, Soup(random, 8, 1.5, 1.2));
            part.Scale = new(1 + random.NextDouble(), 1, round % 2 == 0 ? -1 : 1); part.PositionParentAsmb = Any(random, 1);
            part.Asmb2ParentAsmb = doubleQuat.CreateFromAxisAngle(double3.UnitZ, random.NextDouble() * 6);
            var matrix = part.MatrixAsmb2VehicleAsmb; var mesh = part.Modules.Get<MeshViewModule>()[0].MeshView.PositionsCompare![0];
            var from = new BladePose(0, Any(random, 1.5), Any(random, 3)); var to = new BladePose(1, from.Base + Any(random, .6), from.Tip + Any(random, 2));
            int touching = 0;
            bool Through(int steps)
            {
                for (int i = 0; i <= steps; i++)
                {
                    var pose = BladePose.Between(from, to, i / (double)steps);
                    for (int t = 0; t < mesh.Length; t += 3)
                        if (BladeSweep.Segment(P(pose.Base), P(pose.Tip), new(P(mesh[t].Transform(matrix)), P(mesh[t + 1].Transform(matrix)), P(mesh[t + 2].Transform(matrix))), out _)) touching++;
                }
                return touching > 0;
            }
            field.Move(from.Base, from.Tip); field.Move(to.Base, to.Tip);
            bool through = Through(1000), found = field.All.Count == 1;
            if (through) touched++;
            if (through && !found) { if (touching > 8) missed++; else grazed++; }
            if (found && !through) grazed++;
        }
        Check(touched > 50 && missed == 0 && grazed <= 4, $"random swings through random parts: {touched} of 150 touched one, {missed} of them missed, {grazed} grazes judged differently");
    }

    private static void SeveralParts()
    {
        var field = new Field(); var one = field.Vessel(); var other = field.Vessel();
        var late = field.Add(one, Wall(.5)); var early = field.Add(other, Wall(-.5)); var inner = field.Add(one, Wall(0), late);
        field.Move(new(-1, -1, 0), new(-1, 1, 0)); field.Move(new(1, -1, 0), new(1, 1, 0));
        Check(field.All.Select(c => c.Part).SequenceEqual([early, inner]) && field.All[0].Time < field.All[1].Time,
            "one movement touches parts of several vessels, first the ones it meets first, and a part with several meshes once");
        field = new(); one = field.Vessel(); for (int i = 0; i < 40; i++) field.Add(one, Wall(i * .02));
        field.Move(new(-1, -1, 0), new(-1, 1, 0)); field.Move(new(1, -1, 0), new(1, 1, 0));
        Check(field.All.Count == 40, "no number of parts is too many for one movement");
        late.IsAttachedInternal = true; one = field.Vessel(); one.IsEditedVehicle = true; field.Add(one, Wall(0)); int known = field.All.Count;
        field.Move(new(-1, -1, 0), new(-1, 1, 0)); Check(field.Last.All(c => c.Part.Tree!.OwningVehicle != one) && field.All.Count >= known, "a vessel being edited is left alone");
    }

    private static void OncePerStroke()
    {
        var field = new Field(); field.Add(field.Vessel(), [..Wall(-.3), ..Wall(0), ..Wall(.3)]);
        field.Sweep(-1, 1, 20); Check(field.All.Count == 1, "a stroke touches a part once, however many of its faces it goes through");
        field.Sweep(1, -1, 20); Check(field.All.Count == 2 && field.All[1].Stroke > field.All[0].Stroke, "the stroke back touches it again at once");
        field.Sweep(-1, 1, 5); field.Sweep(1, -1, 5); field.Sweep(-1, 1, 5); Check(field.All.Count == 5, "and so does every later one, without a pause");
        field = new(); field.Add(field.Vessel(), Wall(0)); field.Sweep(-1, 1, 20, moving: false);
        Check(field.All.Count == 0, "a blade that only moved along with the kitten touches nothing");
    }

    private static void Fragments()
    {
        var field = new Field(); var vessel = field.Vessel(); var whole = field.Add(vessel, Wall(0));
        field.Sweep(-1, 1, 10); ulong first = field.All[0].Stroke;
        // The swipe back happens while the first cut is still being made; its pieces appear only afterwards.
        field.Sweep(1, -1, 10); Check(field.All.Count == 2, "the swipe back touches the part that is still being cut");
        vessel.Parts.Parts.Remove(whole);
        var left = field.Add(field.Vessel(), Wall(-.1)); var right = field.Add(field.Vessel(), Wall(.1)); var later = field.Add(field.Vessel(), Wall(5));
        foreach (var part in new[] { left, right, later }) field.Made.Mark(part, first);
        field.All.Clear(); field.Sweep(-1, -1.02, 1);
        Check(field.All.Count == 2 && field.All.All(c => c.Stroke == first + 1 && (c.Part == left || c.Part == right)),
            "pieces that appear after the next swipe went through them are touched by that swipe, and not by the one that made them");
        field.All.Clear(); field.Sweep(-1.04, -1.06, 1); Check(field.All.Count == 0, "they are looked for in the past only once");
        // SWING is let go before the pieces are there.
        field = new(); whole = field.Add(field.Vessel(), Wall(0)); field.Sweep(-1, 1, 10); field.Sweep(1, -1, 10); first = field.All[0].Stroke;
        field.Path.Break(); whole.Tree!.OwningVehicle.Parts.Parts.Remove(whole); left = field.Add(field.Vessel(), Wall(-.1)); field.Made.Mark(left, first); field.All.Clear();
        field.Rest(); Check(field.All.Count == 1 && field.All[0].Part == left && field.All[0].Stroke == first + 1, "also when the blade has stopped cutting by then");
        field.Rest(); Check(field.All.Count == 1, "and only once");
        later = field.Add(field.Vessel(), Wall(.1)); field.Made.Mark(later, first); field.Time += 3; field.Path.Forget(field.Time); field.Rest();
        Check(field.All.Count == 1, "but not seconds later");
        field = new(); var made = field.Add(field.Vessel(), Wall(0)); field.Move(new(-1, -1, 0), new(-1, 1, 0)); field.Made.Mark(made, field.Path.Stroke);
        field.Sweep(-.9, 1, 10); Check(field.All.Count == 0, "the stroke that made a piece passes through it");
        field.Sweep(1, -1, 10); Check(field.All.Count == 1, "the next one cuts it");
    }

    private static void Frames()
    {
        var field = new Field(); var vessel = field.Vessel(); field.Add(vessel, Wall(0)); vessel.PositionEgo = new(3, 0, 0);
        field.Sweep(-1, -.8, 2); vessel.PositionEgo = new(-2, 0, 0); field.Sweep(-.75, -.7, 1);
        Check(field.All.Count == 0, "a vessel whose frame jumps does not drag its parts through the blade");
        field = new(); vessel = field.Vessel(); field.Add(vessel, Wall(0)); vessel.PositionEgo = new(.2, 0, 0);
        field.Move(new(-.1, -1, 0), new(-.1, 1, 0)); vessel.PositionEgo = new(-.2, 0, 0); field.Move(new(-.09, -1, 0), new(-.09, 1, 0));
        Check(field.All.Count == 1, "a part that comes towards a moving blade meets it");
    }

    private static void Evidence()
    {
        var field = new Field(); var vessel = field.Vessel(); var part = field.Add(vessel, Wall(0)); field.Sweep(-1, 1, 3); var contact = field.All[0];
        Check(contact.Current, "a contact holds while its part is there");
        var moved = field.Vessel(); vessel.Parts.Parts.Remove(part); part.Tree = moved.Parts; moved.Parts.Parts.Add(part); part.PositionParentAsmb = new(1, 2, 3);
        Check(contact.Current, "also when the part went to another vessel and place, since it is kept in the part's own frame");
        var mesh = part.Modules.Get<MeshViewModule>()[0].MeshView; mesh.PositionsCompare = [Wall(.1)];
        Check(!contact.Current, "but not when its surface was replaced");
        mesh.PositionsCompare = contact.Primitives; moved.IsDisposed = true; Check(!contact.Current, "or its vessel is gone");
    }

    private static void Check(bool value, string message) { if (!value) throw new Exception(message); Console.WriteLine("PASS: " + message); }
}
