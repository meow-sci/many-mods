using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>Where a wheel touches a shape. <see cref="Point"/> is on the shape's surface, <see cref="Normal"/> points toward the wheel.</summary>
public struct WheelHit
{
    public int Obstacle;
    public Vector3 Point, Normal;
    public float Depth;
}

/// <summary>
/// Wheels against solid shapes (docs/rovers/physics.md, "Obstacles"): the wheel is a cylinder of radius R - m and
/// half width b/2 - m grown by a ball of radius m. Everything is measured in the shape's axes with the hub at the
/// origin, so a floor hundreds of metres long is as exact as a pebble.
/// </summary>
public static class WheelContact
{
    /// <summary>Axle within this angle of a face: the wheel stands on it along a line and gets two contacts.</summary>
    private static readonly float FlatSine = MathF.Sin(10 * MathF.PI / 180);
    /// <summary>Below this angle both contacts count fully; between the two the shallower one fades out.</summary>
    private static readonly float EvenSine = MathF.Sin(5 * MathF.PI / 180);
    private const float TouchTolerance = 1e-4f;

    private readonly struct Tread
    {
        public readonly float Rounding, CoreRadius, CoreHalfWidth, Reach;

        public Tread(WheelSpec wheel)
        {
            Rounding = MathF.Min(0.25f * wheel.Radius, 0.45f * wheel.Width);
            CoreRadius = MathF.Max(wheel.Radius - Rounding, 0);
            CoreHalfWidth = MathF.Max(0.5f * wheel.Width - Rounding, 0);
            Reach = MathF.Sqrt(CoreRadius * CoreRadius + CoreHalfWidth * CoreHalfWidth);
        }
    }

    /// <summary>
    /// Contacts of the wheel with the candidate obstacles: one per obstacle, two where the wheel stands on a face
    /// (ordered along the axle, the end toward -axle first). When <paramref name="hits"/> is full, the deepest are kept.
    /// </summary>
    public static int Find(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet obstacles, ReadOnlySpan<int> candidates,
        Span<WheelHit> hits)
    {
        if (!Usable(hub, ref axle) || hits.Length == 0) return 0;
        var tread = new Tread(wheel);
        float reach = 3 * tread.Reach + 2 * tread.Rounding;
        int count = 0;
        Span<WheelHit> found = stackalloc WheelHit[2];
        foreach (int index in candidates)
        {
            if ((uint)index >= (uint)obstacles.Count) continue;
            ref ConvexShape shape = ref obstacles[index];
            if (!Prepare(tread, hub, axle, obstacles, index, Vector3.Zero, reach, tread.Reach + tread.Rounding, out ShapePair pair))
                continue;
            int n = Contact(tread, pair, found);
            for (int k = 0; k < n; k++)
            {
                WheelHit hit = found[k];
                hit.Obstacle = index;
                hit.Point = hub + Vector3.Transform(hit.Point, shape.Orientation);
                hit.Normal = Vector3.Transform(hit.Normal, shape.Orientation);
                Keep(hits, ref count, hit);
            }
        }
        return count;
    }

    /// <summary>
    /// How far along <paramref name="motion"/> (0 to 1, 1 = free) the wheel can move before it first touches a candidate.
    /// A shape the tread already touches at the start counts only when the wheel's inner cylinder would meet it,
    /// and one the inner cylinder already overlaps not at all: those are pushed apart by contact forces.
    /// </summary>
    public static float FirstTouch(WheelSpec wheel, Vector3 hub, Vector3 axle, Vector3 motion, ObstacleSet obstacles,
        ReadOnlySpan<int> candidates)
    {
        if (!Usable(hub, ref axle) || !float.IsFinite(motion.X + motion.Y + motion.Z)) return 1;
        var tread = new Tread(wheel);
        float length = motion.Length();
        float first = 1;
        foreach (int index in candidates)
        {
            if ((uint)index >= (uint)obstacles.Count) continue;
            ref ConvexShape shape = ref obstacles[index];
            Vector3 local = Vector3.Transform(motion, Quaternion.Conjugate(shape.Orientation));
            float reach = 0.5f * length + tread.Reach + tread.Rounding + 0.01f;
            if (!Prepare(tread, hub, axle, obstacles, index, 0.5f * local, reach, reach, out ShapePair pair)) continue;
            first = MathF.Min(first, Advance(tread, pair, local, first));
        }
        return first;
    }

    /// <summary>
    /// Signed distance from the rounded tread to one obstacle (negative: overlap depth), the direction toward the
    /// wheel and the nearest point of the shape. <paramref name="iterations"/> is what the distance search needed.
    /// </summary>
    public static float Distance(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet obstacles, int obstacle,
        out Vector3 normal, out Vector3 point, out int iterations)
    {
        normal = point = default;
        iterations = 0;
        if (!Usable(hub, ref axle) || (uint)obstacle >= (uint)obstacles.Count) return float.MaxValue;
        var tread = new Tread(wheel);
        ref ConvexShape shape = ref obstacles[obstacle];
        if (!Prepare(tread, hub, axle, obstacles, obstacle, Vector3.Zero, -1, float.MaxValue, out ShapePair pair))
            return float.MaxValue;
        Single(tread, pair, out Vector3 n, out Vector3 q, out float depth, out iterations);
        normal = Vector3.Transform(n, shape.Orientation);
        point = hub + Vector3.Transform(q, shape.Orientation);
        return -depth;
    }

    private static bool Usable(Vector3 hub, ref Vector3 axle)
    {
        float length = axle.Length();
        if (!float.IsFinite(hub.X + hub.Y + hub.Z) || !(length > 1e-6f) || !float.IsFinite(length)) return false;
        axle /= length;
        return true;
    }

    /// <summary>
    /// Sets up the pair in the shape's axes. A box is cut down to the cube of half size <paramref name="reach"/>
    /// around <paramref name="regionCentre"/>: everything the wheel can touch lies inside it, and a 300 m floor
    /// becomes a small box. A negative reach sizes the cube to hold the box's nearest point. False when the shape
    /// is farther than <paramref name="cull"/> plus its own size.
    /// </summary>
    private static bool Prepare(in Tread tread, Vector3 hub, Vector3 axle, ObstacleSet obstacles, int index,
        Vector3 regionCentre, float reach, float cull, out ShapePair pair)
    {
        ref ConvexShape shape = ref obstacles[index];
        Quaternion toLocal = Quaternion.Conjugate(shape.Orientation);
        pair = default;
        pair.Axle = Vector3.Normalize(Vector3.Transform(axle, toLocal));
        pair.CoreRadius = tread.CoreRadius;
        pair.CoreHalfWidth = tread.CoreHalfWidth;
        pair.Kind = shape.Kind;
        pair.Centre = Vector3.Transform(shape.Position - hub, toLocal);
        Vector3 size = shape.HalfSize;
        float bound;
        switch (shape.Kind)
        {
            case ShapeKind.Sphere:
                pair.Rounding = size.X;
                bound = size.X;
                break;
            case ShapeKind.Capsule:
                pair.Rounding = size.X;
                pair.Half = new Vector3(0, size.Y, 0);
                bound = size.X + size.Y;
                break;
            case ShapeKind.Cylinder:
                pair.Half = new Vector3(size.X, size.Y, 0);
                bound = MathF.Sqrt(size.X * size.X + size.Y * size.Y);
                break;
            case ShapeKind.Box:
            {
                pair.WholeCentre = pair.Centre;
                pair.WholeHalf = size;
                Vector3 lo = pair.Centre - size, hi = pair.Centre + size;
                float outside = Vector3.Max(Vector3.Max(lo - regionCentre, regionCentre - hi), Vector3.Zero).Length();
                if (reach < 0) reach = outside + 3 * tread.Reach + 2 * tread.Rounding;
                if (outside > cull) return false;
                lo = Vector3.Max(lo, regionCentre - new Vector3(reach));
                hi = Vector3.Min(hi, regionCentre + new Vector3(reach));
                if (lo.X > hi.X || lo.Y > hi.Y || lo.Z > hi.Z) return false;
                pair.Centre = 0.5f * (lo + hi);
                pair.Half = 0.5f * (hi - lo);
                return true;
            }
            default:
            {
                pair.Vertices = obstacles.Vertices;
                pair.First = shape.FirstVertex;
                pair.Count = shape.VertexCount;
                float most = 0;
                foreach (var v in pair.Vertices.AsSpan(pair.First, pair.Count)) most = MathF.Max(most, v.LengthSquared());
                bound = MathF.Sqrt(most);
                break;
            }
        }
        return (pair.Centre - regionCentre).Length() - bound <= cull;
    }

    /// <summary>Contacts with one shape, in the pair's frame; returns 0, 1 or 2.</summary>
    private static int Contact(in Tread tread, in ShapePair pair, Span<WheelHit> hits)
    {
        GjkResult g = Gjk.Distance(pair, -pair.Centre, out Simplex simplex);
        if (g.Overlap)
        {
            Deep(tread, pair, simplex, out hits[0].Normal, out hits[0].Point, out hits[0].Depth);
            return 1;
        }
        Polish(pair, simplex, ref g);
        float core = g.Distance;
        float depth = tread.Rounding - (core - pair.Rounding);
        if (depth <= 0) return 0;
        Vector3 n = g.Normal;
        Vector3 q = g.PointB + pair.Rounding * n;
        float along = Vector3.Dot(pair.Axle, n);
        if (MathF.Abs(along) >= FlatSine)
        {
            hits[0] = new WheelHit { Point = q, Normal = n, Depth = depth };
            return 1;
        }
        Flat(tread, pair, n, along, Vector3.Dot(pair.Axle, g.PointA), depth, hits);
        return 2;
    }

    /// <summary>
    /// The wheel stands on the shape along a line (docs/rovers/physics.md, "Obstacles"). The line of the inner
    /// cylinder nearest the shape is probed at both ends: each probe's nearest shape point marks where the part of
    /// the width over the shape ends. The depth at the two marks, linear in between, gives a centre of pressure;
    /// the whole depth is split between the marks so that it acts there. Every step is continuous in the pose.
    /// </summary>
    private static void Flat(in Tread tread, in ShapePair pair, Vector3 n, float along, float deepest, float depth,
        Span<WheelHit> hits)
    {
        Vector3 a = pair.Axle;
        Vector3 u = along * a - n;
        u /= u.Length();
        float h = tread.CoreHalfWidth;
        Vector3 rim = tread.CoreRadius * u;

        Vector3 q0 = SurfacePoint(pair, rim - h * a, n), q1 = SurfacePoint(pair, rim + h * a, n);
        float s0 = Math.Clamp(Vector3.Dot(a, q0), -h, h), s1 = Math.Clamp(Vector3.Dot(a, q1), -h, h);
        if (s0 > s1)
        {
            (s0, s1) = (s1, s0);
            (q0, q1) = (q1, q0);
        }
        float d0 = MathF.Max(tread.Rounding - Vector3.Dot(n, rim + s0 * a - q0), 0);
        float d1 = MathF.Max(tread.Rounding - Vector3.Dot(n, rim + s1 * a - q1), 0);

        // Centroid of the depth over [s0, s1]; the tiny weight on the middle keeps it defined when both ends are clear.
        const float Tiny = 1e-9f;
        float span = s1 - s0;
        float area = 0.5f * span * (d0 + d1);
        float moment = span * (d0 * (2 * s0 + s1) + d1 * (s0 + 2 * s1)) / 6;
        float centre = (moment + Tiny * 0.5f * (s0 + s1)) / (area + Tiny);

        // Tilting from 5 to 10 degrees the centre moves to the single closest point, which is one of the ends there.
        float t = Math.Clamp((MathF.Abs(along) - EvenSine) / (FlatSine - EvenSine), 0, 1);
        float fade = t * t * (3 - 2 * t);
        centre = Math.Clamp((1 - fade) * centre + fade * deepest, s0, s1);

        float share = span > 1e-7f ? (centre - s0) / span : 0.5f;
        hits[0] = new WheelHit { Point = q0, Normal = n, Depth = depth * (1 - share) };
        hits[1] = new WheelHit { Point = q1, Normal = n, Depth = depth * share };
    }

    /// <summary>The point of the shape's surface nearest <paramref name="p"/>, which lies outside the shape.</summary>
    private static Vector3 SurfacePoint(in ShapePair pair, Vector3 p, Vector3 fallback)
    {
        Vector3 core = CorePoint(pair, p, fallback);
        return pair.Rounding > 0 ? core + pair.Rounding * Direction(p - core, fallback) : core;
    }

    /// <summary>The point of the shape's core (a sphere's centre, a capsule's segment) nearest <paramref name="p"/>, outside it.</summary>
    private static Vector3 CorePoint(in ShapePair pair, Vector3 p, Vector3 toward)
    {
        Vector3 c = pair.Centre, rel = p - c;
        switch (pair.Kind)
        {
            case ShapeKind.Sphere:
                return c;
            case ShapeKind.Capsule:
                return c + new Vector3(0, Math.Clamp(rel.Y, -pair.Half.Y, pair.Half.Y), 0);
            case ShapeKind.Box:
                return Vector3.Clamp(p, c - pair.Half, c + pair.Half);
            case ShapeKind.Cylinder:
            {
                float radial = MathF.Sqrt(rel.X * rel.X + rel.Z * rel.Z);
                float scale = radial > pair.Half.X ? pair.Half.X / radial : 1;
                return c + new Vector3(rel.X * scale, Math.Clamp(rel.Y, -pair.Half.Y, pair.Half.Y), rel.Z * scale);
            }
            case ShapeKind.Triangle:
            {
                ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, 3);
                return c + v[0] + OnTriangle(rel - v[0], v[1] - v[0], v[2] - v[0]);
            }
            default:
            {
                ShapePair probe = pair;
                probe.CoreRadius = 0;
                probe.CoreHalfWidth = 0;
                probe.Offset = p;
                // Starting from the contact's normal, the search for a hull's point is mostly one or two steps.
                GjkResult g = Gjk.Distance(probe, toward, out _);
                return g.Overlap ? p : g.PointB;
            }
        }
    }

    /// <summary>
    /// Alternating projections from the search's shape point: the inner cylinder's point nearest it, then the shape's
    /// point nearest that. Both are exact, so the pair's direction is as good as the points, where the search's own
    /// direction is only good to the square root of its tolerance on round and flat contacts alike. A hull is
    /// projected on the feature the search ended on (its last support points), which costs no second search.
    /// </summary>
    private static void Polish(in ShapePair pair, in Simplex simplex, ref GjkResult g)
    {
        Vector3 q = g.PointB;
        for (int round = 0; round < 6; round++)
        {
            Vector3 rel = q - pair.Offset;
            float along = Vector3.Dot(rel, pair.Axle);
            Vector3 across = rel - along * pair.Axle;
            float acrossLength = across.Length();
            if (MathF.Abs(along) <= pair.CoreHalfWidth && acrossLength <= pair.CoreRadius) return;   // inside: keep the search's
            if (acrossLength > pair.CoreRadius) across *= pair.CoreRadius / acrossLength;
            Vector3 p = pair.Offset + Math.Clamp(along, -pair.CoreHalfWidth, pair.CoreHalfWidth) * pair.Axle + across;
            Vector3 next;
            if (pair.Kind != ShapeKind.Hull)
                next = CorePoint(pair, p, g.Normal);
            else if (simplex.Count == 2 && acrossLength > pair.CoreRadius)
            {
                // An edge outside the tread: against the rim line on its side, both nearest points at once, since
                // taking turns creeps when the two cross at a shallow angle.
                Vector3 rim = pair.Offset + across;
                SegmentToSegment(rim - pair.CoreHalfWidth * pair.Axle, rim + pair.CoreHalfWidth * pair.Axle,
                    simplex.B[0], simplex.B[1], out p, out next);
            }
            else
                next = OnFeature(simplex, p);
            Vector3 v = p - next;
            float distance = v.Length();
            if (!(distance > 1e-6f) || distance > g.Distance + 1e-5f) return;
            g.PointA = p;
            g.PointB = next;
            g.V = v;
            g.Distance = distance;
            g.Normal = v / distance;
            if (Vector3.DistanceSquared(next, q) < 1e-14f) return;
            q = next;
        }
    }

    /// <summary>Ericson's nearest points of two segments.</summary>
    private static void SegmentToSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
    {
        Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s, t;
        if (a <= 1e-20f && e <= 1e-20f)
        {
            c1 = p1;
            c2 = p2;
            return;
        }
        if (a <= 1e-20f)
        {
            s = 0;
            t = Math.Clamp(f / e, 0, 1);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-20f)
            {
                t = 0;
                s = Math.Clamp(-c / a, 0, 1);
            }
            else
            {
                float b = Vector3.Dot(d1, d2), denom = a * e - b * b;
                s = denom > 1e-12f * a * e ? Math.Clamp((b * f - c * e) / denom, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0)
                {
                    t = 0;
                    s = Math.Clamp(-c / a, 0, 1);
                }
                else if (t > 1)
                {
                    t = 1;
                    s = Math.Clamp((b - c) / a, 0, 1);
                }
            }
        }
        c1 = p1 + s * d1;
        c2 = p2 + t * d2;
    }

    /// <summary>The point nearest <paramref name="p"/> on the shape points of the simplex (a vertex, edge or face of a hull).</summary>
    private static Vector3 OnFeature(in Simplex simplex, Vector3 p)
    {
        Vector3 a = simplex.B[0];
        switch (simplex.Count)
        {
            case 1:
                return a;
            case 2:
            {
                Vector3 ab = simplex.B[1] - a;
                float abab = Vector3.Dot(ab, ab);
                return abab > 0 ? a + Math.Clamp(Vector3.Dot(p - a, ab) / abab, 0, 1) * ab : a;
            }
            default:
                return a + OnTriangle(p - a, simplex.B[1] - a, simplex.B[2] - a);
        }
    }

    private static Vector3 Direction(Vector3 v, Vector3 fallback)
    {
        float length = v.Length();
        return length > 1e-12f ? v / length : fallback;
    }

    /// <summary>
    /// The point of the triangle (0, ab, ac) nearest p: straight down on its plane when that lands inside, which is
    /// exact, where the weights of the general method lose digits on a large face.
    /// </summary>
    private static Vector3 OnTriangle(Vector3 p, Vector3 ab, Vector3 ac)
    {
        Vector3 n = Vector3.Cross(ab, ac);
        float nn = Vector3.Dot(n, n);
        if (nn > 1e-4f * Vector3.Dot(ab, ab) * Vector3.Dot(ac, ac))
        {
            Vector3 q = p - Vector3.Dot(n, p) / nn * n;
            float u = Vector3.Dot(Vector3.Cross(q, ac), n), w = Vector3.Dot(Vector3.Cross(ab, q), n);
            if (u >= 0 && w >= 0 && u + w <= nn) return q;
        }
        return ClosestOnTriangle(p, Vector3.Zero, ab, ac);
    }

    /// <summary>Ericson's closest point on a triangle.</summary>
    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0) return a;
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + d1 / (d1 - d3) * ab;
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + d2 / (d2 - d6) * ac;
        float va = d3 * d6 - d5 * d4;
        if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) return b + (d4 - d3) / (d4 - d3 + (d5 - d6)) * (c - b);
        float sum = va + vb + vc;
        if (!(sum > 1e-30f)) return a;
        return a + vb / sum * ab + vc / sum * ac;
    }

    /// <summary>The single closest contact, whatever the angle; depth may be negative (apart).</summary>
    private static void Single(in Tread tread, in ShapePair pair, out Vector3 normal, out Vector3 point, out float depth,
        out int iterations)
    {
        GjkResult g = Gjk.Distance(pair, -pair.Centre, out Simplex simplex);
        iterations = g.Iterations;
        if (g.Overlap)
        {
            Deep(tread, pair, simplex, out normal, out point, out depth);
            return;
        }
        Polish(pair, simplex, ref g);
        float core = g.Distance;
        normal = g.Normal;
        point = g.PointB + pair.Rounding * normal;
        depth = tread.Rounding - (core - pair.Rounding);
    }

    /// <summary>
    /// The inner cylinder overlaps the shape's core. A triangle is thin and two-sided: out along its normal on the
    /// hub's side. Others: the polytope's way out, or along the line from the shape's centre if that fails. The depth
    /// is how far the wheel must move along that direction to be clear.
    /// </summary>
    private static void Deep(in Tread tread, in ShapePair pair, in Simplex simplex, out Vector3 normal, out Vector3 point,
        out float depth)
    {
        if (pair.Kind == ShapeKind.Box)
        {
            BoxWayOut(tread, pair, out normal, out point, out depth);
            return;
        }
        if (pair.Kind == ShapeKind.Triangle)
        {
            ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, 3);
            Vector3 face = Vector3.Cross(v[1] - v[0], v[2] - v[0]);
            normal = Direction(face, Vector3.UnitY);
            if (Vector3.Dot(normal, -(pair.Centre + v[0])) < 0) normal = -normal;
        }
        else if (Epa.Penetration(pair, simplex, out Vector3 outward, out _, out _, out _))
        {
            // The polytope lies inside the true difference and so falls short on round shapes: its direction is
            // kept and the depth measured exactly along it below.
            normal = -outward;
        }
        else
        {
            normal = Direction(-pair.Centre, Vector3.UnitY);
        }
        // Overlap along the chosen normal: how far the wheel must move along it to clear the shape.
        Vector3 lowest = pair.WheelSupport(-normal);
        float clear = Vector3.Dot(normal, pair.ShapeSupport(normal)) + pair.Rounding - Vector3.Dot(normal, lowest);
        clear = MathF.Max(clear, 0);
        point = lowest + clear * normal;
        depth = tread.Rounding + clear;
    }

    /// <summary>
    /// A box is cut down around the wheel, which would open false ways out through the cuts, so its whole extent is
    /// tested along the box's axes, the axle, their crossings and the line from its centre: the shortest way wins.
    /// </summary>
    private static void BoxWayOut(in Tread tread, in ShapePair pair, out Vector3 normal, out Vector3 point, out float depth)
    {
        Vector3 a = pair.Axle;
        float best = float.MaxValue;
        normal = Vector3.UnitY;
        for (int k = 0; k < 8; k++)
        {
            Vector3 axis = k switch
            {
                0 => Vector3.UnitX,
                1 => Vector3.UnitY,
                2 => Vector3.UnitZ,
                3 => a,
                4 => Vector3.Cross(a, Vector3.UnitX),
                5 => Vector3.Cross(a, Vector3.UnitY),
                6 => Vector3.Cross(a, Vector3.UnitZ),
                _ => -pair.WholeCentre,
            };
            float length = axis.Length();
            if (!(length > 1e-6f)) continue;
            axis /= length;
            for (int side = 0; side < 2; side++, axis = -axis)
            {
                float top = Vector3.Dot(axis, pair.WholeCentre) + Vector3.Dot(Vector3.Abs(axis), pair.WholeHalf);
                float clear = top - Vector3.Dot(axis, pair.WheelSupport(-axis));
                if (clear < best)
                {
                    best = clear;
                    normal = axis;
                }
            }
        }
        best = MathF.Max(best, 0);
        point = pair.WheelSupport(-normal) + best * normal;
        depth = tread.Rounding + best;
    }

    /// <summary>Conservative advancement: steps of the gap over the closing speed never pass the first touch.</summary>
    private static float Advance(in Tread tread, ShapePair pair, Vector3 motion, float limit)
    {
        GjkResult g = Gjk.Distance(pair, -pair.Centre, out _);
        if (g.Overlap) return 1;
        float target = g.Distance - pair.Rounding > tread.Rounding ? tread.Rounding : 0;
        float lambda = 0;
        for (int i = 0; i < Gjk.MaxIterations; i++)
        {
            float gap = g.Lower - pair.Rounding - target;
            if (gap <= TouchTolerance) return lambda;
            float closing = -Vector3.Dot(g.Normal, motion);
            if (!(closing > 1e-9f)) return 1;
            lambda += gap / closing;
            if (lambda >= limit) return 1;
            pair.Offset = lambda * motion;
            Vector3 previous = g.V;
            g = Gjk.Distance(pair, previous, out _);
            if (g.Overlap) return lambda;
        }
        return lambda;
    }

    /// <summary>Adds a hit; when full, it replaces the shallowest if deeper.</summary>
    private static void Keep(Span<WheelHit> hits, ref int count, in WheelHit hit)
    {
        if (count < hits.Length)
        {
            hits[count++] = hit;
            return;
        }
        int shallowest = 0;
        for (int i = 1; i < count; i++)
            if (hits[i].Depth < hits[shallowest].Depth) shallowest = i;
        if (hit.Depth > hits[shallowest].Depth) hits[shallowest] = hit;
    }
}
