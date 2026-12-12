using System.Numerics;
using System.Runtime.InteropServices;
using BepuPhysics.Collidables;
using BepuUtilities.Memory;

namespace Purr2D2.Slicing;

/// <summary>Positions and triangles of a small convex mesh around a fragment.</summary>
internal readonly record struct SliceHull(Vector3[] Points, int[] Triangles);

/// <summary>
/// Collision hull of a fragment from its outermost points in about 500 directions. The expensive part is linear
/// in the number of vertices, and the game later builds its own collider from a small mesh. Anything too flat for a
/// hull collides as a box.
/// </summary>
internal static class SliceColliderGeometry
{
    private static readonly Vector3[] Directions = MakeDirections(240);

    /// <param name="vertices">Interleaved vertices that start with their position.</param>
    internal static SliceHull Build(IReadOnlyList<ReadOnlyMemory<float>> vertices, int stride, CancellationToken cancel = default)
    {
        int count = vertices.Sum(v => v.Length / stride), width = Vector<float>.Count, padded = (count + width - 1) / width * width;
        var x = new float[padded]; var y = new float[padded]; var z = new float[padded]; int next = 0;
        foreach (var block in vertices)
            for (var rest = block.Span; rest.Length >= stride; rest = rest[stride..])
            { x[next] = rest[0]; y[next] = rest[1]; z[next++] = rest[2]; }
        if (count == 0) return Box(new(-.01f), new(.01f));
        x.AsSpan(count).Fill(x[0]); y.AsSpan(count).Fill(y[0]); z.AsSpan(count).Fill(z[0]);
        var min = new Vector3(Minimum(x), Minimum(y), Minimum(z)); var max = new Vector3(Maximum(x), Maximum(y), Maximum(z));
        var size = max - min; float largest = Math.Max(size.X, Math.Max(size.Y, size.Z)), least = Math.Max(5e-4f, largest * 1e-3f);
        if (size.X < least || size.Y < least || size.Z < least) return Box(min, max, least);
        cancel.ThrowIfCancellationRequested();
        // Directions spread evenly over the shape after scaling it to a cube; its corners are the same either way.
        var chosen = new HashSet<Vector3>(); var xs = MemoryMarshal.Cast<float, Vector<float>>(x);
        var ys = MemoryMarshal.Cast<float, Vector<float>>(y); var zs = MemoryMarshal.Cast<float, Vector<float>>(z);
        foreach (var direction in Directions) // Each finds the outermost points at both of its ends.
        {
            var dx = new Vector<float>(direction.X / size.X); var dy = new Vector<float>(direction.Y / size.Y); var dz = new Vector<float>(direction.Z / size.Z);
            var highest = new Vector<float>(float.NegativeInfinity); var lowest = new Vector<float>(float.PositiveInfinity); var highestAt = Vector<int>.Zero; var lowestAt = highestAt;
            for (int i = 0; i < xs.Length; i++)
            {
                var along = xs[i] * dx + ys[i] * dy + zs[i] * dz; var index = new Vector<int>(i);
                var more = Vector.GreaterThan(along, highest); highest = Vector.ConditionalSelect(more, along, highest); highestAt = Vector.ConditionalSelect(more, index, highestAt);
                var less = Vector.LessThan(along, lowest); lowest = Vector.ConditionalSelect(less, along, lowest); lowestAt = Vector.ConditionalSelect(less, index, lowestAt);
            }
            int high = 0, low = 0;
            for (int i = 1; i < width; i++) { if (highest[i] > highest[high]) high = i; if (lowest[i] < lowest[low]) low = i; }
            high += highestAt[high] * width; low += lowestAt[low] * width;
            chosen.Add(new(x[high], y[high], z[high])); chosen.Add(new(x[low], y[low], z[low]));
        }
        // The library loses corners of some shapes with nearly coplanar sides. Moving the points a little gets around
        // that, and so does leaving some out; what it finally builds must still contain all of them.
        var points = chosen.ToArray(); float tolerance = largest * .004f;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            cancel.ThrowIfCancellationRequested();
            var tried = attempt == 0 ? points : Vary(points, size * (attempt * 3e-4f), attempt < 4 ? 1 : 2);
            try { if (tried.Length > 3 && TryHull(tried, points, tolerance, out var hull)) return hull; }
            catch (Exception error) when (error is not OutOfMemoryException) { } // It asserts on some others.
        }
        return Box(min, max, least);
    }

    private static Vector3[] Vary(Vector3[] points, Vector3 distance, int step)
    {
        var result = new Vector3[(points.Length + step - 1) / step]; var random = new Random(points.Length);
        for (int i = 0; i < result.Length; i++)
            result[i] = points[i * step] + distance * new Vector3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f);
        return result;
    }

    private static bool TryHull(Vector3[] points, Vector3[] contained, float tolerance, out SliceHull result)
    {
        result = default;
        using var pool = new BufferPool();
        ConvexHullHelper.ComputeHull(points, pool, out var hull);
        Vector3[] corners; int[] triangles;
        try { if (!Contains(hull, points, default, contained, tolerance)) return false; (corners, triangles) = Triangles(hull, points); }
        finally { hull.Dispose(pool); }
        // The game repeats the construction on this mesh, moved to its centre.
        var middle = (corners.Aggregate(Vector3.Min) + corners.Aggregate(Vector3.Max)) * .5f;
        var moved = Array.ConvertAll(corners, p => p - middle);
        ConvexHullHelper.ComputeHull(moved, pool, out var again);
        try { if (!Contains(again, moved, middle, contained, tolerance)) return false; }
        finally { again.Dispose(pool); }
        if (!ConvexHullHelper.CreateShape(moved, pool, out _, out var shape)) return false;
        shape.Dispose(pool); result = new(corners, triangles);
        return true;
    }

    private static bool Contains(in HullData hull, Vector3[] points, Vector3 offset, Vector3[] contained, float tolerance)
    {
        if (hull.FaceStartIndices.Length < 4) return false;
        var inside = Vector3.Zero;
        foreach (var p in points) inside += p;
        inside /= points.Length;
        for (int i = 0; i < hull.FaceStartIndices.Length; i++)
        {
            hull.GetFace(i, out var face); var normal = Vector3.Zero; var first = points[face[0]];
            for (int j = 2; j < face.VertexCount; j++) normal += Vector3.Cross(points[face[j - 1]] - first, points[face[j]] - first);
            float length = normal.Length();
            if (!(length > tolerance * tolerance * 1e-3f)) continue; // A sliver has no reliable direction.
            normal /= Vector3.Dot(first - inside, normal) < 0 ? -length : length; float limit = Vector3.Dot(first + offset, normal) + tolerance;
            foreach (var p in contained) if (Vector3.Dot(p, normal) > limit) return false;
        }
        return true;
    }

    private static (Vector3[] Corners, int[] Triangles) Triangles(in HullData hull, Vector3[] points)
    {
        var used = new Dictionary<int, int>(); var kept = new List<Vector3>(); var triangles = new List<int>();
        for (int i = 0; i < hull.FaceStartIndices.Length; i++)
        {
            hull.GetFace(i, out var face); int first = Keep(face[0]);
            for (int j = 2; j < face.VertexCount; j++)
            {
                int second = Keep(face[j - 1]), third = Keep(face[j]);
                triangles.Add(first); triangles.Add(second); triangles.Add(third);
            }
        }
        // Outwards, one by one: the library also turns some narrow faces around.
        var inside = kept.Aggregate(Vector3.Add) / kept.Count;
        for (int i = 0; i < triangles.Count; i += 3)
        {
            var a = kept[triangles[i]];
            if (Vector3.Dot(a - inside, Vector3.Cross(kept[triangles[i + 1]] - a, kept[triangles[i + 2]] - a)) < 0)
                (triangles[i], triangles[i + 1]) = (triangles[i + 1], triangles[i]);
        }
        return (kept.ToArray(), triangles.ToArray());

        int Keep(int index)
        {
            if (!used.TryGetValue(index, out int id)) { used.Add(index, id = kept.Count); kept.Add(points[index]); }
            return id;
        }
    }

    private static SliceHull Box(Vector3 min, Vector3 max, float least = 1e-3f)
    {
        var center = (min + max) * .5f; var half = Vector3.Max(max - min, new(Math.Max(least, 1e-3f))) * .5f;
        var points = new Vector3[8];
        for (int i = 0; i < 8; i++) points[i] = center + half * new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1);
        return new(points, [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5]);
    }

    private static float Minimum(float[] values) { float m = values[0]; foreach (float v in values) m = Math.Min(m, v); return m; }
    private static float Maximum(float[] values) { float m = values[0]; foreach (float v in values) m = Math.Max(m, v); return m; }

    private static Vector3[] MakeDirections(int count)
    {
        var result = new List<Vector3> { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
        for (int i = 0; i < 4; i++) result.Add(new((i & 1) * 2 - 1, (i >> 1) * 2 - 1, 1));
        for (int i = 0; i < count; i++)
        {
            double height = 1 - (i + .5) / count, radius = Math.Sqrt(1 - height * height), angle = i * Math.PI * (3 - Math.Sqrt(5));
            result.Add(new((float)(Math.Cos(angle) * radius), (float)(Math.Sin(angle) * radius), (float)height));
        }
        return result.ToArray();
    }
}
