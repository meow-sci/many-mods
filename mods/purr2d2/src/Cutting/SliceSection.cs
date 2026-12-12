using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace Purr2D2.Cutting;

/// <summary>The triangles of one body that lie on one side of a cut.</summary>
internal sealed record SliceChunk(CutPoint[] Points, int[] PointOf, SliceAttribute[] Attributes, int[] Corners, int[] Materials);

/// <summary>
/// One body cut by one plane, with the cut surface filled on both sides. The plane is used exactly as given: a point on
/// it counts as above, so no position of the plane is special and none has to be avoided.
/// </summary>
internal sealed class SliceSection
{
    internal const int CapMaterial = -1;
    internal SliceChunk? Above { get; private set; }
    internal SliceChunk? Below { get; private set; }
    internal SliceVolume AboveVolume, BelowVolume;
    internal int Contours { get; private set; }
    internal int Holes { get; private set; }

    /// <summary>A right-handed frame: u, v and the normal.</summary>
    internal static void Basis(CutPoint normal, out CutPoint u, out CutPoint v)
    {
        var helper = Math.Abs(normal.X) < .75 ? new CutPoint(1, 0, 0) : new CutPoint(0, 1, 0);
        u = CutPoint.Cross(helper, normal).Normalized; v = CutPoint.Cross(normal, u).Normalized;
    }

    /// <param name="origin">Reference point of the volume integrals, the same for every body of a part.</param>
    internal static SliceSection Cut(SliceBody body, SlicePlane plane, CutPoint origin, SliceCutKind kind, CancellationToken cancel = default)
    {
        var section = new SliceSection { AboveVolume = new(origin), BelowVolume = new(origin) };
        if (body.FaceCount == 0) return section;
        var distance = Distances(body.Points, plane, out bool above, out bool below);
        if (above && below) { new Cutter(section, body, plane, distance, kind, cancel).Run(); return section; }
        var whole = new SliceChunk(body.Points, body.PointOf, body.Attributes, body.Corners, body.Materials);
        if (above) { section.Above = whole; Add(ref section.AboveVolume, whole); }
        else { section.Below = whole; Add(ref section.BelowVolume, whole); }
        return section;
    }

    /// <summary>Open cards such as leaves: the same cut without anything to fill.</summary>
    internal static SliceSection CutCards(SliceMesh mesh, SlicePlane plane)
    {
        var section = new SliceSection();
        if (mesh.FaceCount == 0) return section;
        var pointOf = new int[mesh.Positions.Length];
        for (int i = 0; i < pointOf.Length; i++) pointOf[i] = i;
        new Cutter(section, mesh.Positions, pointOf, mesh.Attributes, mesh.Corners, mesh.Materials, plane, Distances(mesh.Positions, plane, out _, out _)).Run();
        return section;
    }

    private static double[] Distances(CutPoint[] points, SlicePlane plane, out bool above, out bool below)
    {
        var distance = new double[points.Length]; above = below = false;
        for (int i = 0; i < distance.Length; i++)
        {
            double d = distance[i] = plane.Distance(points[i]);
            if (d >= 0) above = true; else below = true;
        }
        return distance;
    }

    private static void Add(ref SliceVolume volume, SliceChunk chunk)
    {
        var corners = chunk.Corners; var points = chunk.Points; var pointOf = chunk.PointOf;
        for (int i = 0; i < corners.Length; i += 3)
            volume.Add(points[pointOf[corners[i]]], points[pointOf[corners[i + 1]]], points[pointOf[corners[i + 2]]]);
    }

    private sealed class Side(int capacity)
    {
        internal int[] Corners = new int[capacity * 3], Materials = new int[capacity];
        internal int Faces;
        internal void Add(int a, int b, int c, int material)
        {
            if (Faces == Materials.Length)
            { int larger = Math.Max(16, Faces * 2); Array.Resize(ref Corners, larger * 3); Array.Resize(ref Materials, larger); }
            int at = Faces * 3;
            Corners[at] = a; Corners[at + 1] = b; Corners[at + 2] = c; Materials[Faces++] = material;
        }
    }
    /// <summary>One closed line of the cut. Around material it runs counterclockwise as seen from above, around a hole clockwise.</summary>
    private sealed record Loop(int[] Nodes, int Surface, double Area, double MinX, double MinY, double MaxX, double MaxY)
    {
        internal readonly List<int[]> Holes = new();
        internal bool Outline;
    }

    private sealed class Cutter
    {
        private readonly SliceSection _section;
        private readonly SlicePlane _plane;
        private readonly double[] _distance;
        private readonly SliceCutKind _kind;
        private readonly CancellationToken _cancel;
        private readonly int[] _corners, _materials, _surfaces;
        private readonly bool _fill;
        private CutPoint[] _points;
        private int[] _pointOf;
        private SliceAttribute[] _attributes;
        private int _pointCount, _vertexCount;
        // New points and vertices, by the pair of points or vertices whose edge the plane crosses.
        private readonly Dictionary<ulong, int> _cutPoints = new(), _cutVertices = new();
        private readonly Side _above, _below;
        // The current surface's pieces of contour: from where a face leaves the upper side to where it returns.
        private readonly List<(int From, int To)> _segments = new();
        private readonly int _firstCut; // Contour nodes are cut points counted from here.
        private readonly List<int> _newest = new(), _older = new(), _seenAt = new(); // Per node, per segment, per node.
        private readonly int[] _frontOf;
        private readonly List<(int P, int Q)> _edgeOf = new(); // The crossed edge of each node.
        private readonly List<Loop> _loops = new();
        private readonly List<LoopFill> _strips = new();
        private readonly SectionTriangulator _triangulator = new();

        internal Cutter(SliceSection section, SliceBody body, SlicePlane plane, double[] distance, SliceCutKind kind, CancellationToken cancel)
            : this(section, body.Points, body.PointOf, body.Attributes, body.Corners, body.Materials, plane, distance)
        { _kind = kind; _cancel = cancel; _surfaces = body.Surfaces; _frontOf = body.FrontOf; _fill = true; }

        internal Cutter(SliceSection section, CutPoint[] points, int[] pointOf, SliceAttribute[] attributes, int[] corners, int[] materials,
            SlicePlane plane, double[] distance)
        {
            _section = section; _plane = plane; _distance = distance;
            _corners = corners; _materials = materials; _surfaces = [0, materials.Length]; _frontOf = [];
            _firstCut = _pointCount = points.Length; _vertexCount = pointOf.Length;
            _points = Grown(points); _pointOf = Grown(pointOf); _attributes = Grown(attributes);
            _above = new(materials.Length / 2 + 64); _below = new(materials.Length / 2 + 64);
        }
        private static T[] Grown<T>(T[] source)
        {
            var copy = new T[source.Length + source.Length / 8 + 256];
            source.CopyTo(copy, 0); return copy;
        }

        internal void Run()
        {
            for (int s = 0; s + 1 < _surfaces.Length; s++)
            {
                for (int f = _surfaces[s]; f < _surfaces[s + 1]; f++)
                {
                    int a = _corners[f * 3], b = _corners[f * 3 + 1], c = _corners[f * 3 + 2];
                    bool ua = _distance[_pointOf[a]] >= 0, ub = _distance[_pointOf[b]] >= 0, uc = _distance[_pointOf[c]] >= 0;
                    if (ua == ub && ub == uc) { (ua ? _above : _below).Add(a, b, c, _materials[f]); continue; }
                    if (ua == uc) (a, b, c) = (b, c, a); else if (ua == ub) (a, b, c) = (c, a, b);
                    CutFace(a, b, c, _distance[_pointOf[a]] >= 0, _materials[f]);
                }
                if (_segments.Count == 0) continue;
                int first = _loops.Count; FindLoops(s);
                // A point of the second half of a sheet tells that this surface is one.
                if (_frontOf.Length > 0 && _loops.Count > first) FillStrips(first);
            }
            if (_loops.Count + _strips.Count > 0) { _cancel.ThrowIfCancellationRequested(); Fill(); }
            _section.Above = Finish(_above, ref _section.AboveVolume); _section.Below = Finish(_below, ref _section.BelowVolume);
        }

        private SliceChunk? Finish(Side side, ref SliceVolume volume)
        {
            if (side.Faces == 0) return null;
            Array.Resize(ref side.Corners, side.Faces * 3); Array.Resize(ref side.Materials, side.Faces);
            var chunk = new SliceChunk(_points, _pointOf, _attributes, side.Corners, side.Materials);
            if (_fill) Add(ref volume, chunk);
            return chunk;
        }

        /// <summary>The first corner is alone on its side of the plane.</summary>
        private void CutFace(int alone, int second, int third, bool up, int material)
        {
            int x = CutVertex(alone, second), y = CutVertex(alone, third);
            var (one, two) = up ? (_above, _below) : (_below, _above);
            one.Add(alone, x, y, material);
            // The shorter diagonal gives the better-shaped triangles.
            if ((Position(x) - Position(third)).LengthSquared <= (Position(y) - Position(second)).LengthSquared)
            { two.Add(x, second, third, material); two.Add(x, third, y, material); }
            else { two.Add(x, second, y, material); two.Add(y, second, third, material); }
            if (!_fill) return;
            int from = _pointOf[up ? x : y] - _firstCut, to = _pointOf[up ? y : x] - _firstCut;
            _older.Add(_newest[from]); _newest[from] = _segments.Count; _segments.Add((from, to));
        }
        private CutPoint Position(int vertex) => _points[_pointOf[vertex]];
        private static ulong Pair(int a, int b) => (ulong)(uint)a << 32 | (uint)b;

        private int CutVertex(int a, int b)
        {
            if (a > b) (a, b) = (b, a);
            ref int vertex = ref CollectionsMarshal.GetValueRefOrAddDefault(_cutVertices, Pair(a, b), out bool known);
            if (known) return vertex;
            int p = _pointOf[a], q = _pointOf[b];
            float t = (float)(_distance[p] / (_distance[p] - _distance[q]));
            Reserve(1);
            _pointOf[_vertexCount] = CutPointBetween(p, q); _attributes[_vertexCount] = SliceAttribute.Lerp(_attributes[a], _attributes[b], t);
            return vertex = _vertexCount++;
        }
        private void Reserve(int vertices)
        {
            if (_vertexCount + vertices <= _pointOf.Length) return;
            int larger = Math.Max(_pointOf.Length * 2, _vertexCount + vertices);
            Array.Resize(ref _pointOf, larger); Array.Resize(ref _attributes, larger);
        }

        // Both faces of an edge, and both sides of the cut, use this one point.
        private int CutPointBetween(int p, int q)
        {
            if (p > q) (p, q) = (q, p);
            ref int point = ref CollectionsMarshal.GetValueRefOrAddDefault(_cutPoints, Pair(p, q), out bool known);
            if (known) return point;
            double dp = _distance[p], dq = _distance[q];
            if (_pointCount == _points.Length) Array.Resize(ref _points, _pointCount * 2);
            _points[_pointCount] = dp == 0 ? _points[p] : dq == 0 ? _points[q] : _points[p] + (_points[q] - _points[p]) * (dp / (dp - dq));
            _newest.Add(-1); _seenAt.Add(-1); _edgeOf.Add((p, q));
            return point = _pointCount++;
        }

        /// <summary>Links the surface's segments. Every node is left as often as it is reached, so each line closes.</summary>
        private void FindLoops(int surface)
        {
            var path = new List<int>(); var used = new bool[_segments.Count];
            for (int s = 0; s < _segments.Count; s++)
            {
                for (int segment = s; segment >= 0 && !used[segment];)
                {
                    used[segment] = true; var (from, to) = _segments[segment];
                    _seenAt[from] = path.Count; path.Add(from);
                    if (_seenAt[to] >= 0)
                    {
                        // Back at a point of this line: what lies between is a loop of its own.
                        int start = _seenAt[to];
                        AddLoop(CollectionsMarshal.AsSpan(path)[start..], surface);
                        for (int i = start; i < path.Count; i++) _seenAt[path[i]] = -1;
                        path.RemoveRange(start, path.Count - start);
                    }
                    segment = _newest[to];
                    while (segment >= 0 && used[segment]) segment = _older[segment];
                    if (segment >= 0) _newest[to] = segment;
                }
                foreach (int node in path) _seenAt[node] = -1;
                path.Clear();
            }
            foreach (var (from, _) in _segments) _newest[from] = -1;
            _older.Clear(); _segments.Clear();
        }

        private enum Side3 { Front, Edge, Back }
        private Side3 SideOf(int node)
        {
            var (p, q) = _edgeOf[node];
            return (Side3)((_frontOf[p] >= 0 ? 1 : 0) + (_frontOf[q] >= 0 ? 1 : 0));
        }

        /// <summary>
        /// A cut sheet shows as a strip a few millimetres wide between its front and back line. Those lines can fold over
        /// each other in fine detail, so they are zipped together instead of being treated as the outline of an area.
        /// </summary>
        private void FillStrips(int first)
        {
            Dictionary<int, (int Loop, int At)>? rings = null; // Nodes of the lines that run round the front without meeting a border.
            List<int>? backs = null;
            for (int l = first; l < _loops.Count; l++)
            {
                var nodes = _loops[l].Nodes; int fronts = 0, behind = 0;
                foreach (int node in nodes) { var side = SideOf(node); if (side == Side3.Front) fronts++; else if (side == Side3.Back) behind++; }
                if (behind == 0)
                {
                    if (fronts < nodes.Length) continue;
                    rings ??= new(); for (int i = 0; i < nodes.Length; i++) rings.TryAdd(nodes[i], (l, i));
                }
                else if (fronts == 0) { if (behind == nodes.Length) (backs ??= new()).Add(l); }
                else if (TrySplit(nodes, out int start, out int back))
                {
                    // Along the front, over the border, and back behind it.
                    int count = (back - start + nodes.Length) % nodes.Length;
                    var front = new int[count]; var rear = new int[nodes.Length - count];
                    for (int i = 0; i < count; i++) front[i] = nodes[(start + i) % nodes.Length];
                    for (int i = 0; i < rear.Length; i++) rear[i] = nodes[(start + nodes.Length - 1 - i) % nodes.Length];
                    if (Zip(front, rear, nodes)) _loops[l] = _loops[l] with { Nodes = [] };
                }
            }
            if (rings != null && backs != null)
                foreach (int l in backs)
                {
                    var rear = _loops[l].Nodes;
                    for (int i = 0; i < rear.Length; i++)
                    {
                        // The same edge of the sheet, in front.
                        int p = _frontOf[_edgeOf[rear[i]].P], q = _frontOf[_edgeOf[rear[i]].Q];
                        if (!_cutPoints.TryGetValue(p < q ? Pair(p, q) : Pair(q, p), out int point)
                            || !rings.TryGetValue(point - _firstCut, out var match) || _loops[match.Loop].Nodes.Length == 0) continue;
                        var front = _loops[match.Loop].Nodes; int a = front.Length, b = rear.Length;
                        var one = new int[a + 1]; var two = new int[b + 1];
                        for (int k = 0; k <= a; k++) one[k] = front[(match.At + k) % a];
                        for (int k = 0; k <= b; k++) two[k] = rear[(i - k + b * 2) % b];
                        if (!Zip(one, two, [.. front, .. rear])) continue;
                        _loops[match.Loop] = _loops[match.Loop] with { Nodes = [] }; _loops[l] = _loops[l] with { Nodes = [] };
                        break;
                    }
                }
            _loops.RemoveAll(static l => l.Nodes.Length == 0);
        }

        /// <summary>Finds the one stretch of front nodes and the one of back nodes; false when they alternate more often.</summary>
        private bool TrySplit(int[] nodes, out int front, out int back)
        {
            front = back = -1; var last = Side3.Edge;
            for (int i = nodes.Length - 1; i >= 0 && last == Side3.Edge; i--) last = SideOf(nodes[i]);
            for (int i = 0; i < nodes.Length; i++)
            {
                var side = SideOf(nodes[i]);
                if (side == Side3.Edge || side == last) continue;
                if (side == Side3.Front) { if (front >= 0) return false; front = i; } else { if (back >= 0) return false; back = i; }
                last = side;
            }
            return front >= 0 && back >= 0;
        }

        /// <summary>
        /// Joins two lines that run side by side, always along the shorter next diagonal. False when they do not: where the
        /// plane all but touches a flat stretch of the sheet, its front and back are cut in different places.
        /// </summary>
        private bool Zip(int[] front, int[] back, int[] nodes)
        {
            var triangles = new List<int>((front.Length + back.Length) * 3); double area = 0, length = 0;
            for (int i = 0, j = 0; i + 1 < front.Length || j + 1 < back.Length;)
            {
                var a = _points[_firstCut + front[i]]; var b = _points[_firstCut + back[j]];
                bool advance = j + 1 == back.Length || i + 1 < front.Length
                    && (_points[_firstCut + front[i + 1]] - b).LengthSquared <= (_points[_firstCut + back[j + 1]] - a).LengthSquared;
                var next = _points[_firstCut + (advance ? front[i + 1] : back[j + 1])];
                area += CutPoint.Cross(a - b, next - b).Length / 2; length += (next - (advance ? a : b)).Length;
                triangles.Add(front[i]); triangles.Add(advance ? front[i + 1] : back[j + 1]); triangles.Add(back[j]);
                if (advance) i++; else j++;
            }
            if (area > length * SliceBody.WallThickness * 2) return false;
            _strips.Add(new(nodes, triangles, false, GrainField.Metres));
            return true;
        }

        private void AddLoop(ReadOnlySpan<int> nodes, int surface)
        {
            // Edges that meet in a point on the plane leave several nodes at one place.
            var kept = new List<int>(nodes.Length);
            foreach (int node in nodes) if (kept.Count == 0 || _points[_firstCut + node] != _points[_firstCut + kept[^1]]) kept.Add(node);
            while (kept.Count > 1 && _points[_firstCut + kept[0]] == _points[_firstCut + kept[^1]]) kept.RemoveAt(kept.Count - 1);
            if (kept.Count < 3) return;
            Basis(_plane.Normal, out var u, out var v); var origin = _points[_firstCut];
            double minX = double.PositiveInfinity, minY = minX, maxX = -minX, maxY = -minX, area = 0, lastX = 0, lastY = 0;
            for (int i = -1; i < kept.Count; i++)
            {
                var p = _points[_firstCut + kept[i < 0 ? kept.Count - 1 : i]] - origin; double x = CutPoint.Dot(p, u), y = CutPoint.Dot(p, v);
                if (i >= 0)
                {
                    area += lastX * y - lastY * x;
                    minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y);
                }
                lastX = x; lastY = y;
            }
            _loops.Add(new(kept.ToArray(), surface, area / 2, minX, minY, maxX, maxY));
        }

        private void Fill()
        {
            Basis(_plane.Normal, out var u, out var v); var origin = _points[_firstCut];
            _flat.Clear();
            for (int i = _firstCut; i < _pointCount; i++) { var p = _points[i] - origin; _flat.Add((CutPoint.Dot(p, u), CutPoint.Dot(p, v))); }
            foreach (var strip in _strips) Emit(strip);
            var fills = FillLoops(out bool crossing);
            if (crossing)
            {
                // Both sides of a thin or folded wall can cross each other: separate the lines where they do.
                for (int round = 0; round < 3 && Uncross(origin, u, v); round++) { }
                fills = FillLoops(out _);
            }
            foreach (var fill in fills) Emit(fill);
            if (_slivers.Count > 0) Emit(new([], _slivers, false, GrainField.Metres));
        }

        private sealed record LoopFill(int[] Nodes, List<int> Triangles, bool Reversed, GrainField Field);

        /// <param name="crossing">Whether triangles had to overlap, which only happens when contour lines cross.</param>
        private List<LoopFill> FillLoops(out bool crossing)
        {
            var fills = new List<LoopFill>(); bool overlap = false; _section.Contours = _strips.Count; _section.Holes = 0;
            foreach (var loop in _loops) loop.Holes.Clear();
            // Each line raises or lowers the winding of what lies inside it. One that brings it back towards zero is a
            // hole of the innermost outline that is still open there; any other starts an outline of its own.
            var order = Uncancelled(); var open = new List<Loop>[order.Count];
            for (int i = 0; i < order.Count; i++)
            {
                var loop = order[i]; var inside = InnerPoint(loop); int parent = i - 1;
                while (parent >= 0 && !(order[parent] is var o && o.MinX <= inside.X && o.MaxX >= inside.X && o.MinY <= inside.Y
                    && o.MaxY >= inside.Y && Contains(o.Nodes, inside))) parent--;
                var around = parent < 0 ? [] : open[parent];
                if (around.Count > 0 && around[^1].Area > 0 != loop.Area > 0)
                { around[^1].Holes.Add(loop.Nodes); open[i] = around[..^1]; _section.Holes++; }
                else { open[i] = [.. around, loop]; loop.Outline = true; _section.Contours++; }
            }
            foreach (var loop in order) if (loop.Outline) { loop.Outline = false; Add(loop, loop.Area <= 0); }
            crossing = overlap;
            return fills;

            void Add(Loop loop, bool reversed)
            {
                var nodes = reversed ? Enumerable.Reverse(loop.Nodes).ToArray() : loop.Nodes; var triangles = new List<int>();
                var flat = CollectionsMarshal.AsSpan(_flat);
                _triangulator.Fill(nodes, reversed ? loop.Holes.ConvertAll(static h => Enumerable.Reverse(h).ToArray()) : loop.Holes, flat, triangles);
                if (triangles.Count == 0) return;
                double net = 0, gross = 0;
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    var a = flat[triangles[i]]; var b = flat[triangles[i + 1]]; var c = flat[triangles[i + 2]];
                    double area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X); net += area; gross += Math.Abs(area);
                }
                overlap |= gross - net > gross * 1e-4 + 1e-10;
                fills.Add(new(loop.Holes.Count == 0 ? loop.Nodes : [.. loop.Nodes, .. loop.Holes.SelectMany(h => h)], triangles, reversed,
                    _kind == SliceCutKind.Wood ? GrainField.Of(nodes, flat) : GrainField.Metres));
            }
        }

        /// <summary>The lines from large to small, without pairs that run along the same points in opposite directions.</summary>
        private List<Loop> Uncancelled()
        {
            var order = _loops.OrderByDescending(static l => Math.Abs(l.Area)).ToList();
            for (int i = 0; i < order.Count; i++)
                for (int j = i + 1; j < order.Count && Math.Abs(order[j].Area) >= Math.Abs(order[i].Area) * (1 - 1e-9); j++)
                    if (Opposite(order[i].Nodes, order[j].Nodes)) { order.RemoveAt(j); order.RemoveAt(i--); break; }
            return order;

            bool Opposite(int[] one, int[] other)
            {
                if (one.Length != other.Length) return false;
                for (int shift = 0; shift < other.Length; shift++)
                {
                    if (_flat[other[shift]] != _flat[one[0]]) continue;
                    int k = 1;
                    while (k < one.Length && _flat[one[k]] == _flat[other[(shift - k + other.Length) % other.Length]]) k++;
                    if (k == one.Length) return true;
                }
                return false;
            }
        }

        /// <summary>A point well inside a line, so that lines that touch each other still nest the right way.</summary>
        private (double X, double Y) InnerPoint(Loop loop)
        {
            var nodes = loop.Nodes; double middle = (loop.MinY + loop.MaxY) / 2, below = loop.MinY, above = loop.MaxY;
            // Halfway between two vertices in height, no vertex is on the scan line.
            foreach (int node in nodes)
            { double at = _flat[node].Y; if (at <= middle) below = Math.Max(below, at); else above = Math.Min(above, at); }
            double y = (below + above) / 2; _scan.Clear();
            for (int i = 0, j = nodes.Length - 1; i < nodes.Length; j = i++)
            {
                var a = _flat[nodes[i]]; var b = _flat[nodes[j]];
                if (a.Y > y != b.Y > y) _scan.Add((b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X);
            }
            _scan.Sort(); double widest = -1; var point = _flat[nodes[0]];
            for (int i = 0; i + 1 < _scan.Count; i += 2)
                if (_scan[i + 1] - _scan[i] > widest) { widest = _scan[i + 1] - _scan[i]; point = ((_scan[i] + _scan[i + 1]) / 2, y); }
            return point;
        }
        private readonly List<double> _scan = new();

        private readonly List<(double X, double Y)> _flat = new(); // Contour nodes in the plane.
        private readonly List<int> _slivers = new();

        /// <summary>
        /// Splits the contours where two lines of one surface cross and lets each continue on the other: the same edges
        /// in the same directions, now as lines that only touch. A zero-area triangle fills the gap between a split
        /// edge and the uncut edge of the side that it belongs to.
        /// </summary>
        private bool Uncross(CutPoint origin, CutPoint u, CutPoint v)
        {
            var edges = new List<(int From, int To, int Surface, double Low, double High)>(); var next = new List<int>();
            foreach (var loop in _loops)
            {
                int first = edges.Count;
                for (int i = 0; i < loop.Nodes.Length; i++)
                {
                    int from = loop.Nodes[i], to = loop.Nodes[(i + 1) % loop.Nodes.Length];
                    edges.Add((from, to, loop.Surface, Math.Min(_flat[from].X, _flat[to].X), Math.Max(_flat[from].X, _flat[to].X)));
                    next.Add(first + (i + 1) % loop.Nodes.Length);
                }
            }
            // Pieces of line: each starts at a node and continues with another piece. The first ones are the edges.
            var starts = edges.Select(e => e.From).ToList(); var splits = new Dictionary<int, List<(double At, int Piece)>>();
            var crossings = new List<(int, int)>();
            var order = Enumerable.Range(0, edges.Count).ToArray(); Array.Sort(order, (a, b) => edges[a].Low.CompareTo(edges[b].Low));
            for (int i = 0; i < order.Length; i++)
            {
                var one = edges[order[i]]; var a = _flat[one.From]; var b = _flat[one.To];
                double low = Math.Min(a.Y, b.Y), high = Math.Max(a.Y, b.Y);
                for (int j = i + 1; j < order.Length && edges[order[j]].Low <= one.High; j++)
                {
                    var other = edges[order[j]];
                    if (other.Surface != one.Surface) continue;
                    var c = _flat[other.From]; var d = _flat[other.To];
                    if (Math.Min(c.Y, d.Y) > high || Math.Max(c.Y, d.Y) < low) continue;
                    double ca = Turn(a, b, c), cb = Turn(a, b, d), cc = Turn(c, d, a), cd = Turn(c, d, b);
                    if (!(ca > 0 && cb < 0 || ca < 0 && cb > 0) || !(cc > 0 && cd < 0 || cc < 0 && cd > 0)) continue;
                    double t = cc / (cc - cd), s = ca / (ca - cb);
                    int node = NewNode(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
                    crossings.Add((Split(order[i], t, node), Split(order[j], s, node)));
                }
            }
            if (crossings.Count == 0) return false;
            foreach (var (edge, at) in splits)
            {
                at.Sort(static (a, b) => a.At.CompareTo(b.At));
                int after = next[edge], previous = edge;
                foreach (var (_, piece) in at) { next[previous] = piece; previous = piece; }
                next[previous] = after;
                int to = edges[edge].To;
                for (int i = at.Count - 1; i >= 0; i--)
                { _slivers.Add(edges[edge].From); _slivers.Add(to); _slivers.Add(to = starts[at[i].Piece]); }
            }
            foreach (var (one, other) in crossings) (next[one], next[other]) = (next[other], next[one]);
            var surfaces = edges.Select(e => e.Surface).ToList();
            while (surfaces.Count < starts.Count) surfaces.Add(0);
            foreach (var (edge, at) in splits) foreach (var (_, piece) in at) surfaces[piece] = edges[edge].Surface;
            _loops.Clear(); var used = new bool[starts.Count]; var nodes = new List<int>();
            for (int i = 0; i < used.Length; i++)
            {
                if (used[i]) continue;
                nodes.Clear();
                for (int piece = i; !used[piece]; piece = next[piece]) { used[piece] = true; nodes.Add(starts[piece]); }
                AddLoop(CollectionsMarshal.AsSpan(nodes), surfaces[i]);
            }
            return true;

            int Split(int edge, double at, int node)
            {
                if (!splits.TryGetValue(edge, out var list)) splits.Add(edge, list = new(1));
                int piece = starts.Count; starts.Add(node); next.Add(-1); list.Add((at, piece));
                return piece;
            }
            int NewNode(double x, double y)
            {
                if (_pointCount == _points.Length) Array.Resize(ref _points, _pointCount * 2);
                _points[_pointCount++] = origin + u * x + v * y; _flat.Add((x, y));
                return _pointCount - 1 - _firstCut;
            }
            static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) =>
                (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }

        private bool Contains(int[] nodes, (double X, double Y) point)
        {
            bool inside = false;
            for (int i = 0, j = nodes.Length - 1; i < nodes.Length; j = i++)
            {
                var a = _flat[nodes[i]]; var b = _flat[nodes[j]];
                if (a.Y > point.Y != b.Y > point.Y && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        private void Emit(LoopFill fill)
        {
            Reserve(fill.Triangles.Count * 2);
            var normal = SliceSource.Float(_plane.Normal.Normalized);
            // Two vertices per contour point: the caps face away from each other.
            var vertexOf = new Dictionary<int, int>(fill.Nodes.Length);
            for (int i = 0; i < fill.Triangles.Count; i += 3)
            {
                int a = Vertex(fill.Triangles[i]), b = Vertex(fill.Triangles[i + 1]), c = Vertex(fill.Triangles[i + 2]);
                if (fill.Reversed) (b, c) = (c, b);
                _below.Add(a, b, c, CapMaterial); _above.Add(a + 1, c + 1, b + 1, CapMaterial);
            }
            int Vertex(int node)
            {
                ref int vertex = ref CollectionsMarshal.GetValueRefOrAddDefault(vertexOf, node, out bool known);
                if (known) return vertex;
                vertex = _vertexCount; _vertexCount += 2;
                var uv = fill.Field.Uv(_flat[node]);
                _pointOf[vertex] = _pointOf[vertex + 1] = _firstCut + node;
                _attributes[vertex] = new(normal, uv); _attributes[vertex + 1] = new(-normal, uv);
                return vertex;
            }
        }
    }

    /// <summary>
    /// Texture coordinates of a cut face. Metal repeats by the metre; wood shows one set of rings, centred on the
    /// section and stretched along its principal axes.
    /// </summary>
    private readonly record struct GrainField(double X, double Y, double Cos, double Sin, double ScaleU, double ScaleV, double Center)
    {
        internal static readonly GrainField Metres = new(0, 0, 1, 0, 1, 1, 0);
        internal float2 Uv((double X, double Y) p)
        {
            double x = p.X - X, y = p.Y - Y;
            return new((float)(Center + (x * Cos + y * Sin) * ScaleU), (float)(Center + (y * Cos - x * Sin) * ScaleV));
        }
        internal static GrainField Of(int[] nodes, ReadOnlySpan<(double X, double Y)> flat)
        {
            var origin = flat[nodes[0]]; double area = 0, cx = 0, cy = 0, xx = 0, yy = 0, xy = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                var next = flat[nodes[(i + 1) % nodes.Length]];
                double ax = flat[nodes[i]].X - origin.X, ay = flat[nodes[i]].Y - origin.Y, bx = next.X - origin.X, by = next.Y - origin.Y;
                double cross = ax * by - bx * ay;
                area += cross; cx += (ax + bx) * cross; cy += (ay + by) * cross;
                xx += (ax * ax + ax * bx + bx * bx) * cross; yy += (ay * ay + ay * by + by * by) * cross;
                xy += (2 * ax * ay + ax * by + bx * ay + 2 * bx * by) * cross;
            }
            if (!(area > 1e-20)) return Metres;
            cx /= 3 * area; cy /= 3 * area;
            double angle = .5 * Math.Atan2(2 * (xy / (12 * area) - cx * cy), xx / (6 * area) - cx * cx - (yy / (6 * area) - cy * cy));
            var field = new GrainField(origin.X + cx, origin.Y + cy, Math.Cos(angle), Math.Sin(angle), 1, 1, 0);
            double reachU = 0, reachV = 0;
            foreach (int node in nodes)
            { var uv = field.Uv(flat[node]); reachU = Math.Max(reachU, Math.Abs(uv.X)); reachV = Math.Max(reachV, Math.Abs(uv.Y)); }
            return reachU > 1e-9 && reachV > 1e-9 ? field with { ScaleU = .47 / reachU, ScaleV = .47 / reachV, Center = .5 } : Metres;
        }
    }
}
