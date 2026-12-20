using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// The wheel's inner cylinder against one shape, in the shape's axes with the wheel hub at the origin, so every
/// number stays near the wheel's size. Spheres and capsules are a point and a segment here, grown by <see cref="Rounding"/>.
/// A point query is the same pair with a cylinder of no size at <see cref="Offset"/>.
/// </summary>
internal struct ShapePair
{
    public Vector3 Axle;
    public float CoreRadius, CoreHalfWidth;
    public Vector3 Offset;

    public ShapeKind Kind;
    public Vector3 Centre;
    public Vector3 Half;
    public float Rounding;
    public Vector3[] Vertices;
    public float[] X, Y, Z;
    public int First, Count;
    /// <summary>A box before it was cut down to the wheel's surroundings.</summary>
    public Vector3 WholeCentre, WholeHalf;
    /// <summary>
    /// The inner cylinder grown by a ball of this radius (0: not). Every direction's clearance drops by the same
    /// amount, so cores just apart overlap and the way out is still their separating direction.
    /// </summary>
    public float Grow;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Vector3 WheelSupport(Vector3 d)
    {
        float along = Vector3.Dot(d, Axle);
        Vector3 across = d - along * Axle;
        // Nearly along the axle, what is left of d is mostly rounding; once more takes out its part along the axle.
        across -= Vector3.Dot(across, Axle) * Axle;
        float acrossLength = across.Length();
        Vector3 p = Offset;
        if (acrossLength > 1e-7f * MathF.Abs(along)) p += across * (CoreRadius / acrossLength);
        if (along > 0) p += CoreHalfWidth * Axle;
        else if (along < 0) p -= CoreHalfWidth * Axle;
        if (Grow > 0)
        {
            float length = d.Length();
            if (length > 0) p += Grow / length * d;
        }
        return p;
    }

    /// <summary>The farthest point of the shape's core along <paramref name="d"/>; vertices are preferred on ties.</summary>
    public readonly Vector3 ShapeSupport(Vector3 d)
    {
        switch (Kind)
        {
            case ShapeKind.Sphere:
                return Centre;
            case ShapeKind.Capsule:
                return Centre + new Vector3(0, d.Y >= 0 ? Half.Y : -Half.Y, 0);
            case ShapeKind.Box:
                return Centre + new Vector3(d.X >= 0 ? Half.X : -Half.X, d.Y >= 0 ? Half.Y : -Half.Y, d.Z >= 0 ? Half.Z : -Half.Z);
            case ShapeKind.Cylinder:
            {
                float radial = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
                Vector3 p = new(0, d.Y >= 0 ? Half.Y : -Half.Y, 0);
                if (radial > 1e-12f)
                {
                    float scale = Half.X / radial;
                    p.X = d.X * scale;
                    p.Z = d.Z * scale;
                }
                return Centre + p;
            }
            default:
                SearchCount.Supports++;
                return Centre + Vertices[First + Farthest(d)];
        }
    }

    /// <summary>Index (from <see cref="First"/>) of the hull vertex farthest along d, counted as a support.</summary>
    public readonly int FarthestVertex(Vector3 d)
    {
        SearchCount.Supports++;
        return Farthest(d);
    }

    /// <summary>
    /// Index of the hull vertex farthest along d, the first of equals. Several vertices at a time from the x, y, z rows;
    /// every dot is summed in the same order as the scalar rest, so the answer does not depend on the vector width.
    /// </summary>
    private readonly int Farthest(Vector3 d)
    {
        ReadOnlySpan<float> x = X.AsSpan(First, Count), y = Y.AsSpan(First, Count), z = Z.AsSpan(First, Count);
        int n = x.Length, i = 0, best = 0;
        float bestDot = float.NegativeInfinity;
        int width = Vector<float>.Count;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Vector<float> dx = new(d.X), dy = new(d.Y), dz = new(d.Z);
            Vector<float> top = new(float.NegativeInfinity);
            Vector<int> at = Vector<int>.Zero, lane = Vector<int>.Indices, step = new(width);
            for (; i + width <= n; i += width)
            {
                Vector<float> dot = new Vector<float>(x[i..]) * dx + new Vector<float>(y[i..]) * dy + new Vector<float>(z[i..]) * dz;
                Vector<int> better = Vector.GreaterThan(dot, top);
                top = Vector.ConditionalSelect(better, dot, top);
                at = Vector.ConditionalSelect(better, lane, at);
                lane += step;
            }
            for (int k = 0; k < width; k++)
            {
                if (top[k] > bestDot || (top[k] == bestDot && at[k] < best))
                {
                    bestDot = top[k];
                    best = at[k];
                }
            }
        }
        for (; i < n; i++)
        {
            float dot = x[i] * d.X + y[i] * d.Y + z[i] * d.Z;
            if (dot > bestDot)
            {
                bestDot = dot;
                best = i;
            }
        }
        return best;
    }
}

[InlineArray(4)]
internal struct Vector3x4
{
    private Vector3 _element;
}

[InlineArray(4)]
internal struct Floatx4
{
    private float _element;
}

/// <summary>Up to four points of the Minkowski difference (wheel minus shape), kept as the points they came from.</summary>
internal struct Simplex
{
    public Vector3x4 A, B;
    public Floatx4 Weight;
    public int Count;

    /// <summary>Point <paramref name="i"/> of the difference, the same subtraction the search made.</summary>
    public readonly Vector3 W(int i) => A[i] - B[i];

    public void Add(Vector3 a, Vector3 b)
    {
        A[Count] = a;
        B[Count] = b;
        Count++;
    }

    public readonly Vector3 PointA()
    {
        Vector3 p = default;
        for (int i = 0; i < Count; i++) p += Weight[i] * A[i];
        return p;
    }

    public readonly Vector3 PointB()
    {
        Vector3 p = default;
        for (int i = 0; i < Count; i++) p += Weight[i] * B[i];
        return p;
    }
}

internal struct GjkResult
{
    /// <summary>Closest point of the difference to the origin: from the shape's core to the wheel's.</summary>
    public Vector3 V;
    public Vector3 PointA, PointB;
    /// <summary>|V| and its direction.</summary>
    public float Distance;
    public Vector3 Normal;
    /// <summary>A distance the cores are certainly apart by (the support plane's), at most |V|.</summary>
    public float Lower;
    public int Iterations;
    /// <summary>The cores touch or overlap; <see cref="V"/> is then not a direction.</summary>
    public bool Overlap;
    /// <summary>The search stopped early: the cores are farther apart than asked about, by at least <see cref="Lower"/>.</summary>
    public bool Apart;
}

/// <summary>
/// Gilbert-Johnson-Keerthi distance between the wheel's inner cylinder and a shape's core, with Ericson's
/// closest-point-on-simplex regions. Stops on a relative gap of 1e-5, on no progress, or after 32 iterations.
/// </summary>
internal static class Gjk
{
    public const int MaxIterations = 32;
    private const float RelativeGap = 1e-5f;
    private const float OverlapSquared = 1e-12f;

    /// <summary>
    /// Distance between the cores, searched from direction <paramref name="start"/> (any direction works; a good one
    /// saves iterations). Stops early, with <see cref="GjkResult.Apart"/>, once the cores are surely farther apart than
    /// <paramref name="apart"/>.
    /// </summary>
    public static GjkResult Distance(in ShapePair pair, Vector3 start, out Simplex simplex, float apart = float.MaxValue)
    {
        simplex = default;
        Vector3 v = start;
        if (!(v.LengthSquared() > 1e-20f)) v = Vector3.UnitY;
        var result = new GjkResult();
        float lower = 0;
        bool fromSimplex = false;
        int iteration = 0;
        while (true)
        {
            iteration++;
            Vector3 a = pair.WheelSupport(-v), b = pair.ShapeSupport(v);
            Vector3 w = a - b;
            float vv = Vector3.Dot(v, v), vw = Vector3.Dot(v, w);
            if (vw > 0) lower = MathF.Max(lower, vw / MathF.Sqrt(vv));
            if (lower > apart)
            {
                result.Apart = true;
                if (simplex.Count == 0) simplex.Add(a, b);
                v = Solve(ref simplex);
                break;
            }
            if (fromSimplex && (vv - vw <= RelativeGap * vv || Contains(simplex, w))) break;

            Simplex previous = simplex;
            simplex.Add(a, b);
            Vector3 next = Solve(ref simplex);
            float nn = Vector3.Dot(next, next);
            if (fromSimplex && nn >= vv && vv - vw > 1e-3f * vv)
            {
                // A sliver of nearly equal points lost the progress to rounding, though w is clearly closer:
                // start again from the closest point found, which with w makes a clean segment.
                simplex = previous;
                Vector3 pa = simplex.PointA(), pb = simplex.PointB();
                simplex = default;
                simplex.Add(pa, pb);
                simplex.Add(a, b);
                next = Solve(ref simplex);
                nn = Vector3.Dot(next, next);
            }
            if (simplex.Count == 4 || nn <= OverlapSquared)
            {
                result.Overlap = true;
                v = next;
                break;
            }
            if (fromSimplex && nn >= vv)
            {
                simplex = previous;   // rounding stopped the progress: keep the better simplex
                break;
            }
            v = next;
            fromSimplex = true;
            if (iteration >= MaxIterations) break;
        }
        result.V = v;
        if (!result.Overlap)
        {
            result.Distance = v.Length();
            result.Normal = v / result.Distance;
        }
        result.PointA = simplex.PointA();
        // From the wheel's side: its points are near the hub, so the weights cost no precision there.
        result.PointB = result.Overlap ? simplex.PointB() : result.PointA - v;
        result.Lower = result.Overlap ? 0 : result.Apart ? lower : MathF.Min(lower, result.Distance);
        result.Iterations = iteration;
        SearchCount.Searches++;
        return result;
    }

    private static bool Contains(in Simplex s, Vector3 w)
    {
        for (int i = 0; i < s.Count; i++)
            if (Vector3.DistanceSquared(s.W(i), w) <= 1e-14f) return true;
        return false;
    }

    /// <summary>Closest point of the simplex to the origin; keeps only the points that span it and sets their weights.</summary>
    internal static Vector3 Solve(ref Simplex s)
    {
        switch (s.Count)
        {
            case 1:
                s.Weight[0] = 1;
                return s.W(0);
            case 2:
                return Segment(ref s);
            case 3:
                // In place: every write takes a slot at or below the one it reads, after that one is read.
                return Triangle(s, 0, 1, 2, ref s);
            default:
                return Tetrahedron(ref s);
        }
    }

    private static Vector3 Segment(ref Simplex s)
    {
        Vector3 w0 = s.W(0), e = s.W(1) - w0;
        float ee = Vector3.Dot(e, e);
        float t = ee > 0 ? -Vector3.Dot(w0, e) / ee : 0;
        if (t <= 0)
        {
            Keep(ref s, 0);
            return s.W(0);
        }
        if (t >= 1)
        {
            Keep(ref s, 1);
            return s.W(0);
        }
        s.Weight[0] = 1 - t;
        s.Weight[1] = t;
        return w0 + t * e;
    }

    private static void Keep(ref Simplex s, int i)
    {
        s.A[0] = s.A[i];
        s.B[0] = s.B[i];
        s.Weight[0] = 1;
        s.Count = 1;
    }

    private static void Set(ref Simplex r, in Simplex s, int slot, int i, float weight)
    {
        r.A[slot] = s.A[i];
        r.B[slot] = s.B[i];
        r.Weight[slot] = weight;
    }

    /// <summary>Ericson's closest point on triangle (i, j, k) to the origin, written to <paramref name="r"/>.</summary>
    private static Vector3 Triangle(in Simplex s, int i, int j, int k, ref Simplex r)
    {
        Vector3 a = s.W(i), b = s.W(j), c = s.W(k);
        Vector3 ab = b - a, ac = c - a;
        float d1 = -Vector3.Dot(ab, a), d2 = -Vector3.Dot(ac, a);
        if (d1 <= 0 && d2 <= 0) return Vertex(ref r, s, i);
        float d3 = -Vector3.Dot(ab, b), d4 = -Vector3.Dot(ac, b);
        if (d3 >= 0 && d4 <= d3) return Vertex(ref r, s, j);
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return Edge(ref r, s, i, j, d1 / (d1 - d3));
        float d5 = -Vector3.Dot(ab, c), d6 = -Vector3.Dot(ac, c);
        if (d6 >= 0 && d5 <= d6) return Vertex(ref r, s, k);
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return Edge(ref r, s, i, k, d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return Edge(ref r, s, j, k, (d4 - d3) / (d4 - d3 + (d5 - d6)));
        float sum = va + vb + vc;
        if (!(sum > 1e-30f))
        {
            // A sliver: the nearest of its edges is as good and does not divide by nothing.
            Simplex e1 = default, e2 = default, e3 = default;
            Vector3 p1 = EdgeOf(ref e1, s, i, j), p2 = EdgeOf(ref e2, s, i, k), p3 = EdgeOf(ref e3, s, j, k);
            float l1 = p1.LengthSquared(), l2 = p2.LengthSquared(), l3 = p3.LengthSquared();
            if (l1 <= l2 && l1 <= l3) { r = e1; return p1; }
            if (l2 <= l3) { r = e2; return p2; }
            r = e3;
            return p3;
        }
        float v = vb / sum, w = vc / sum;
        Set(ref r, s, 0, i, 1 - v - w);
        Set(ref r, s, 1, j, v);
        Set(ref r, s, 2, k, w);
        r.Count = 3;
        // The weights lose digits when the corners are far apart (a floor's), the plane through them does not,
        // unless the triangle is a sliver, whose plane is the uncertain one.
        Vector3 n = Vector3.Cross(ab, ac);
        float nn = Vector3.Dot(n, n);
        if (nn > 1e-4f * Vector3.Dot(ab, ab) * Vector3.Dot(ac, ac)) return Vector3.Dot(n, a) / nn * n;
        return a + v * ab + w * ac;
    }

    private static Vector3 EdgeOf(ref Simplex r, in Simplex s, int i, int j)
    {
        Vector3 a = s.W(i), e = s.W(j) - a;
        float ee = Vector3.Dot(e, e);
        float t = ee > 0 ? Math.Clamp(-Vector3.Dot(a, e) / ee, 0, 1) : 0;
        return Edge(ref r, s, i, j, t);
    }

    private static Vector3 Vertex(ref Simplex r, in Simplex s, int i)
    {
        Vector3 point = s.W(i);
        Set(ref r, s, 0, i, 1);
        r.Count = 1;
        return point;
    }

    private static Vector3 Edge(ref Simplex r, in Simplex s, int i, int j, float t)
    {
        // Before the writes: r may be s itself.
        Vector3 a = s.W(i), point = a + t * (s.W(j) - a);
        Set(ref r, s, 0, i, 1 - t);
        Set(ref r, s, 1, j, t);
        r.Count = 2;
        return point;
    }

    /// <summary>
    /// Origin inside: count stays 4. Otherwise the nearest face the origin is outside of. A flat tetrahedron
    /// cannot tell inside from outside, so all its faces are tried.
    /// </summary>
    private static Vector3 Tetrahedron(ref Simplex s)
    {
        Simplex source = s;
        Vector3 a = s.W(0), b = s.W(1), c = s.W(2), d = s.W(3);
        float volume = Vector3.Dot(Vector3.Cross(b - a, c - a), d - a);
        float scale = MathF.Max(MathF.Max((b - a).LengthSquared(), (c - a).LengthSquared()), (d - a).LengthSquared());
        bool flat = MathF.Abs(volume) <= 1e-6f * scale * MathF.Sqrt(scale);

        bool any = false;
        float best = float.MaxValue;
        Vector3 bestPoint = default;
        Simplex candidate = default;
        // Faces with the vertex opposite each.
        ReadOnlySpan<int> faces = [0, 1, 2, 3, 0, 2, 3, 1, 0, 3, 1, 2, 1, 3, 2, 0];
        for (int f = 0; f < 16; f += 4)
        {
            int i = faces[f], j = faces[f + 1], k = faces[f + 2], o = faces[f + 3];
            if (!flat && !Outside(source.W(i), source.W(j), source.W(k), source.W(o))) continue;
            any = true;
            Vector3 p = Triangle(source, i, j, k, ref candidate);
            float l = p.LengthSquared();
            if (l < best)
            {
                best = l;
                bestPoint = p;
                s = candidate;
            }
        }
        if (!any)
        {
            s = source;
            s.Weight[0] = s.Weight[1] = s.Weight[2] = s.Weight[3] = 0.25f;
            return Vector3.Zero;
        }
        return bestPoint;
    }

    private static bool Outside(Vector3 a, Vector3 b, Vector3 c, Vector3 opposite)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        float origin = -Vector3.Dot(n, a), other = Vector3.Dot(n, opposite - a);
        return origin * other < 0;
    }
}

/// <summary>
/// How many searches and hull supports the contact code ran, for the tests that hold its cost by counts rather than
/// time. Only read by tests; it changes no result.
/// </summary>
internal static class SearchCount
{
    public static long Searches, Supports;
}
