using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// Expanding polytope: how far the wheel's inner cylinder must move to leave a shape's core once they overlap.
/// Only reached when the rounded tread is pushed through entirely (a teleport, a crash); stack memory, at most 48 points.
/// </summary>
internal static class Epa
{
    private const int MaxPoints = 48;
    private const int MaxFaces = 2 * MaxPoints;
    private const float Tolerance = 1e-4f;

    /// <summary>
    /// False when no tetrahedron around the origin could be built (a shape with no volume) or the polytope
    /// broke down. <paramref name="outward"/> leaves the difference (wheel minus shape): the wheel escapes along -outward.
    /// </summary>
    [SkipLocalsInit]
    public static bool Penetration(in ShapePair pair, in Simplex start, out Vector3 outward, out float depth,
        out Vector3 pointA, out Vector3 pointB)
    {
        outward = default;
        depth = 0;
        pointA = pointB = default;

        Span<Vector3> w = stackalloc Vector3[MaxPoints], a = stackalloc Vector3[MaxPoints], b = stackalloc Vector3[MaxPoints];
        int count = start.Count;
        for (int i = 0; i < count; i++)
        {
            w[i] = start.W(i);
            a[i] = start.A[i];
            b[i] = start.B[i];
        }
        if (!Grow(pair, ref count, w, a, b)) return false;

        Span<int> faces = stackalloc int[MaxFaces * 3];
        Span<Vector3> normals = stackalloc Vector3[MaxFaces];
        Span<float> distances = stackalloc float[MaxFaces];
        Span<int> horizon = stackalloc int[MaxFaces * 2];
        int faceCount = 0;
        Vector3 centre = (w[0] + w[1] + w[2] + w[3]) * 0.25f;
        if (!AddFace(0, 1, 2, w, centre, faces, normals, distances, ref faceCount)
            || !AddFace(0, 3, 1, w, centre, faces, normals, distances, ref faceCount)
            || !AddFace(0, 2, 3, w, centre, faces, normals, distances, ref faceCount)
            || !AddFace(1, 3, 2, w, centre, faces, normals, distances, ref faceCount))
            return false;

        while (true)
        {
            int bestFace = 0;
            for (int f = 1; f < faceCount; f++)
                if (distances[f] < distances[bestFace]) bestFace = f;
            Vector3 n = normals[bestFace];
            Vector3 sa = pair.WheelSupport(n), sb = pair.ShapeSupport(-n), sw = sa - sb;
            if (Vector3.Dot(sw, n) - distances[bestFace] <= Tolerance || count >= MaxPoints) break;

            int added = count++;
            w[added] = sw;
            a[added] = sa;
            b[added] = sb;

            // Remove the faces the new point sees; their edges seen once form the horizon.
            int edgeCount = 0;
            for (int f = 0; f < faceCount; f++)
            {
                if (Vector3.Dot(normals[f], sw - w[faces[3 * f]]) <= 0) continue;
                for (int e = 0; e < 3; e++)
                {
                    int from = faces[3 * f + e], to = faces[3 * f + (e + 1) % 3];
                    int twin = -1;
                    for (int h = 0; h < edgeCount; h++)
                        if (horizon[2 * h] == to && horizon[2 * h + 1] == from) { twin = h; break; }
                    if (twin >= 0)
                    {
                        edgeCount--;
                        horizon[2 * twin] = horizon[2 * edgeCount];
                        horizon[2 * twin + 1] = horizon[2 * edgeCount + 1];
                    }
                    else if (edgeCount < MaxFaces)
                    {
                        horizon[2 * edgeCount] = from;
                        horizon[2 * edgeCount + 1] = to;
                        edgeCount++;
                    }
                }
                faceCount--;
                faces[3 * f] = faces[3 * faceCount];
                faces[3 * f + 1] = faces[3 * faceCount + 1];
                faces[3 * f + 2] = faces[3 * faceCount + 2];
                normals[f] = normals[faceCount];
                distances[f] = distances[faceCount];
                f--;
            }
            if (edgeCount == 0 || faceCount + edgeCount > MaxFaces) break;
            for (int h = 0; h < edgeCount; h++)
                if (!AddFace(horizon[2 * h], horizon[2 * h + 1], added, w, centre, faces, normals, distances, ref faceCount))
                    return false;
        }

        // The nearest face left, which may not be the one chosen last if the loop stopped while rebuilding.
        if (faceCount == 0) return false;
        int best = 0;
        for (int i = 1; i < faceCount; i++)
            if (distances[i] < distances[best]) best = i;
        int i0 = faces[3 * best], i1 = faces[3 * best + 1], i2 = faces[3 * best + 2];
        Vector3 normal = normals[best];
        float distance = distances[best];
        Barycentric(w[i0], w[i1], w[i2], distance * normal, out float u, out float v, out float t);
        outward = normal;
        depth = MathF.Max(distance, 0);
        pointA = u * a[i0] + v * a[i1] + t * a[i2];
        pointB = u * b[i0] + v * b[i1] + t * b[i2];
        return float.IsFinite(depth) && float.IsFinite(pointA.X + pointA.Y + pointA.Z) && float.IsFinite(pointB.X + pointB.Y + pointB.Z);
    }

    /// <summary>Adds points along new directions until four span a volume.</summary>
    private static bool Grow(in ShapePair pair, ref int count, Span<Vector3> w, Span<Vector3> a, Span<Vector3> b)
    {
        ReadOnlySpan<Vector3> axes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];
        if (count == 0)
            Support(pair, Vector3.UnitX, w, a, b, ref count);
        if (count == 1)
        {
            foreach (var d in axes)
            {
                Support(pair, d, w, a, b, ref count);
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
                Support(pair, MathF.Cos(angle) * u + MathF.Sin(angle) * v, w, a, b, ref count);
                if (Vector3.Cross(w[2] - w[0], line).LengthSquared() <= 1e-12f) count = 2;
            }
            if (count < 3) return false;
        }
        if (count == 3)
        {
            Vector3 n = Vector3.Cross(w[1] - w[0], w[2] - w[0]);
            if (n.LengthSquared() <= 1e-20f) return false;
            n = Vector3.Normalize(n);
            Support(pair, n, w, a, b, ref count);
            if (MathF.Abs(Vector3.Dot(w[3] - w[0], n)) <= 1e-6f)
            {
                count = 3;
                Support(pair, -n, w, a, b, ref count);
                if (MathF.Abs(Vector3.Dot(w[3] - w[0], n)) <= 1e-6f) return false;
            }
        }
        // The origin must lie inside or on the tetrahedron, or EPA would grow away from it.
        Simplex test = default;
        for (int i = 0; i < 4; i++) test.Add(a[i], b[i]);
        return Gjk.Solve(ref test).LengthSquared() <= 1e-10f;
    }

    private static void Support(in ShapePair pair, Vector3 d, Span<Vector3> w, Span<Vector3> a, Span<Vector3> b, ref int count)
    {
        a[count] = pair.WheelSupport(d);
        b[count] = pair.ShapeSupport(-d);
        w[count] = a[count] - b[count];
        count++;
    }

    private static bool AddFace(int i0, int i1, int i2, Span<Vector3> w, Vector3 centre, Span<int> faces,
        Span<Vector3> normals, Span<float> distances, ref int faceCount)
    {
        Vector3 n = Vector3.Cross(w[i1] - w[i0], w[i2] - w[i0]);
        float length = n.Length();
        if (!(length > 1e-12f)) return false;
        n /= length;
        if (Vector3.Dot(n, w[i0] - centre) < 0)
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

    private static void Barycentric(Vector3 a, Vector3 b, Vector3 c, Vector3 p, out float u, out float v, out float w)
    {
        Vector3 v0 = b - a, v1 = c - a, v2 = p - a;
        float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1);
        float d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
        float denom = d00 * d11 - d01 * d01;
        if (!(MathF.Abs(denom) > 1e-30f))
        {
            u = 1;
            v = w = 0;
            return;
        }
        v = Math.Clamp((d11 * d20 - d01 * d21) / denom, 0, 1);
        w = Math.Clamp((d00 * d21 - d01 * d20) / denom, 0, 1 - v);
        u = 1 - v - w;
    }
}
