using System.Numerics;
using System.Runtime.InteropServices;

namespace Purr2D2.Cutting;

/// <summary>
/// One subpart made ready to be cut along any plane: vertices that meet are one point, and every surface encloses
/// something. Closed surfaces stay as they are. Open ones (most of a stock hull is single-sided sheets) get a second
/// side a few millimetres behind them, so that a cut shows a wall instead of nothing.
///
/// Any triangles are accepted. "Closed" only asks that each edge is used as often in one direction as in the other,
/// which stays true however vertices are merged and whatever the surface does to itself.
/// </summary>
internal sealed class SliceBody
{
    internal const double WallThickness = .004;
    private const double WeldDistance = 1e-5;

    internal CutPoint[] Points { get; private init; } = [];
    /// <summary>The point of each vertex. Vertices hold attributes only.</summary>
    internal int[] PointOf { get; private init; } = [];
    internal SliceAttribute[] Attributes { get; private init; } = [];
    internal int[] Corners { get; private init; } = [];
    internal int[] Materials { get; private init; } = [];
    /// <summary>For a point on the back that was added to a sheet, the point in front of it; -1 for all others.</summary>
    internal int[] FrontOf { get; private init; } = [];
    /// <summary>First face of each closed surface, and the face count at the end.</summary>
    internal int[] Surfaces { get; private init; } = [];
    internal int FaceCount => Materials.Length;

    /// <param name="solidWood">Open bark tubes are solid wood: close their ends instead of giving them a back.</param>
    /// <param name="faceLimit">Finer detail than fits in this many source faces is merged.</param>
    internal static SliceBody Prepare(SliceMesh mesh, bool solidWood = false, int faceLimit = int.MaxValue, CancellationToken cancel = default)
    {
        var min = new CutPoint(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity); var max = min * -1;
        foreach (int corner in mesh.Corners)
        { min = CutPoint.Min(min, mesh.Positions[corner]); max = CutPoint.Max(max, mesh.Positions[corner]); }
        double size = mesh.Corners.Length == 0 ? 0 : (max - min).Length;
        if (!(size > 0)) return new SliceBody();
        var pointOf = new int[mesh.Positions.Length];
        var points = Weld(mesh.Positions, Math.Min(WeldDistance, size * 1e-5), snap: false, pointOf);
        var corners = mesh.Corners; var materials = mesh.Materials;
        RemoveCollapsed(ref corners, ref materials, pointOf);
        for (double grid = size / 2048; materials.Length > faceLimit && grid < size / 8; grid *= 1.5)
        {
            cancel.ThrowIfCancellationRequested();
            points = Weld(mesh.Positions, grid, snap: true, pointOf);
            corners = mesh.Corners; materials = mesh.Materials;
            RemoveCollapsed(ref corners, ref materials, pointOf);
        }
        if (materials.Length == 0) return new SliceBody();
        return new Builder(points, pointOf, mesh.Attributes, corners, materials, size, solidWood, cancel).Build(cardsSeparated: false);
    }

    /// <summary>Gives every position a point id. Positions within the distance share one; snapping merges by grid cell.</summary>
    private static CutPoint[] Weld(CutPoint[] positions, double distance, bool snap, int[] pointOf)
    {
        // Cells are much larger than the distance, so a neighbouring cell is rarely worth a look.
        double cell = snap ? distance : distance * 64, inverse = 1 / cell, border = snap ? 0 : 1d / 64;
        int capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(16, positions.Length * 2)), mask = capacity - 1;
        var buckets = new int[capacity]; // Index + 1 of the newest point in the bucket.
        var next = new int[positions.Length]; var cells = new (long X, long Y, long Z)[positions.Length];
        var points = new CutPoint[positions.Length]; int count = 0; double limit = distance * distance;
        for (int i = 0; i < positions.Length; i++)
        {
            var p = positions[i];
            if (!p.Finite) p = default; // No face uses it.
            double x = p.X * inverse, y = p.Y * inverse, z = p.Z * inverse, fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z);
            long cx = (long)fx, cy = (long)fy, cz = (long)fz;
            int found = Find(cx, cy, cz, p);
            if (found < 0 && !snap)
            {
                int dx = x - fx < border ? -1 : x - fx > 1 - border ? 1 : 0, dy = y - fy < border ? -1 : y - fy > 1 - border ? 1 : 0;
                int dz = z - fz < border ? -1 : z - fz > 1 - border ? 1 : 0;
                for (int n = 1; n < 8 && found < 0; n++)
                    if (((n & 1) == 0 || dx != 0) && ((n & 2) == 0 || dy != 0) && ((n & 4) == 0 || dz != 0))
                        found = Find(cx + (n & 1) * dx, cy + (n >> 1 & 1) * dy, cz + (n >> 2) * dz, p);
            }
            if (found < 0)
            {
                found = count++; points[found] = p; cells[found] = (cx, cy, cz);
                int bucket = Hash(cx, cy, cz) & mask; next[found] = buckets[bucket]; buckets[bucket] = found + 1;
            }
            pointOf[i] = found;
        }
        Array.Resize(ref points, count);
        return points;

        int Find(long x, long y, long z, CutPoint p)
        {
            for (int i = buckets[Hash(x, y, z) & mask] - 1; i >= 0; i = next[i] - 1)
                if (cells[i].X == x && cells[i].Y == y && cells[i].Z == z && (snap || (points[i] - p).LengthSquared <= limit)) return i;
            return -1;
        }
    }
    private static int Hash(long x, long y, long z)
    {
        ulong h = (ulong)x * 0x9E3779B97F4A7C15 ^ (ulong)y * 0xC2B2AE3D27D4EB4F ^ (ulong)z * 0x165667B19E3779F9;
        h ^= h >> 29; h *= 0xBF58476D1CE4E5B9; return (int)(h >> 33);
    }

    private static void RemoveCollapsed(ref int[] corners, ref int[] materials, int[] pointOf)
    {
        int kept = 0, faces = materials.Length;
        for (int f = 0; f < faces; f++)
        {
            int a = pointOf[corners[f * 3]], b = pointOf[corners[f * 3 + 1]], c = pointOf[corners[f * 3 + 2]];
            if (a != b && b != c && a != c) kept++;
        }
        if (kept == faces) return;
        var keptCorners = new int[kept * 3]; var keptMaterials = new int[kept]; int next = 0;
        for (int f = 0; f < faces; f++)
        {
            int a = corners[f * 3], b = corners[f * 3 + 1], c = corners[f * 3 + 2];
            if (pointOf[a] == pointOf[b] || pointOf[b] == pointOf[c] || pointOf[a] == pointOf[c]) continue;
            keptCorners[next * 3] = a; keptCorners[next * 3 + 1] = b; keptCorners[next * 3 + 2] = c; keptMaterials[next++] = materials[f];
        }
        corners = keptCorners; materials = keptMaterials;
    }

    private enum Kind : byte { Closed, Inward, Card, Open }
    /// <summary>A border edge (vertices) in the direction its face uses it.</summary>
    private readonly record struct Border(int Surface, int From, int To, int Face);

    private sealed class Builder
    {
        private readonly CutPoint[] _source; private readonly int[] _sourcePointOf; private readonly SliceAttribute[] _sourceAttributes;
        private int[] _sourceCorners, _sourceMaterials; private int _faces;
        private readonly double _size; private readonly bool _solidWood; private readonly CancellationToken _cancel;
        // The source vertices first, then those added to them; faces surface by surface.
        private readonly List<CutPoint> _points = new(); private readonly List<int> _pointOf = new(); private readonly List<SliceAttribute> _attributes = new();
        private readonly List<int> _corners, _materials, _surfaces = new(), _frontOf = new();
        private readonly SectionTriangulator _triangulator = new();
        private int[] _parents = [];

        internal Builder(CutPoint[] points, int[] pointOf, SliceAttribute[] attributes, int[] corners, int[] materials, double size,
            bool solidWood, CancellationToken cancel)
        {
            _source = points; _sourcePointOf = pointOf; _sourceAttributes = attributes; _sourceCorners = corners; _sourceMaterials = materials;
            _faces = materials.Length; _size = size; _solidWood = solidWood; _cancel = cancel;
            _points.AddRange(points); _pointOf.AddRange(pointOf); _attributes.AddRange(attributes);
            _corners = new(corners.Length * 2); _materials = new(materials.Length * 2);
        }

        private int Point(int face, int corner) => _sourcePointOf[_sourceCorners[face * 3 + corner]];
        private CutPoint At(int vertex) => _source[_sourcePointOf[vertex]];

        internal SliceBody Build(bool cardsSeparated)
        {
            var borders = new List<Border>();
            int count = FindSurfaces(borders, out var surfaceOf);
            _cancel.ThrowIfCancellationRequested();
            // Faces in surface order; their original order within each surface is kept.
            var starts = new int[count + 1]; var order = new int[_faces];
            for (int f = 0; f < _faces; f++) starts[surfaceOf[f] + 1]++;
            for (int s = 0; s < count; s++) starts[s + 1] += starts[s];
            var fill = starts.AsSpan(0, count).ToArray();
            for (int f = 0; f < _faces; f++) order[fill[surfaceOf[f]]++] = f;
            borders.Sort(static (a, b) => a.Surface != b.Surface ? a.Surface.CompareTo(b.Surface)
                : a.Face != b.Face ? a.Face.CompareTo(b.Face) : a.From.CompareTo(b.From));

            var kinds = new Kind[count]; var minimum = new CutPoint[count]; var maximum = new CutPoint[count];
            bool cards = false; int border = 0;
            for (int s = 0; s < count; s++)
            {
                Measure(order.AsSpan(starts[s], starts[s + 1] - starts[s]), out minimum[s], out maximum[s], out double volume, out double area);
                int before = border;
                while (border < borders.Count && borders[border].Surface == s) border++;
                // Flat double-sided cards are closed, but there is nothing between their sides.
                kinds[s] = border > before ? Kind.Open : Math.Abs(volume) <= area * 1e-5 ? Kind.Card : volume < 0 ? Kind.Inward : Kind.Closed;
                cards |= kinds[s] == Kind.Card;
            }
            if (cards && !cardsSeparated && KeepOneSide(surfaceOf, kinds)) return Build(cardsSeparated: true);
            border = 0;
            for (int s = 0; s < count; s++)
            {
                _cancel.ThrowIfCancellationRequested();
                var faces = order.AsSpan(starts[s], starts[s + 1] - starts[s]);
                int before = border;
                while (border < borders.Count && borders[border].Surface == s) border++;
                var open = CollectionsMarshal.AsSpan(borders)[before..border]; double extent = (maximum[s] - minimum[s]).Length;
                _surfaces.Add(_materials.Count);
                foreach (int f in faces)
                {
                    _corners.Add(_sourceCorners[f * 3]); _corners.Add(_sourceCorners[f * 3 + 1]); _corners.Add(_sourceCorners[f * 3 + 2]);
                    _materials.Add(_sourceMaterials[f]);
                }
                // An inward surface inside a closed one is a hollow in it. On its own it is a room seen from the inside.
                if (kinds[s] == Kind.Closed || kinds[s] == Kind.Inward && Enclosed(s, order, starts, kinds, minimum, maximum)) continue;
                if (kinds[s] == Kind.Open && Seal(open, extent)) continue;
                AddBack(faces, open, extent);
            }
            _surfaces.Add(_materials.Count);
            var frontOf = new int[_points.Count];
            frontOf.AsSpan(0, _source.Length).Fill(-1); _frontOf.CopyTo(frontOf, _source.Length);
            return new()
            {
                FrontOf = frontOf, Points = _points.ToArray(), PointOf = _pointOf.ToArray(), Attributes = _attributes.ToArray(), Corners = _corners.ToArray(),
                Materials = _materials.ToArray(), Surfaces = _surfaces.ToArray(),
            };
        }

        /// <summary>Groups faces that share edges. Edges used unequally often in both directions separate and become borders.</summary>
        private int FindSurfaces(List<Border> borders, out int[] surfaceOf)
        {
            int halfEdges = _faces * 3, capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(16, halfEdges * 2)), mask = capacity - 1;
            var table = new int[capacity]; // Edge + 1.
            var keys = new ulong[halfEdges]; var net = new int[halfEdges]; var first = new int[halfEdges]; var next = new int[halfEdges];
            int edges = 0;
            for (int f = 0, h = 0; f < _faces; f++)
            {
                int a = Point(f, 0), b = Point(f, 1), c = Point(f, 2);
                Add(a, b, h++); Add(b, c, h++); Add(c, a, h++);
            }
            _parents = new int[_faces];
            for (int i = 0; i < _faces; i++) _parents[i] = i;
            for (int e = 0; e < edges; e++)
                if (net[e] == 0)
                    for (int h = first[e], other = next[h]; other >= 0; other = next[other]) Union(h / 3, other / 3);
            for (int e = 0; e < edges; e++)
            {
                if (net[e] == 0) continue;
                // Faces on an unequal edge can still belong together around some other way: count per surface.
                for (int h = first[e]; h >= 0; h = next[h])
                {
                    int root = Root(h / 3), sum = 0; bool counted = false;
                    for (int other = first[e]; other != h; other = next[other])
                        if (Root(other / 3) == root) { counted = true; break; }
                    if (counted) continue;
                    for (int other = h; other >= 0; other = next[other]) if (Root(other / 3) == root) sum += Direction(other);
                    for (int other = h; other >= 0 && sum != 0; other = next[other])
                    {
                        if (Root(other / 3) != root || Direction(other) != Math.Sign(sum)) continue;
                        borders.Add(new(root, _sourceCorners[other], _sourceCorners[After(other)], other / 3)); sum -= Math.Sign(sum);
                    }
                }
            }
            surfaceOf = new int[_faces]; var numbers = new int[_faces]; int count = 0;
            for (int f = 0; f < _faces; f++) if (Root(f) == f) numbers[f] = count++;
            for (int f = 0; f < _faces; f++) surfaceOf[f] = numbers[Root(f)];
            for (int i = 0; i < borders.Count; i++) borders[i] = borders[i] with { Surface = numbers[borders[i].Surface] };
            return count;

            void Add(int a, int b, int h)
            {
                ulong key = a < b ? (ulong)(uint)a << 32 | (uint)b : (ulong)(uint)b << 32 | (uint)a;
                int slot = (int)(key * 0x9E3779B97F4A7C15 >> 33) & mask, edge;
                while ((edge = table[slot] - 1) >= 0 && keys[edge] != key) slot = slot + 1 & mask;
                if (edge < 0) { edge = edges++; keys[edge] = key; first[edge] = -1; table[slot] = edge + 1; }
                next[h] = first[edge]; first[edge] = h; net[edge] += a < b ? 1 : -1;
            }
            int Direction(int h) => _sourcePointOf[_sourceCorners[h]] < _sourcePointOf[_sourceCorners[After(h)]] ? 1 : -1;
            static int After(int h) => h % 3 == 2 ? h - 2 : h + 1;
        }

        private int Root(int face)
        {
            while (_parents[face] != face) face = _parents[face] = _parents[_parents[face]];
            return face;
        }
        private void Union(int a, int b)
        {
            a = Root(a); b = Root(b);
            if (a < b) _parents[b] = a; else _parents[a] = b; // The first face names the surface.
        }

        private void Measure(ReadOnlySpan<int> faces, out CutPoint min, out CutPoint max, out double volume, out double area)
        {
            min = max = _source[Point(faces[0], 0)]; var origin = min; volume = area = 0;
            foreach (int f in faces)
            {
                var a = _source[Point(f, 0)]; var b = _source[Point(f, 1)]; var c = _source[Point(f, 2)];
                min = CutPoint.Min(min, CutPoint.Min(a, CutPoint.Min(b, c))); max = CutPoint.Max(max, CutPoint.Max(a, CutPoint.Max(b, c)));
                var cross = CutPoint.Cross(b - a, c - a);
                volume += CutPoint.Dot(a - origin, cross) / 6; area += cross.Length / 2;
            }
        }

        /// <summary>Drops the reversed copy of each card face. False when no face had one.</summary>
        private bool KeepOneSide(int[] surfaceOf, Kind[] kinds)
        {
            var seen = new HashSet<(int, int, int)>(); int kept = 0;
            var corners = new int[_faces * 3]; var materials = new int[_faces];
            for (int f = 0; f < _faces; f++)
            {
                if (kinds[surfaceOf[f]] == Kind.Card)
                {
                    int a = Point(f, 0), b = Point(f, 1), c = Point(f, 2);
                    if (a > b) (a, b) = (b, a);
                    if (b > c) (b, c) = (c, b);
                    if (a > b) (a, b) = (b, a);
                    if (!seen.Add((a, b, c))) continue;
                }
                _sourceCorners.AsSpan(f * 3, 3).CopyTo(corners.AsSpan(kept * 3)); materials[kept++] = _sourceMaterials[f];
            }
            if (kept == _faces) return false;
            _sourceCorners = corners; _sourceMaterials = materials; _faces = kept;
            return true;
        }

        /// <summary>Whether a closed surface of this body lies around the inward one (total solid angle of one of its points).</summary>
        private bool Enclosed(int surface, int[] order, int[] starts, Kind[] kinds, CutPoint[] minimum, CutPoint[] maximum)
        {
            var lo = minimum[surface]; var hi = maximum[surface]; var point = _source[Point(order[starts[surface]], 0)];
            for (int s = 0; s < kinds.Length; s++)
            {
                if (kinds[s] != Kind.Closed || minimum[s].X > lo.X || minimum[s].Y > lo.Y || minimum[s].Z > lo.Z
                    || maximum[s].X < hi.X || maximum[s].Y < hi.Y || maximum[s].Z < hi.Z) continue;
                double angle = 0;
                for (int i = starts[s]; i < starts[s + 1]; i++)
                {
                    var a = _source[Point(order[i], 0)] - point; var b = _source[Point(order[i], 1)] - point; var c = _source[Point(order[i], 2)] - point;
                    double la = a.Length, lb = b.Length, lc = c.Length;
                    angle += 2 * Math.Atan2(CutPoint.Dot(a, CutPoint.Cross(b, c)),
                        la * lb * lc + CutPoint.Dot(a, b) * lc + CutPoint.Dot(b, c) * la + CutPoint.Dot(c, a) * lb);
                }
                if (angle > Math.PI * 2) return true;
            }
            return false;
        }

        /// <summary>
        /// Fills the openings of a surface that is meant to be solid: pinholes left by modelling, and the two ends of a
        /// bark tube. Anything else that is open is a sheet.
        /// </summary>
        private bool Seal(ReadOnlySpan<Border> borders, double extent)
        {
            if (borders.Length > 4096) return false;
            double length = 0;
            foreach (var border in borders) length += (At(border.To) - At(border.From)).Length;
            bool pinholes = length <= extent * .1;
            if (!_solidWood && !pinholes) return false;
            var loops = FillingLoops(borders);
            if (!pinholes && !IsTube(borders, loops, extent)) return false;
            foreach (var loop in loops)
            {
                if (loop.Count < 3) continue;
                var center = default(CutPoint); var normal = default(CutPoint);
                foreach (int e in loop) center += At(borders[e].To);
                center /= loop.Count;
                foreach (int e in loop) normal += CutPoint.Cross(At(borders[e].To) - center, At(borders[e].From) - center);
                double area = normal.Length; normal = area > 0 ? normal / area : new(0, 0, 1);
                SliceSection.Basis(normal, out var u, out var v);
                var flat = new (double, double)[loop.Count]; var ids = new int[loop.Count]; int firstVertex = _pointOf.Count;
                for (int i = 0; i < loop.Count; i++)
                {
                    int vertex = borders[loop[i]].To; var p = At(vertex) - center;
                    ids[i] = i; flat[i] = (CutPoint.Dot(p, u), CutPoint.Dot(p, v));
                    _pointOf.Add(_sourcePointOf[vertex]); _attributes.Add(_sourceAttributes[vertex] with { Normal = SliceSource.Float(normal) });
                }
                var triangles = new List<int>(); _triangulator.Fill(ids, [], flat, triangles);
                int material = _sourceMaterials[borders[loop[0]].Face];
                for (int i = 0; i < triangles.Count; i++) { _corners.Add(firstVertex + triangles[i]); if (i % 3 == 0) _materials.Add(material); }
            }
            return true;
        }

        /// <summary>The borders linked into loops, each run through backwards: the direction a filling needs.</summary>
        private List<List<int>> FillingLoops(ReadOnlySpan<Border> borders)
        {
            var next = new Dictionary<int, List<int>>();
            for (int i = 0; i < borders.Length; i++)
            {
                int at = _sourcePointOf[borders[i].To];
                if (!next.TryGetValue(at, out var list)) next.Add(at, list = new(1));
                list.Add(i);
            }
            var loops = new List<List<int>>(); var used = new bool[borders.Length];
            for (int i = 0; i < borders.Length; i++)
            {
                if (used[i]) continue;
                var loop = new List<int>(); int edge = i;
                while (edge >= 0)
                {
                    used[edge] = true; loop.Add(edge);
                    int at = _sourcePointOf[borders[edge].From]; edge = -1;
                    if (at == _sourcePointOf[borders[i].To]) break;
                    if (next.TryGetValue(at, out var list))
                        foreach (int candidate in list) if (!used[candidate]) { edge = candidate; break; }
                }
                loops.Add(loop);
            }
            return loops;
        }

        private bool IsTube(ReadOnlySpan<Border> borders, List<List<int>> loops, double extent)
        {
            if (loops.Count is 0 or > 2) return false;
            var centers = new CutPoint[loops.Count]; double diameter = 0;
            for (int i = 0; i < loops.Count; i++)
            {
                var min = At(borders[loops[i][0]].To); var max = min;
                foreach (int e in loops[i]) { var p = At(borders[e].To); min = CutPoint.Min(min, p); max = CutPoint.Max(max, p); }
                centers[i] = (min + max) / 2; diameter = Math.Max(diameter, (max - min).Length);
            }
            // Two separate ends, or one end and a tip that tapers shut well away from it.
            return loops.Count == 2 ? (centers[1] - centers[0]).Length >= diameter * .25 : extent > diameter * 2;
        }

        /// <summary>Turns a sheet into a thin wall: a reversed copy behind it, joined along every border.</summary>
        private void AddBack(ReadOnlySpan<int> faces, ReadOnlySpan<Border> borders, double extent)
        {
            double thickness = Math.Min(WallThickness, Math.Max(extent * .02, _size * 1e-5));
            var sums = new Dictionary<int, (CutPoint Normal, CutPoint First, double Steepest)>(faces.Length);
            foreach (int f in faces)
            {
                var normal = FaceNormal(f);
                for (int k = 0; k < 3; k++)
                {
                    ref var sum = ref CollectionsMarshal.GetValueRefOrAddDefault(sums, Point(f, k), out bool known);
                    if (!known) { sum.First = normal; sum.Steepest = 1; }
                    sum.Normal += normal;
                }
            }
            foreach (int f in faces)
            {
                var normal = FaceNormal(f);
                for (int k = 0; k < 3; k++)
                {
                    ref var sum = ref CollectionsMarshal.GetValueRefOrAddDefault(sums, Point(f, k), out _);
                    double length = sum.Normal.Length;
                    if (length > 1e-3) sum.Steepest = Math.Min(sum.Steepest, CutPoint.Dot(sum.Normal, normal) / length);
                }
            }
            var behind = new Dictionary<int, int>(sums.Count);
            foreach (var (point, sum) in sums)
            {
                double length = sum.Normal.Length; var direction = length > 1e-3 ? sum.Normal / length : sum.First;
                // Further back along a bent edge keeps the wall equally thick on both sides of it.
                behind.Add(point, _points.Count); _frontOf.Add(point);
                _points.Add(_source[point] - direction * (thickness / Math.Max(sum.Steepest, .5)));
            }
            var copies = new Dictionary<int, int>(sums.Count * 2);
            foreach (int f in faces)
            {
                int a = Copy(_sourceCorners[f * 3]), b = Copy(_sourceCorners[f * 3 + 1]), c = Copy(_sourceCorners[f * 3 + 2]);
                _corners.Add(a); _corners.Add(c); _corners.Add(b); _materials.Add(_sourceMaterials[f]);
            }
            foreach (var border in borders)
            {
                int from = _sourcePointOf[border.From], to = _sourcePointOf[border.To], material = _sourceMaterials[border.Face];
                var normal = CutPoint.Cross(_source[to] - _source[from], FaceNormal(border.Face)); double length = normal.Length;
                var outward = length > 0 ? SliceSource.Float(normal / length) : _sourceAttributes[border.From].Normal;
                int first = _pointOf.Count; var uvFrom = _sourceAttributes[border.From].Uv; var uvTo = _sourceAttributes[border.To].Uv;
                _pointOf.Add(to); _attributes.Add(new(outward, uvTo)); _pointOf.Add(from); _attributes.Add(new(outward, uvFrom));
                _pointOf.Add(behind[from]); _attributes.Add(new(outward, uvFrom)); _pointOf.Add(behind[to]); _attributes.Add(new(outward, uvTo));
                _corners.Add(first); _corners.Add(first + 1); _corners.Add(first + 2); _materials.Add(material);
                _corners.Add(first); _corners.Add(first + 2); _corners.Add(first + 3); _materials.Add(material);
            }

            int Copy(int vertex)
            {
                ref int copy = ref CollectionsMarshal.GetValueRefOrAddDefault(copies, vertex, out bool known);
                if (known) return copy;
                copy = _pointOf.Count; _pointOf.Add(behind[_sourcePointOf[vertex]]); _attributes.Add(_sourceAttributes[vertex].Reversed);
                return copy;
            }
        }

        private CutPoint FaceNormal(int face)
        {
            var a = _source[Point(face, 0)]; var cross = CutPoint.Cross(_source[Point(face, 1)] - a, _source[Point(face, 2)] - a);
            double length = cross.Length;
            return length > 0 ? cross / length : default;
        }
    }
}
