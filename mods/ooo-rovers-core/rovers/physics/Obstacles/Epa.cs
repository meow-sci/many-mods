using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// Expanding polytope: the least way out of the cores' difference (wheel minus shape) when they overlap. The shape is
/// a polytope or smooth, the inner cylinder curved only around its axle, so faces are added until the nearest one's
/// support stands within <see cref="Tolerance"/>: the way out is then as exact as the supports. Stack memory only.
/// </summary>
internal static class Epa
{
    private const int MaxPoints = 128;
    private const int MaxFaces = 2 * MaxPoints;
    /// <summary>A direction this close puts the depth within 1 um and, on the inner cylinder's curve, the normal within 0.2 degrees.</summary>
    private const float Tolerance = 1e-6f;

    /// <summary>
    /// The least way out, as <paramref name="normal"/> (the direction the wheel leaves along) and how far
    /// (<paramref name="depth"/>). <paramref name="hint"/> (or zero) is expanded first, which keeps the polytope small
    /// where the answer is. With <paramref name="from"/> set only faces whose normal lies within acos
    /// <paramref name="cone"/> of it count: <paramref name="local"/> and <paramref name="localDepth"/> are then the
    /// least way out among those (<paramref name="hasLocal"/>), searched only where the least way out is deeper than
    /// <paramref name="keepBeyond"/> and leaves the cone (else it is the least). <paramref name="globalToo"/> false
    /// skips the free one.
    /// False when no tetrahedron around the origin could be built or the polytope broke down.
    /// </summary>
    [SkipLocalsInit]
    public static bool WayOut(in ShapePair pair, in Simplex start, Vector3 hint, Vector3 from, float cone, bool globalToo, float keepBeyond,
        out Vector3 normal, out float depth, out Vector3 local, out float localDepth, out bool hasLocal)
    {
        normal = local = default;
        depth = localDepth = 0;
        hasLocal = false;

        Span<Vector3> w = stackalloc Vector3[MaxPoints];
        int count = start.Count;
        for (int i = 0; i < count; i++) w[i] = start.W(i);
        if (!Grow(pair, ref count, w)) return false;

        Span<int> faces = stackalloc int[MaxFaces * 3];
        Span<Vector3> normals = stackalloc Vector3[MaxFaces];
        Span<float> distances = stackalloc float[MaxFaces];
        Span<int> horizon = stackalloc int[MaxFaces * 2];
        int faceCount = 0;
        Vector3 centre = (w[0] + w[1] + w[2] + w[3]) * 0.25f;
        if (!AddFace(0, 1, 2, w, centre, faces, normals, distances, ref faceCount, true)
            || !AddFace(0, 3, 1, w, centre, faces, normals, distances, ref faceCount, true)
            || !AddFace(0, 2, 3, w, centre, faces, normals, distances, ref faceCount, true)
            || !AddFace(1, 3, 2, w, centre, faces, normals, distances, ref faceCount, true))
            return false;

        // Faces carry the difference's outward normal; the wheel leaves along its opposite.
        if (hint.LengthSquared() > 1e-20f
            && Expand(pair, -Vector3.Normalize(hint), w, ref count, centre, faces, normals, distances, horizon, ref faceCount) < 0)
            return false;

        bool restricted = from.LengthSquared() > 1e-20f;
        for (int phase = globalToo ? 0 : 1; phase < (restricted ? 2 : 1); phase++)
        {
            // Another way out is looked for only deeper than keepBeyond, and only when the least leaves the cone.
            if (phase == 1 && globalToo && (depth <= keepBeyond || Vector3.Dot(normal, from) >= cone))
            {
                local = normal;
                localDepth = depth;
                hasLocal = true;
                break;
            }
            int best;
            while (true)
            {
                best = Nearest(phase == 1, from, cone, normals, distances, faceCount);
                if (best < 0) break;
                int result = Expand(pair, normals[best], w, ref count, centre, faces, normals, distances, horizon, ref faceCount, distances[best], best);
                if (result < 0) return false;
                if (result == 0) break;
            }
            best = Nearest(phase == 1, from, cone, normals, distances, faceCount);
            if (best < 0) continue;
            if (phase == 0)
            {
                normal = -normals[best];
                depth = MathF.Max(distances[best], 0);
            }
            else
            {
                local = -normals[best];
                localDepth = MathF.Max(distances[best], 0);
                hasLocal = true;
            }
        }
        return float.IsFinite(depth + localDepth) && (!globalToo || normal != default);
    }

    /// <summary>The nearest face, or with <paramref name="restricted"/> the nearest whose way out lies within the cone; -1 for none.</summary>
    private static int Nearest(bool restricted, Vector3 from, float cone, ReadOnlySpan<Vector3> normals,
        ReadOnlySpan<float> distances, int faceCount)
    {
        int best = -1;
        for (int f = 0; f < faceCount; f++)
        {
            if (restricted && -Vector3.Dot(normals[f], from) < cone) continue;
            if (best < 0 || distances[f] < distances[best]) best = f;
        }
        return best;
    }

    /// <summary>
    /// Adds the support point along <paramref name="d"/> unless it stands within the tolerance of
    /// <paramref name="reached"/> (1 added; 0 converged, full, or a point the polytope cannot take; -1 broken).
    /// </summary>
    private static int Expand(in ShapePair pair, Vector3 d, Span<Vector3> w, ref int count, Vector3 centre, Span<int> faces,
        Span<Vector3> normals, Span<float> distances, Span<int> horizon, ref int faceCount, float reached = float.NegativeInfinity,
        int face = -1)
    {
        Vector3 sw = pair.WheelSupport(d) - pair.ShapeSupport(-d);
        if (Vector3.Dot(sw, d) - reached <= Tolerance || count >= MaxPoints) return 0;
        // The faces the new point sees, flooded from the face expanded (or the one it sees most) so they stay one
        // patch, and the patch's rim, the horizon. Nothing changes until both are known and the result is a closed
        // polytope again (its rim one loop, the origin inside), so a point rounding would break only ends the expansion.
        Span<bool> seen = stackalloc bool[MaxFaces];
        Span<int> stack = stackalloc int[MaxFaces];
        int top = -1;
        float most = 0;
        for (int f = 0; f < faceCount; f++)
        {
            seen[f] = false;
            float height = Vector3.Dot(normals[f], sw - w[faces[3 * f]]);
            if (height > most)
            {
                most = height;
                top = f;
            }
        }
        if (face >= 0) top = face;
        float slack = 1e-7f * MathF.Max(1, sw.Length());
        if (top < 0 || !(Vector3.Dot(normals[top], sw - w[faces[3 * top]]) > MathF.Max(slack, Tolerance))) return Refuse(face, Vector3.Dot(sw, d), distances);
        for (int i = 0; i < count; i++)
            if (Vector3.DistanceSquared(w[i], sw) <= 1e-18f) return Refuse(face, Vector3.Dot(sw, d), distances);
        int edgeCount = 0, seenCount = 1, depth = 0;
        seen[top] = true;
        stack[depth++] = top;
        while (depth > 0)
        {
            int f = stack[--depth];
            for (int e = 0; e < 3; e++)
            {
                int from = faces[3 * f + e], to = faces[3 * f + (e + 1) % 3];
                int next = -1;
                for (int g = 0; g < faceCount && next < 0; g++)
                    for (int k = 0; k < 3; k++)
                        if (faces[3 * g + k] == to && faces[3 * g + (k + 1) % 3] == from) { next = g; break; }
                if (next < 0) return Refuse(face, Vector3.Dot(sw, d), distances);
                if (seen[next]) continue;
                if (Vector3.Dot(normals[next], sw - w[faces[3 * next]]) > slack)
                {
                    seen[next] = true;
                    seenCount++;
                    stack[depth++] = next;
                    continue;
                }
                if (edgeCount >= MaxFaces) return Refuse(face, Vector3.Dot(sw, d), distances);
                horizon[2 * edgeCount] = from;
                horizon[2 * edgeCount + 1] = to;
                edgeCount++;
            }
        }
        // The rim must be one loop, each corner left once, or the patch was not a disc.
        int at = horizon[1], steps = 1;
        while (at != horizon[0] && steps <= edgeCount)
        {
            int h = 0;
            while (h < edgeCount && horizon[2 * h] != at) h++;
            if (h == edgeCount) return Refuse(face, Vector3.Dot(sw, d), distances);
            at = horizon[2 * h + 1];
            steps++;
        }
        if (steps != edgeCount) return Refuse(face, Vector3.Dot(sw, d), distances);
        if (edgeCount < 3 || faceCount - seenCount + edgeCount > MaxFaces) return Refuse(face, Vector3.Dot(sw, d), distances);
        int added = count;
        w[added] = sw;
        // Every new face must keep the origin inside, else rounding has bent the polytope.
        for (int h = 0; h < edgeCount; h++)
        {
            Vector3 n = Vector3.Cross(w[horizon[2 * h + 1]] - w[horizon[2 * h]], sw - w[horizon[2 * h]]);
            float length = n.Length();
            if (!(length > 1e-12f) || Vector3.Dot(n, sw) < -slack * length) return Refuse(face, Vector3.Dot(sw, d), distances);
        }
        count++;
        int kept = 0;
        for (int f = 0; f < faceCount; f++)
        {
            if (seen[f]) continue;
            faces[3 * kept] = faces[3 * f];
            faces[3 * kept + 1] = faces[3 * f + 1];
            faces[3 * kept + 2] = faces[3 * f + 2];
            normals[kept] = normals[f];
            distances[kept] = distances[f];
            kept++;
        }
        faceCount = kept;
        for (int h = 0; h < edgeCount; h++)
            if (!AddFace(horizon[2 * h], horizon[2 * h + 1], added, w, centre, faces, normals, distances, ref faceCount))
                return -1;
        return 1;
    }

    /// <summary>Adds points along new directions until four span a volume.</summary>
    private static bool Grow(in ShapePair pair, ref int count, Span<Vector3> w)
    {
        ReadOnlySpan<Vector3> axes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        if (count == 0)
            Support(pair, Vector3.UnitX, w, ref count);
        if (count == 1)
        {
            foreach (var d in axes)
            {
                Support(pair, d, w, ref count);
                if ((w[1] - w[0]).LengthSquared() > 1e-12f) break;
                count = 1;
            }
            if (count < 2) return false;
        }
        if (count == 2)
        {
            Vector3 line = Vector3.Normalize(w[1] - w[0]);
            Vector3 helper = MathF.Abs(line.X) < 0.6f ? Vector3.UnitX : Vector3.UnitY;
            Vector3 u = Vector3.Normalize(Vector3.Cross(line, helper)), v = Vector3.Cross(line, u);
            for (int k = 0; k < 6 && count == 2; k++)
            {
                float angle = k * MathF.PI / 3;
                Support(pair, MathF.Cos(angle) * u + MathF.Sin(angle) * v, w, ref count);
                if (Vector3.Cross(w[2] - w[0], line).LengthSquared() <= 1e-12f) count = 2;
            }
            if (count < 3) return false;
        }
        if (count == 3)
        {
            Vector3 n = Vector3.Cross(w[1] - w[0], w[2] - w[0]);
            if (n.LengthSquared() <= 1e-20f) return false;
            n = Vector3.Normalize(n);
            Support(pair, n, w, ref count);
            if (MathF.Abs(Vector3.Dot(w[3] - w[0], n)) <= 1e-6f)
            {
                count = 3;
                Support(pair, -n, w, ref count);
                if (MathF.Abs(Vector3.Dot(w[3] - w[0], n)) <= 1e-6f) return false;
            }
        }
        // The origin must lie inside or on the tetrahedron, or EPA would grow away from it.
        Simplex test = default;
        for (int i = 0; i < 4; i++) test.Add(w[i], Vector3.Zero);
        return Gjk.Solve(ref test).LengthSquared() <= 1e-10f;
    }

    private static void Support(in ShapePair pair, Vector3 d, Span<Vector3> w, ref int count)
    {
        w[count] = pair.WheelSupport(d) - pair.ShapeSupport(-d);
        count++;
    }

    /// <summary>
    /// A point the polytope cannot take: the face expanded keeps the clearance measured along its own normal, exact
    /// for that direction, so it is not taken for nearer than it is (1); nothing changes for the hint (0).
    /// </summary>
    private static int Refuse(int face, float clearance, Span<float> distances)
    {
        if (face < 0) return 0;
        distances[face] = clearance;
        return 1;
    }

    private static bool AddFace(int i0, int i1, int i2, Span<Vector3> w, Vector3 centre, Span<int> faces,
        Span<Vector3> normals, Span<float> distances, ref int faceCount, bool orient = false)
    {
        Vector3 n = Vector3.Cross(w[i1] - w[i0], w[i2] - w[i0]);
        float length = n.Length();
        if (!(length > 1e-12f)) return false;
        n /= length;
        // Only the first four are turned by the centre; the rest are wound from their horizon edge, which stays right
        // however near the centre a face passes.
        if (orient && Vector3.Dot(n, w[i0] - centre) < 0)
        {
            n = -n;
            (i1, i2) = (i2, i1);
        }
        faces[3 * faceCount] = i0;
        faces[3 * faceCount + 1] = i1;
        faces[3 * faceCount + 2] = i2;
        normals[faceCount] = n;
        distances[faceCount] = Vector3.Dot(n, w[i0]);
        faceCount++;
        return true;
    }
}
