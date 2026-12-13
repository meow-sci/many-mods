using System.Buffers;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using Purr2D2.Cutting;

namespace Purr2D2.Slicing.Detection;

/// <summary>
/// Finds where a moving blade first touches a mesh. The bounds are ready at once; a tree over the triangles is built
/// in the background the first time a mesh comes near a blade, and until then every triangle is looked at. Both give
/// the same answer, so a contact never waits for the tree.
/// </summary>
internal sealed class TriangleTree
{
    internal readonly record struct Hit(CutPoint Point, CutPoint Normal, int Strip, double Time, double Along);

    private readonly record struct Node(CutPoint Min, CutPoint Max, int First, int Count);
    private sealed record Built(Node[] Nodes, (int Primitive, int Vertex)[] Order);

    private const int LeafTriangles = 8, SmallMesh = 64;
    // Keyed by the positions themselves: a mesh whose geometry is replaced gets another tree, a released one frees it.
    private static readonly ConditionalWeakTable<double3[][], TriangleTree> Trees = [];

    private readonly double3[][] _primitives;
    private volatile Built? _built;

    internal CutPoint Min { get; }
    internal CutPoint Max { get; }
    internal int Triangles { get; }
    internal bool Ready => _built != null;
    internal Task Building { get; } = Task.CompletedTask;

    internal static TriangleTree For(double3[][] primitives) => Trees.GetValue(primitives, static p => new(p));

    /// <summary>Gets a mesh ready away from the caller's thread, so that its first contact costs no more than later ones.</summary>
    internal static void Prepare(double3[][] primitives)
    {
        if (!Trees.TryGetValue(primitives, out _)) Task.Run(() => For(primitives));
    }

    internal TriangleTree(double3[][] primitives, bool build = true)
    {
        _primitives = primitives;
        var min = new CutPoint(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new CutPoint(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        foreach (var vertices in primitives)
        {
            if (vertices == null) continue;
            Triangles += vertices.Length / 3;
            foreach (var v in vertices)
            {
                var p = Point(v);
                if (!p.Finite) continue;
                min = CutPoint.Min(min, p); max = CutPoint.Max(max, p);
            }
        }
        Min = min; Max = max;
        if (build && Triangles > SmallMesh) Building = Task.Run(() => _built = Build());
    }

    /// <summary>The earliest contact over strips that follow one another in time, or null.</summary>
    internal Hit? FirstHit(ReadOnlySpan<BladeSweep> strips)
    {
        var built = _built;
        Span<int> stack = stackalloc int[64];
        for (int s = 0; s < strips.Length; s++)
        {
            var strip = strips[s];
            var (min, max) = Bounds(strip);
            if (!Overlap(min, max, Min, Max)) continue;
            var slabs = new Slabs(strip);
            Hit? best = null;
            if (built == null)
                for (int p = 0; p < _primitives.Length; p++)
                    for (int v = 0, end = _primitives[p]?.Length ?? 0; v + 2 < end; v += 3)
                        Test(strip, slabs, min, max, p, v, s, ref best);
            else
            {
                int depth = 0;
                stack[depth++] = 0;
                while (depth > 0)
                {
                    var node = built.Nodes[stack[--depth]];
                    if (!Overlap(min, max, node.Min, node.Max) || slabs.Misses(node.Min, node.Max)) continue;
                    if (node.Count == 0) { stack[depth++] = node.First + 1; stack[depth++] = node.First; continue; }
                    for (int i = node.First; i < node.First + node.Count; i++)
                        Test(strip, slabs, min, max, built.Order[i].Primitive, built.Order[i].Vertex, s, ref best);
                }
            }
            if (best != null) return best;
        }
        return null;
    }

    /// <summary>The strip's own box. A slanted blade fills little of the upright one, which holds most of a mesh it is inside.</summary>
    private readonly struct Slabs
    {
        private readonly CutPoint _u, _v, _n;
        private readonly double _u0, _u1, _v0, _v1, _n0, _n1;

        internal Slabs(in BladeSweep s)
        {
            var blade = (s.Tip0 - s.Base0) + (s.Tip1 - s.Base1); var motion = (s.Base1 - s.Base0) + (s.Tip1 - s.Tip0);
            _u = blade.Normalized;
            // The twist decides when the middle of the blade does not move.
            _n = CutPoint.Cross(_u, motion).Normalized;
            if (_n == default) _n = CutPoint.Cross(_u, s.Tip1 - s.Tip0).Normalized;
            _v = CutPoint.Cross(_n, _u);
            (_u0, _u1) = Extent(_u, s); (_v0, _v1) = Extent(_v, s); (_n0, _n1) = Extent(_n, s);
        }
        private static (double, double) Extent(CutPoint axis, in BladeSweep s)
        {
            double a = CutPoint.Dot(axis, s.Base0), b = CutPoint.Dot(axis, s.Tip0), c = CutPoint.Dot(axis, s.Base1), d = CutPoint.Dot(axis, s.Tip1);
            return (Math.Min(Math.Min(a, b), Math.Min(c, d)) - 1e-7, Math.Max(Math.Max(a, b), Math.Max(c, d)) + 1e-7);
        }
        internal bool Misses(CutPoint min, CutPoint max)
        {
            var center = (min + max) * .5; var half = (max - min) * .5;
            return Outside(_n, _n0, _n1, center, half) || Outside(_v, _v0, _v1, center, half) || Outside(_u, _u0, _u1, center, half);
        }
        private static bool Outside(CutPoint axis, double low, double high, CutPoint center, CutPoint half)
        {
            double middle = CutPoint.Dot(axis, center), reach = Math.Abs(axis.X) * half.X + Math.Abs(axis.Y) * half.Y + Math.Abs(axis.Z) * half.Z;
            return middle + reach < low || middle - reach > high;
        }
        internal bool Misses(double3 a, double3 b, double3 c) => Outside(_n, _n0, _n1, a, b, c) || Outside(_v, _v0, _v1, a, b, c) || Outside(_u, _u0, _u1, a, b, c);
        private static bool Outside(CutPoint axis, double low, double high, double3 a, double3 b, double3 c)
        {
            double x = axis.X * a.X + axis.Y * a.Y + axis.Z * a.Z, y = axis.X * b.X + axis.Y * b.Y + axis.Z * b.Z, z = axis.X * c.X + axis.Y * c.Y + axis.Z * c.Z;
            return x < low && y < low && z < low || x > high && y > high && z > high;
        }
    }

    private void Test(in BladeSweep strip, in Slabs slabs, CutPoint min, CutPoint max, int primitive, int vertex, int index, ref Hit? best)
    {
        var vertices = _primitives[primitive];
        double3 a = vertices[vertex], b = vertices[vertex + 1], c = vertices[vertex + 2];
        if (Math.Max(a.X, Math.Max(b.X, c.X)) < min.X || Math.Min(a.X, Math.Min(b.X, c.X)) > max.X
            || Math.Max(a.Y, Math.Max(b.Y, c.Y)) < min.Y || Math.Min(a.Y, Math.Min(b.Y, c.Y)) > max.Y
            || Math.Max(a.Z, Math.Max(b.Z, c.Z)) < min.Z || Math.Min(a.Z, Math.Min(b.Z, c.Z)) > max.Z || slabs.Misses(a, b, c)) return;
        var triangle = new CutTriangle(Point(a), Point(b), Point(c));
        if (!strip.TryHit(triangle, out var point, out double along, out double time)) return;
        // Ties are settled by place, so the answer does not depend on the order of the triangles.
        if (best is { } old && (time, along, point.X, point.Y, point.Z).CompareTo((old.Time, old.Along, old.Point.X, old.Point.Y, old.Point.Z)) >= 0) return;
        best = new(point, triangle.Normal, index, time, along);
    }

    private static (CutPoint Min, CutPoint Max) Bounds(in BladeSweep s)
    {
        var margin = new CutPoint(1e-7, 1e-7, 1e-7);
        return (CutPoint.Min(CutPoint.Min(s.Base0, s.Tip0), CutPoint.Min(s.Base1, s.Tip1)) - margin,
            CutPoint.Max(CutPoint.Max(s.Base0, s.Tip0), CutPoint.Max(s.Base1, s.Tip1)) + margin);
    }

    private static bool Overlap(CutPoint minA, CutPoint maxA, CutPoint minB, CutPoint maxB) =>
        minA.X <= maxB.X && maxA.X >= minB.X && minA.Y <= maxB.Y && maxA.Y >= minB.Y && minA.Z <= maxB.Z && maxA.Z >= minB.Z;

    private Built Build()
    {
        // Only the result is allocated; the rest is as large as the mesh and borrowed.
        var order = ArrayPool<(int Primitive, int Vertex)>.Shared.Rent(Triangles); int count = 0;
        var low = ArrayPool<CutPoint>.Shared.Rent(Triangles); var high = ArrayPool<CutPoint>.Shared.Rent(Triangles); var middle = ArrayPool<CutPoint>.Shared.Rent(Triangles);
        for (int p = 0; p < _primitives.Length; p++)
            for (int v = 0, end = _primitives[p]?.Length ?? 0; v + 2 < end; v += 3)
            {
                CutPoint a = Point(_primitives[p][v]), b = Point(_primitives[p][v + 1]), c = Point(_primitives[p][v + 2]);
                if (!a.Finite || !b.Finite || !c.Finite) continue;
                order[count] = (p, v);
                var lo = CutPoint.Min(a, CutPoint.Min(b, c)); var hi = CutPoint.Max(a, CutPoint.Max(b, c));
                low[count] = lo; high[count] = hi; middle[count++] = (lo + hi) * .5;
            }
        var ids = ArrayPool<int>.Shared.Rent(count); var keys = ArrayPool<double>.Shared.Rent(count);
        for (int i = 0; i < count; i++) ids[i] = i;
        // A node is split when it has more than a leaf, so a leaf has at least half of one.
        var nodes = ArrayPool<Node>.Shared.Rent(1 + 4 * (count / LeafTriangles + 1)); int used = 1;
        var work = new Stack<(int Node, int First, int Count)>();
        work.Push((0, 0, count));
        while (work.TryPop(out var item))
        {
            var min = new CutPoint(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity); var max = min * -1;
            var from = min; var to = max;
            for (int i = item.First; i < item.First + item.Count; i++)
            {
                min = CutPoint.Min(min, low[ids[i]]); max = CutPoint.Max(max, high[ids[i]]);
                from = CutPoint.Min(from, middle[ids[i]]); to = CutPoint.Max(to, middle[ids[i]]);
            }
            if (item.Count <= LeafTriangles) { nodes[item.Node] = new(min, max, item.First, item.Count); continue; }
            // Halving the sorted range keeps the depth at log2 of the count, within the search's fixed stack.
            var size = to - from;
            for (int i = item.First; i < item.First + item.Count; i++)
            {
                var m = middle[ids[i]];
                keys[i] = size.X >= size.Y && size.X >= size.Z ? m.X : size.Y >= size.Z ? m.Y : m.Z;
            }
            Array.Sort(keys, ids, item.First, item.Count);
            int child = used, half = item.Count / 2;
            nodes[item.Node] = new(min, max, child, 0);
            used += 2;
            work.Push((child, item.First, half)); work.Push((child + 1, item.First + half, item.Count - half));
        }
        var triangles = new (int, int)[count];
        for (int i = 0; i < count; i++) triangles[i] = order[ids[i]];
        var result = new Built(nodes.AsSpan(0, used).ToArray(), triangles);
        ArrayPool<(int, int)>.Shared.Return(order); ArrayPool<CutPoint>.Shared.Return(low); ArrayPool<CutPoint>.Shared.Return(high);
        ArrayPool<CutPoint>.Shared.Return(middle); ArrayPool<int>.Shared.Return(ids); ArrayPool<double>.Shared.Return(keys); ArrayPool<Node>.Shared.Return(nodes);
        return result;
    }

    private static CutPoint Point(double3 v) => new(v.X, v.Y, v.Z);
}
