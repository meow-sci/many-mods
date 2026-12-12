using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Purr2D2.Cutting;

/// <summary>
/// Distinct positions of a triangle list in (X, Y, Z) order, and the position index of every corner.
/// Every welding, tolerance and manifold check works from these integers, so a mesh is hashed once
/// instead of once per question. Equality is exact; welding within a tolerance is <see cref="SliceWeld"/>.
/// </summary>
internal sealed class SlicePoints
{
    internal readonly CutPoint[] Points;
    internal readonly int Count;
    /// <summary>Three entries per face, in A, B, C order.</summary>
    internal readonly int[] Corners;
    /// <summary>Every corner already has the exact bits of its representative (false only for mixed 0 and -0).</summary>
    internal readonly bool BitExact;

    private SlicePoints(CutPoint[] points, int count, int[] corners, bool bitExact)
    { Points = points; Count = count; Corners = corners; BitExact = bitExact; }

    /// <summary>Distinct positions in first-appearance order.</summary>
    internal static SlicePoints FirstSeen(ReadOnlySpan<SliceFace> faces)
    {
        var corners = new int[checked(faces.Length * 3)];
        // A closed surface has about half as many vertices as triangles.
        var points = new CutPoint[faces.Length / 2 + 16];
        var next = new int[points.Length];
        int mask = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(16, faces.Length)) - 1;
        var heads = new int[mask + 1]; // One-based, so a cleared array is an empty table.
        int count = 0; bool exact = true;
        for (int f = 0, c = 0; f < faces.Length; f++)
        {
            ref readonly var face = ref faces[f];
            corners[c++] = Add(face.A); corners[c++] = Add(face.B); corners[c++] = Add(face.C);
        }
        return new(points, count, corners, exact);

        int Add(in SliceVertex vertex)
        {
            var p = vertex.Position;
            ref int head = ref heads[Hash(p) & mask];
            for (int i = head - 1; i >= 0; i = next[i])
            {
                ref readonly var q = ref points[i];
                if (q.X == p.X && q.Y == p.Y && q.Z == p.Z)
                {
                    if (exact && !SameBits(q, p)) exact = false;
                    return i;
                }
            }
            if (count == points.Length) { Array.Resize(ref points, count * 2); Array.Resize(ref next, count * 2); }
            points[count] = p; next[count] = head - 1; head = ++count;
            return count - 1;
        }
    }

    /// <summary>Distinct positions sorted by X, then Y, then Z.</summary>
    internal static SlicePoints Sorted(ReadOnlySpan<SliceFace> faces)
    {
        var seen = FirstSeen(faces);
        int count = seen.Count; var points = seen.Points;
        var order = new int[count]; var keys = new double[count];
        for (int i = 0; i < count; i++) { order[i] = i; keys[i] = points[i].X; }
        Array.Sort(keys, order);
        SortRuns(0, count, 1);
        var sorted = new CutPoint[count]; var rank = new int[count];
        for (int i = 0; i < count; i++) { sorted[i] = points[order[i]]; rank[order[i]] = i; }
        var corners = seen.Corners;
        for (int i = 0; i < corners.Length; i++) corners[i] = rank[corners[i]];
        return new(sorted, count, corners, seen.BitExact);

        // Positions are distinct, so a tie on every axis cannot happen and the order is total.
        void SortRuns(int from, int to, int axis)
        {
            for (int start = from; start < to;)
            {
                int end = start + 1;
                while (end < to && keys[end] == keys[start]) end++;
                int length = end - start;
                if (length > 1)
                {
                    // The run's keys are no longer needed at this axis: reuse their slots for the next one.
                    for (int i = start; i < end; i++) keys[i] = axis == 1 ? points[order[i]].Y : points[order[i]].Z;
                    Array.Sort(keys, order, start, length);
                    if (axis == 1) SortRuns(start, end, 2);
                }
                start = end;
            }
        }
    }

    private static bool SameBits(CutPoint a, CutPoint b)
        => BitConverter.DoubleToInt64Bits(a.X) == BitConverter.DoubleToInt64Bits(b.X)
            && BitConverter.DoubleToInt64Bits(a.Y) == BitConverter.DoubleToInt64Bits(b.Y)
            && BitConverter.DoubleToInt64Bits(a.Z) == BitConverter.DoubleToInt64Bits(b.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Hash(CutPoint p)
    {
        // Adding zero gives 0 and -0 one hash, matching their equality.
        ulong h = (ulong)BitConverter.DoubleToInt64Bits(p.X + 0.0) * 0x9E3779B97F4A7C15UL;
        h = (h ^ (h >> 32) ^ (ulong)BitConverter.DoubleToInt64Bits(p.Y + 0.0)) * 0xC2B2AE3D27D4EB4FUL;
        h = (h ^ (h >> 32) ^ (ulong)BitConverter.DoubleToInt64Bits(p.Z + 0.0)) * 0x165667B19E3779F9UL;
        return (int)(h >> 33);
    }

    internal static ReadOnlySpan<SliceFace> Span(IReadOnlyList<SliceFace> faces) => faces switch
    {
        SliceFace[] array => array,
        List<SliceFace> list => CollectionsMarshal.AsSpan(list),
        _ => faces.ToArray()
    };
}

/// <summary>
/// First-seen welding of positions within a tolerance. Positions farther than the tolerance from every
/// other position always weld to themselves, whatever the order, so only the rare close ones need the
/// order-dependent neighborhood search.
/// </summary>
internal sealed class SliceWeld(double tolerance)
{
    private readonly Dictionary<(long, long, long), List<int>> _cells = new();
    private readonly List<CutPoint> _positions = new();

    internal int Count => _positions.Count;

    /// <summary>The first accepted position within the tolerance, in cell order, or a new one.</summary>
    internal int Add(CutPoint p)
    {
        var cell = ((long)Math.Floor(p.X / tolerance), (long)Math.Floor(p.Y / tolerance), (long)Math.Floor(p.Z / tolerance));
        for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
            if (_cells.TryGetValue((cell.Item1 + dx, cell.Item2 + dy, cell.Item3 + dz), out var ids))
                foreach (int id in ids) if ((_positions[id] - p).LengthSquared <= tolerance * tolerance) return id;
        int result = _positions.Count; _positions.Add(p);
        if (!_cells.TryGetValue(cell, out var bucket)) _cells.Add(cell, bucket = new());
        bucket.Add(result); return result;
    }

    /// <summary>
    /// Marks positions that have another one within the tolerance; null when there are none.
    /// Cells are far larger than the tolerance, so nearly every position is checked against one short chain.
    /// </summary>
    internal static bool[]? Crowded(ReadOnlySpan<CutPoint> points, double tolerance)
    {
        double cell = tolerance * 256, reach = tolerance * 1.0001, limit = tolerance * tolerance;
        int mask = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(16, points.Length * 2)) - 1;
        var heads = new int[mask + 1]; var next = new int[points.Length];
        bool[]? crowded = null;
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            long x = (long)Math.Floor(p.X / cell), y = (long)Math.Floor(p.Y / cell), z = (long)Math.Floor(p.Z / cell);
            long x0 = (long)Math.Floor((p.X - reach) / cell), x1 = (long)Math.Floor((p.X + reach) / cell);
            long y0 = (long)Math.Floor((p.Y - reach) / cell), y1 = (long)Math.Floor((p.Y + reach) / cell);
            long z0 = (long)Math.Floor((p.Z - reach) / cell), z1 = (long)Math.Floor((p.Z + reach) / cell);
            for (long cx = x0; cx <= x1; cx++) for (long cy = y0; cy <= y1; cy++) for (long cz = z0; cz <= z1; cz++)
                for (int j = heads[Hash(cx, cy, cz) & mask] - 1; j >= 0; j = next[j])
                    if ((points[j] - p).LengthSquared <= limit)
                    { crowded ??= new bool[points.Length]; crowded[i] = crowded[j] = true; }
            ref int head = ref heads[Hash(x, y, z) & mask];
            next[i] = head - 1; head = i + 1;
        }
        return crowded;
    }

    private static int Hash(long x, long y, long z)
    {
        ulong h = (ulong)x * 0x9E3779B97F4A7C15UL;
        h = (h ^ (h >> 32) ^ (ulong)y) * 0xC2B2AE3D27D4EB4FUL;
        h = (h ^ (h >> 32) ^ (ulong)z) * 0x165667B19E3779F9UL;
        return (int)(h >> 33);
    }
}

/// <summary>Sorted positions after welding: the accepted positions and, for each sorted point, its accepted id.</summary>
internal sealed class SliceWeldedPoints
{
    internal readonly CutPoint[] Positions;
    internal readonly int Count;
    /// <summary>Id of each sorted point once every position is known; null when ids equal sorted ranks.</summary>
    internal readonly int[]? Ids;
    /// <summary>Id each sorted point received when it was added; differs from Ids only in crowded neighborhoods.</summary>
    internal readonly int[]? AddedIds;

    internal SliceWeldedPoints(SlicePoints points, double tolerance)
    {
        var sorted = points.Points.AsSpan(0, points.Count);
        var crowded = SliceWeld.Crowded(sorted, tolerance);
        if (crowded == null) { Positions = points.Points; Count = points.Count; return; }
        var positions = new CutPoint[points.Count]; var added = new int[points.Count];
        var weld = new SliceWeld(tolerance); var global = new List<int>();
        for (int i = 0; i < sorted.Length; i++)
        {
            if (crowded[i])
            {
                int known = weld.Count, local = weld.Add(sorted[i]);
                if (local < known) { added[i] = global[local]; continue; }
                global.Add(Count);
            }
            added[i] = Count; positions[Count++] = sorted[i];
        }
        var ids = (int[])added.Clone();
        for (int i = 0; i < ids.Length; i++) if (crowded[i]) ids[i] = global[weld.Add(sorted[i])];
        Positions = positions; Ids = ids; AddedIds = added;
    }

    internal int Id(int sortedPoint) => Ids == null ? sortedPoint : Ids[sortedPoint];
}

/// <summary>Faces of each connected boundary component, in breadth-first order from its lowest face.</summary>
internal readonly struct SliceComponents(int[] faces, int[] starts)
{
    internal int Count => starts.Length - 1;
    internal ReadOnlySpan<int> this[int component] => faces.AsSpan(starts[component], starts[component + 1] - starts[component]);
}

/// <summary>Edge bookkeeping for an indexed triangle list.</summary>
internal static class SliceManifold
{
    /// <summary>Vertex ids in ascending order: the identity of a triangle regardless of winding.</summary>
    internal static (int, int, int) Sorted(int a, int b, int c)
    {
        if (a > b) (a, b) = (b, a);
        if (b > c) (b, c) = (c, b);
        return a > b ? (b, a, c) : (a, b, c);
    }

    internal struct SharedEdge { internal int A, B, Count, First, Second, Next; internal bool FirstForward, SecondForward; }

    /// <summary>The undirected edge of every corner (A-B, B-C, C-A) and the first two faces that use each edge.</summary>
    internal static int[] Edges(ReadOnlySpan<int> corners, int vertices, out SharedEdge[] edges)
    {
        var heads = new int[vertices]; var result = new int[corners.Length];
        var found = new SharedEdge[corners.Length / 2 + 4]; int count = 0;
        for (int corner = 0; corner < corners.Length; corner++)
        {
            int a = corners[corner], b = corners[corner % 3 == 2 ? corner - 2 : corner + 1], face = corner / 3;
            bool forward = a < b; if (!forward) (a, b) = (b, a);
            int edge = heads[a] - 1;
            while (edge >= 0 && found[edge].B != b) edge = found[edge].Next;
            if (edge < 0)
            {
                if (count == found.Length) Array.Resize(ref found, count * 2);
                found[count] = new() { A = a, B = b, Count = 1, First = face, FirstForward = forward, Next = heads[a] - 1 };
                edge = count; heads[a] = ++count;
            }
            else
            {
                ref var use = ref found[edge];
                if (++use.Count == 2) { use.Second = face; use.SecondForward = forward; }
            }
            result[corner] = edge;
        }
        edges = found; return result;
    }

    internal struct EdgeUse { internal int A, B, Count, Direction, FirstFace, Next; }

    /// <summary>
    /// Pairs the two faces of every edge. Returns the first edge, in order of appearance, that is not shared
    /// by exactly two oppositely wound faces; components are valid only when there is none.
    /// </summary>
    internal static bool TryComponents(ReadOnlySpan<int> corners, int vertices, out SliceComponents components, out EdgeUse bad)
    {
        int faces = corners.Length / 3;
        // Chains hang off each edge's lower vertex: a handful of entries, and no hashing.
        var heads = new int[vertices];
        var edges = new EdgeUse[faces + faces / 2 + 4]; int edgeCount = 0;
        // Every accepted edge links two faces, so a face has at most three neighbors.
        var neighbors = new int[corners.Length]; var neighborCount = new byte[faces];
        for (int f = 0, c = 0; f < faces; f++, c += 3)
        {
            Add(corners[c], corners[c + 1], f); Add(corners[c + 1], corners[c + 2], f); Add(corners[c + 2], corners[c], f);
        }
        for (int i = 0; i < edgeCount; i++)
            if (edges[i].Count != 2 || edges[i].Direction != 0) { bad = edges[i]; components = default; return false; }
        bad = default;
        var order = new int[faces]; var starts = new List<int>(); var visited = new bool[faces];
        int tail = 0;
        for (int seed = 0; seed < faces; seed++)
        {
            if (visited[seed]) continue;
            starts.Add(tail);
            int head = tail; order[tail++] = seed; visited[seed] = true;
            while (head < tail)
            {
                int face = order[head++];
                for (int i = 0; i < neighborCount[face]; i++)
                {
                    int other = neighbors[face * 3 + i];
                    if (!visited[other]) { visited[other] = true; order[tail++] = other; }
                }
            }
        }
        starts.Add(tail);
        components = new(order, starts.ToArray());
        return true;

        void Add(int a, int b, int face)
        {
            int direction = 1;
            if (a > b) { (a, b) = (b, a); direction = -1; }
            for (int i = heads[a] - 1; i >= 0; i = edges[i].Next)
            {
                ref var use = ref edges[i];
                if (use.B != b) continue;
                use.Count++; use.Direction += direction;
                if (use.Count == 2)
                {
                    neighbors[face * 3 + neighborCount[face]++] = use.FirstFace;
                    neighbors[use.FirstFace * 3 + neighborCount[use.FirstFace]++] = face;
                }
                return;
            }
            if (edgeCount == edges.Length) Array.Resize(ref edges, edgeCount * 2);
            edges[edgeCount] = new() { A = a, B = b, Count = 1, Direction = direction, FirstFace = face, Next = heads[a] - 1 };
            heads[a] = ++edgeCount;
        }
    }
}
