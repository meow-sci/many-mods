using System.Numerics;
using System.Runtime.CompilerServices;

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
    /// (ordered along the axle, the end toward -axle first). Pieces of one floor (shapes whose surfaces meet in one
    /// plane) together weigh like one floor. When <paramref name="hits"/> is full, the deepest are kept.
    /// <paramref name="memory"/> rejects distant shapes early and can keep the entry side of a thin plate.
    /// </summary>
    public static int Find(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet obstacles, ReadOnlySpan<int> candidates,
        Span<WheelHit> hits, WheelContactMemory? memory) =>
        Find(wheel, hub, axle, obstacles, candidates, hits, memory, default, 0);

    /// <summary>The solver tells whether it integrated this piece from the previous one and predicts the next sweep.</summary>
    [SkipLocalsInit]
    internal static int Find(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet obstacles, ReadOnlySpan<int> candidates,
        Span<WheelHit> hits, WheelContactMemory? memory, Vector3 hubVelocity, float duration, bool integrated = false)
    {
        memory?.NextSample();
        if (!Usable(hub, ref axle) || hits.Length == 0) return 0;
        var tread = new Tread(wheel);
        float reach = 3 * tread.Reach + 2 * tread.Rounding;
        int count = 0;
        Span<WheelHit> found = stackalloc WheelHit[2 * ObstacleSet.MaxObstacles];
        Span<float> cover = stackalloc float[ObstacleSet.MaxObstacles];
        Span<int> shapes = stackalloc int[ObstacleSet.MaxObstacles];
        int shapeCount = 0;
        foreach (int index in candidates)
        {
            if ((uint)index >= (uint)obstacles.Count || count + 2 > found.Length) continue;
            ref ConvexShape shape = ref obstacles[index];
            if (!Prepare(tread, hub, axle, obstacles, index, Vector3.Zero, reach, tread.Reach + tread.Rounding, out ShapePair pair))
                continue;
            Vector3 relative = hub - shape.Position;
            Vector3 here = Vector3.Transform(relative, Quaternion.Conjugate(shape.Orientation));
            bool sided = false;
            Vector3 came = memory != null ? memory.Recall(shape.Id, here, integrated, out sided) : default;
            float touch = tread.Rounding + pair.Rounding;
            int n = Contact(tread, pair, came, sided, touch, found.Slice(count), out cover[shapeCount], out Vector3 axis);
            if (memory != null)
            {
                Vector3 next = here;
                if (duration > 0 && Thin(pair))
                {
                    Quaternion end = shape.InverseMass > 0 && shape.AngularVelocity != Vector3.Zero
                        ? HostPose.Turn(shape.Orientation, shape.AngularVelocity, duration) : shape.Orientation;
                    next = Vector3.Transform(relative + duration * (hubVelocity - shape.Velocity), Quaternion.Conjugate(end));
                }
                memory.Store(shape.Id, axis, here, next);
            }
            if (n == 0) continue;
            for (int k = 0; k < n; k++)
            {
                ref WheelHit hit = ref found[count + k];
                hit.Obstacle = index;
                hit.Point = hub + Vector3.Transform(hit.Point, shape.Orientation);
                hit.Normal = Vector3.Transform(hit.Normal, shape.Orientation);
            }
            shapes[shapeCount++] = count;
            count += n;
        }
        if (shapeCount > 1) Merge(tread, hub, axle, obstacles, reach, found.Slice(0, count), shapes.Slice(0, shapeCount), cover);
        return Keep(hits, found.Slice(0, count), shapes.Slice(0, shapeCount));
    }

    /// <summary>Find without memory: every search starts cold.</summary>
    public static int Find(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet obstacles, ReadOnlySpan<int> candidates,
        Span<WheelHit> hits) => Find(wheel, hub, axle, obstacles, candidates, hits, null);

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
                pair.X = obstacles.VertexX;
                pair.Y = obstacles.VertexY;
                pair.Z = obstacles.VertexZ;
                pair.First = shape.FirstVertex;
                pair.Count = shape.VertexCount;
                bound = obstacles.VertexReach(index);
                break;
            }
        }
        return (pair.Centre - regionCentre).Length() - bound <= cull;
    }

    /// <summary>Planes this close count as one; from here to <see cref="PlaneApart"/> the merge fades out.</summary>
    private const float PlaneTogether = 0.002f, PlaneApart = 0.005f;
    /// <summary>
    /// A face lies flush in another's plane to this (50 um over the reach), so an edge tilted by its rounding does not;
    /// an edge tilted less than this over the reach keeps its tilt, which is that small a force sideways.
    /// </summary>
    private const float PlaneExact = 0.00005f;
    /// <summary>Every shape keeps this much weight however little of the width it carries, so its share never divides by nothing.</summary>
    private const float CoverFloor = 0.02f;
    /// <summary>
    /// Cores nearer than this (m), or overlapping, take <see cref="WayOut"/>; farther apart the polished search's
    /// direction is exact, and the way out lifts the wheel to this same gap to read its own direction.
    /// </summary>
    private const float CoreTouch = 2e-5f;
    /// <summary>How far the inner cylinder is grown for <see cref="WayOut"/>, so its polytope starts well clear of the origin.</summary>
    private const float CoreGrow = 0.005f;

    /// <summary>Times the way out is lifted clear and its direction read from the cores' closest points.</summary>
    private const int Lifts = 1;

    /// <summary>Deeper than this (m) a smooth least is settled by <see cref="Settle"/>.</summary>
    private const double DeepSettle = 0.005;


    /// <summary>
    /// Pieces of one floor (docs/rovers/physics.md, "Obstacles"): shape j lies in the plane of shape k's contact when
    /// its contact point is in that plane and nothing of it rises above it, which holds for a tile's face and for its
    /// edge buried against the next tile, and fails for a kerb or a boulder. Such shapes share the largest one's
    /// depth, each by its depth over the part of the width it carries, and take the normal of the floor they lie in,
    /// so a buried edge's rounding pushes nothing sideways.
    /// All weights fade over millimetres, so the forces change continuously while a wheel crosses a seam.
    /// </summary>
    [SkipLocalsInit]
    private static void Merge(in Tread tread, Vector3 hub, Vector3 axle, ObstacleSet obstacles, float reach,
        Span<WheelHit> found, ReadOnlySpan<int> starts, ReadOnlySpan<float> cover)
    {
        int n = starts.Length;
        Span<float> total = stackalloc float[n], weight = stackalloc float[n], plane = stackalloc float[n];
        Span<Vector3> normal = stackalloc Vector3[n], centre = stackalloc Vector3[n];
        Span<float> within = stackalloc float[n * n], flush = stackalloc float[n * n], together = stackalloc float[n * n];
        for (int j = 0; j < n; j++)
        {
            int end = j + 1 < n ? starts[j + 1] : found.Length;
            float sum = 0;
            Vector3 point = default;
            for (int k = starts[j]; k < end; k++)
            {
                sum += found[k].Depth;
                point += found[k].Depth * (found[k].Point - hub);
            }
            total[j] = sum;
            centre[j] = sum > 0 ? point / sum : found[starts[j]].Point - hub;
            normal[j] = found[starts[j]].Normal;
            plane[j] = Vector3.Dot(normal[j], centre[j]);
            weight[j] = sum * (cover[j] + CoverFloor);
        }
        // within[j, k]: shape j lies in the plane of k's contact.
        bool any = false;
        for (int j = 0; j < n; j++)
        {
            ref ConvexShape shape = ref obstacles[found[starts[j]].Obstacle];
            Prepare(tread, hub, axle, obstacles, found[starts[j]].Obstacle, Vector3.Zero, reach, float.MaxValue, out ShapePair pair);
            Quaternion toLocal = Quaternion.Conjugate(shape.Orientation);
            for (int k = 0; k < n; k++)
            {
                float w = 0, exact = 0;
                if (k != j)
                {
                    float gap = MathF.Abs(Vector3.Dot(normal[k], centre[j]) - plane[k]);
                    if (gap < PlaneApart)
                    {
                        Vector3 d = Vector3.Transform(normal[k], toLocal);
                        float top = Vector3.Dot(d, pair.ShapeSupport(d)) + pair.Rounding;
                        w = Fade(gap) * Fade(MathF.Abs(top - plane[k]));
                        exact = Fade(gap, PlaneExact) * Fade(MathF.Abs(top - plane[k]), PlaneExact);
                    }
                }
                within[j * n + k] = w;
                flush[j * n + k] = exact;
                together[j * n + k] = j == k ? 1 : 0;
                any |= w > 0;
            }
        }
        if (!any) return;
        for (int j = 0; j < n; j++)
            for (int k = 0; k < n; k++)
                if (j != k) together[j * n + k] = MathF.Max(within[j * n + k], within[k * n + j]);
        // A floor of several tiles: a tile joined to a joined tile is joined (max-min closure, continuous).
        for (int round = 0; round < n; round++)
        {
            bool changed = false;
            for (int j = 0; j < n; j++)
                for (int k = 0; k < n; k++)
                    for (int l = 0; l < n; l++)
                    {
                        float via = MathF.Min(together[j * n + l], together[l * n + k]);
                        if (via > together[j * n + k])
                        {
                            together[j * n + k] = via;
                            changed = true;
                        }
                    }
            if (!changed) break;
        }

        // The floor's normal at each piece: an edge buried beside a face (j lies in k's plane, k does not lie flush in
        // j's, which its rounding tilts) takes the face's; faces lying flush in each other's planes keep their own.
        Span<Vector3> floorNormal = stackalloc Vector3[n];
        FloorNormals(n, within, flush, weight, normal, normal, floorNormal);
        // A piece touched only at a buried edge or corner, its normal leaning away from the floor's, carries the
        // floor beside the tread's line, which one floor does not count: its part of the width fades out as it leans.
        for (int j = 0; j < n; j++)
        {
            float lean = MathF.Sqrt(MathF.Max(0, 1 - MathF.Min(1, Vector3.Dot(normal[j], floorNormal[j]) * Vector3.Dot(normal[j], floorNormal[j]))));
            float t = Math.Clamp(lean / EvenSine, 0, 1);
            weight[j] = total[j] * (cover[j] * (1 - t * t * (3 - 2 * t)) + CoverFloor);
        }
        // Again with the faces' normals as just found, so an edge tilted beside its own face does not tilt the
        // normal it lends to a third piece.
        Span<Vector3> first = stackalloc Vector3[n];
        floorNormal.CopyTo(first);
        FloorNormals(n, within, flush, weight, normal, first, floorNormal);
        for (int j = 0; j < n; j++)
        {
            float largest = total[j], weights = 0;
            for (int k = 0; k < n; k++)
            {
                float t = together[j * n + k];
                largest = MathF.Max(largest, t * total[k] + (1 - t) * total[j]);
                weights += t * weight[k];
            }
            float scale = total[j] > 0 && weights > 0 ? largest * weight[j] / (weights * total[j]) : 1;
            int end = j + 1 < n ? starts[j + 1] : found.Length;
            for (int k = starts[j]; k < end; k++)
            {
                found[k].Depth *= scale;
                found[k].Normal = floorNormal[j];
            }
        }
    }

    /// <summary>Each piece's normal blended toward the faces it lies buried beside, weighted by their parts.</summary>
    private static void FloorNormals(int n, ReadOnlySpan<float> within, ReadOnlySpan<float> flush, ReadOnlySpan<float> weight,
        ReadOnlySpan<Vector3> normal, ReadOnlySpan<Vector3> faces, Span<Vector3> result)
    {
        for (int j = 0; j < n; j++)
        {
            float buried = 0;
            Vector3 face = default;
            for (int k = 0; k < n; k++)
            {
                if (k == j) continue;
                float b = within[j * n + k] * (1 - flush[k * n + j]);
                face += b * weight[k] * faces[k];
                buried = MathF.Max(buried, b);
            }
            result[j] = buried > 0 && face.LengthSquared() > 0
                ? Vector3.Normalize((1 - buried) * normal[j] + buried * Vector3.Normalize(face))
                : normal[j];
        }
    }

    /// <summary>1 up to <paramref name="together"/>, smoothly down to 0 at 2.5 times that.</summary>
    private static float Fade(float gap, float together = PlaneTogether)
    {
        float t = Math.Clamp((gap - together) / (1.5f * together), 0, 1);
        return 1 - t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Contacts with one shape, in the pair's frame; returns 0, 1 or 2. <paramref name="cover"/> is the part of the
    /// width they carry (1 for a single contact), <paramref name="axis"/> the direction to start from next time.
    /// </summary>
    private static int Contact(in Tread tread, in ShapePair pair, Vector3 came, bool sided, float touch, Span<WheelHit> hits,
        out float cover, out Vector3 axis)
    {
        cover = 1;
        if (pair.Kind == ShapeKind.Sphere)
        {
            Sphere(pair, out Vector3 sn, out float score, out float sAlong);
            axis = sn;
            float sDepth = tread.Rounding - (score - pair.Rounding);
            if (sDepth <= 0) return 0;
            float sideways = Vector3.Dot(pair.Axle, sn);
            if (MathF.Abs(sideways) >= FlatSine)
            {
                hits[0] = new WheelHit { Point = pair.Centre + pair.Rounding * sn, Normal = sn, Depth = sDepth };
                return 1;
            }
            cover = Flat(tread, pair, sn, sideways, sAlong, sDepth, hits);
            return 2;
        }
        // A remembered separating plane can reject a pair. For a possible hit the same pose always starts from
        // the same simplex, so the witnesses on flat or nearly parallel features also agree.
        if (came.LengthSquared() > 1e-20f && Clear(pair, Vector3.Normalize(came)) < -tread.Rounding - TouchTolerance)
        {
            axis = came;
            return 0;
        }
        GjkResult g = Gjk.Distance(pair, -pair.Centre, out Simplex simplex, touch);
        axis = g.Overlap ? -pair.Centre : g.V;
        if (g.Apart) return 0;
        if (NeedsWayOut(pair, simplex, ref g))
        {
            if (!WayOut(tread, pair, g, came, sided, out Vector3 dn, out Vector3 dq, out float dd))
                return 0;
            axis = dn;
            if (dd <= 0) return 0;
            float dAlong = Vector3.Dot(pair.Axle, dn);
            if (MathF.Abs(dAlong) >= FlatSine)
            {
                hits[0] = new WheelHit { Point = dq, Normal = dn, Depth = dd };
                return 1;
            }
            cover = Flat(tread, pair, dn, dAlong, Vector3.Dot(pair.Axle, pair.WheelSupport(-dn)), dd, hits);
            return 2;
        }
        axis = g.V;
        float core = g.Distance;
        float depth = tread.Rounding - (core - pair.Rounding);
        if (depth <= 0) return 0;
        Vector3 n = g.Normal;
        Vector3 q = g.PointB + pair.Rounding * n;
        float along = Vector3.Dot(pair.Axle, n);
        if (MathF.Abs(along) >= FlatSine)
        {
            if (MathF.Abs(along) > AxialCosine)
            {
                // A side flat on a face touches all over; of those points the one nearest its centre, as pressed deeper.
                Vector3 near = CorePoint(pair, WheelLowest(pair, n), n);
                if (Vector3.Distance(WheelNearest(pair, near), near) <= core + 1e-6f) q = near + pair.Rounding * n;
            }
            hits[0] = new WheelHit { Point = q, Normal = n, Depth = depth };
            return 1;
        }
        cover = Flat(tread, pair, n, along, Vector3.Dot(pair.Axle, g.PointA), depth, hits);
        return 2;
    }

    /// <summary>
    /// The wheel stands on the shape along a line (docs/rovers/physics.md, "Obstacles"). The line of the inner
    /// cylinder nearest the shape is probed at both ends: each probe's nearest shape point marks where the part of
    /// the width over the shape ends. The depth at the two marks, linear in between, gives a centre of pressure;
    /// the whole depth is split between the marks so that it acts there. Every step is continuous in the pose.
    /// </summary>
    private static float Flat(in Tread tread, in ShapePair pair, Vector3 n, float along, float deepest, float depth,
        Span<WheelHit> hits)
    {
        Vector3 a = pair.Axle;
        Vector3 u = along * a - n;
        u /= u.Length();
        float h = tread.CoreHalfWidth;
        Vector3 rim = tread.CoreRadius * u;

        Vector3 q0, q1;
        if (pair.Kind == ShapeKind.Hull)
        {
            // Over the top face the nearest point is the foot below; only off it does a search find the edge.
            Span<int> top = stackalloc int[HullTop];
            int k = TopVertices(pair, n, top);
            if (!OnTopFace(pair, top, k, rim - h * a, out q0)) q0 = SurfacePoint(pair, rim - h * a, n);
            if (!OnTopFace(pair, top, k, rim + h * a, out q1)) q1 = SurfacePoint(pair, rim + h * a, n);
        }
        else
        {
            q0 = SurfacePoint(pair, rim - h * a, n);
            q1 = SurfacePoint(pair, rim + h * a, n);
        }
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
        // The part of the width over the shape, reaching the whole width where one contact takes over.
        return (1 - fade) * (h > 0 ? span / (2 * h) : 1) + fade;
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
    /// Refines the search's closest points, whose direction is only good to the square root of its tolerance. The
    /// shape's exact point near the search's names the feature it lies on, and the pair is then found directly:
    /// a point's nearest cylinder point; along a straight edge, the bisected slope of the distance; on a flat face,
    /// the cylinder's farthest point toward it (the tread's line, bisected, when the face is under the tread, and the
    /// cap's disc when it faces a side); around a cylinder's rim or side, the slope bisected along the circle. A hull's
    /// feature comes from its own vertices, so the result does not depend on where the search ended. Taking turns
    /// between nearest points is only the fallback where none of these applies.
    /// </summary>
    private static void Polish(in ShapePair pair, in Simplex simplex, ref GjkResult g)
    {
        Vector3 q = Near(pair, simplex, WheelNearest(pair, g.PointB), g.Normal);
        Vector3 p = WheelNearest(pair, q);
        if (p == q) return;   // the search's point is inside the inner cylinder: keep what it found
        Vector3 pe, qe;
        if (pair.Kind == ShapeKind.Hull)
        {
            if (HullExact(pair, g.Normal, out pe, out qe)) Set(pair, ref g, pe, qe);
            return;
        }
        switch (Feature(pair, simplex, q, p, out Vector3 a, out Vector3 b))
        {
            case 0:
                pe = p;
                qe = q;
                break;
            case 1:
                OnSegment(pair, a, b, out pe, out qe);
                break;
            case 2:
                if (!OnFace(pair, simplex, q, a, out pe, out qe)) goto default;
                break;
            case 4:
                if (!OnRim(pair, q, out pe, out qe)) goto default;
                break;
            case 5:
                if (!OnSide(pair, q, out pe, out qe)) goto default;
                break;
            default:
                TakeTurns(pair, simplex, ref g);
                return;
        }
        Set(pair, ref g, pe, qe);
    }

    /// <summary>
    /// Takes the refined pair unless it is farther apart than the search found (beyond the search's own tolerance),
    /// which means the feature was misread; false then.
    /// </summary>
    private static bool Set(in ShapePair pair, ref GjkResult g, Vector3 pe, Vector3 qe)
    {
        Vector3 v = pe - qe;
        // Where pe is the wheel's point nearest qe, the gap is taken without subtracting two points a hair apart,
        // whose rounding turned the normal by up to 1e-4 rad a fraction of a millimetre from touching.
        Vector3 exact = -WheelGap(pair, qe);
        if ((v - exact).LengthSquared() < 1e-12f) v = exact;
        float distance = v.Length();
        if (!(distance > 1e-7f) || distance > g.Distance * 1.0001f + 1e-7f) return false;
        g.PointA = pe;
        g.PointB = qe;
        g.V = v;
        g.Distance = distance;
        g.Normal = v / distance;
        return true;
    }

    private static bool NeedsWayOut(in ShapePair pair, in Simplex simplex, ref GjkResult g)
    {
        // The distance search can stop well above the true distance, so use its lower bound for the band.
        if (g.Overlap || g.Lower < CoreTouch) return true;
        Polish(pair, simplex, ref g);
        // Near overlap, subtracting nearly coincident witnesses can turn the normal without much changing
        // their distance. Check the resulting separating plane before using it to push against the wheel.
        return g.Distance < CoreGrow && ClearExact(pair, g.Normal) + g.Distance - pair.Rounding > TouchTolerance;
    }

    /// <summary>
    /// The hull's vertices standing highest along <paramref name="n"/> that can share the top one's feature (those
    /// whose line to it is level within the search's direction error), at most <see cref="HullTop"/>, in index order.
    /// </summary>
    private static int TopVertices(in ShapePair pair, Vector3 n, Span<int> top, bool level = true)
    {
        ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, pair.Count);
        Span<float> height = stackalloc float[HullTop];
        int k = 0;
        float spread = 0;
        for (int i = 0; i < v.Length; i++)
        {
            spread = MathF.Max(spread, v[i].LengthSquared());
            float h = Vector3.Dot(n, v[i]);
            if (k == HullTop && h <= height[k - 1]) continue;
            int at = k < HullTop ? k++ : k - 1;
            while (at > 0 && height[at - 1] < h)
            {
                height[at] = height[at - 1];
                top[at] = top[at - 1];
                at--;
            }
            height[at] = h;
            top[at] = i;
        }
        // A vertex below the top one can share its feature only if the line to it lies within the search's
        // direction error of level.
        float slack = 1e-4f * MathF.Sqrt(spread);
        int kept = 1;
        for (int i = 1; i < k; i++)
            if (!level || height[0] - height[i] <= HullLevel * (v[top[i]] - v[top[0]]).Length() + slack)
                top[kept++] = top[i];
        k = kept;
        // In index order, so each edge is searched the same way whichever end stands higher.
        for (int i = 1; i < k; i++)
            for (int j = i; j > 0 && top[j - 1] > top[j]; j--)
                (top[j - 1], top[j]) = (top[j], top[j - 1]);
        return k;
    }

    /// <summary>
    /// The point of the hull's top face (a triangle of its <paramref name="k"/> top vertices that is a face of the hull)
    /// straight below <paramref name="p"/>, when it lies inside that triangle: there it is the hull's nearest point.
    /// False elsewhere.
    /// </summary>
    private static bool OnTopFace(in ShapePair pair, ReadOnlySpan<int> top, int k, Vector3 p, out Vector3 q)
    {
        ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, pair.Count);
        Vector3 rel = p - pair.Centre;
        for (int i = 0; i < k; i++)
            for (int j = i + 1; j < k; j++)
                for (int l = j + 1; l < k; l++)
                {
                    Vector3 a = v[top[i]], e0 = v[top[j]] - a, e1 = v[top[l]] - a;
                    Vector3 face = Vector3.Cross(e0, e1);
                    float ff = face.LengthSquared();
                    if (!(ff > 1e-8f * e0.LengthSquared() * e1.LengthSquared())) continue;
                    Vector3 d = rel - a;
                    Vector3 onPlane = d - Vector3.Dot(d, face) / ff * face;
                    // Barycentric weights of the foot point; all positive: inside.
                    float wj = Vector3.Dot(Vector3.Cross(onPlane, e1), face) / ff;
                    float wl = Vector3.Dot(Vector3.Cross(e0, onPlane), face) / ff;
                    if (!(wj > 0 && wl > 0 && wj + wl < 1)) continue;
                    // Only a face of the hull itself: nothing stands above its plane.
                    Vector3 up = Vector3.Dot(face, rel - a) >= 0 ? face : -face;
                    float scale = MathF.Sqrt(ff);
                    if (Vector3.Dot(up, pair.ShapeSupport(up) - pair.Centre - a) > 1e-6f * scale * MathF.Max(1, a.Length())) continue;
                    q = pair.Centre + a + onPlane;
                    return true;
                }
        q = default;
        return false;
    }

    /// <summary>
    /// A hull's exact closest pair, independent of where the search ended. It starts from the vertices standing
    /// highest toward the wheel (those whose line to the top one is level within the search's direction error) and
    /// takes the nearest of every point, segment and triangle among them; each lies inside the hull, so that is the
    /// hull's nearest once no vertex stands above the pair's own plane. Near the cores' touch the search's direction
    /// can be too rough for the start to hold the feature, so a vertex that stands above is swapped in for one the
    /// pair does not use and the pair found again. False when none is clear of the inner cylinder.
    /// </summary>
    private static bool HullExact(in ShapePair pair, Vector3 n, out Vector3 pe, out Vector3 qe)
    {
        ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, pair.Count);
        Span<int> top = stackalloc int[HullTop];
        int k = TopVertices(pair, n, top);
        pe = qe = default;
        for (int round = 0; round < HullRounds; round++)
        {
            int used = NearestAmong(pair, v, top, k, n, out pe, out qe);
            if (used == 0) return false;
            Vector3 m = pe - qe;
            float length = m.Length();
            if (!(length > 0)) return false;
            m /= length;
            int far = pair.FarthestVertex(m);
            // Nothing stands above the plane through the pair: it is the hull's nearest (a separating plane proves it).
            if (Vector3.Dot(m, pair.Centre + v[far] - qe) <= HullCertify) return true;
            int at = -1;
            for (int i = 0; i < k && at != -2; i++)
                if (top[i] == far) at = -2;
            if (at == -2) return true;
            if (k < HullTop) at = k++;
            else
            {
                float lowest = float.MaxValue;
                for (int i = 0; i < k; i++)
                    if ((used & (1 << i)) == 0 && Vector3.Dot(m, v[top[i]]) < lowest)
                    {
                        lowest = Vector3.Dot(m, v[top[i]]);
                        at = i;
                    }
                if (at < 0) return true;
            }
            top[at] = far;
            for (int i = 1; i < k; i++)
                for (int j = i; j > 0 && top[j - 1] > top[j]; j--)
                    (top[j - 1], top[j]) = (top[j], top[j - 1]);
            n = m;
        }
        return true;
    }

    /// <summary>
    /// The nearest pair over every point, segment and triangle of the <paramref name="k"/> vertices in
    /// <paramref name="top"/>; returns the positions in <paramref name="top"/> the nearest uses, as bits (0: none clear).
    /// </summary>
    private static int NearestAmong(in ShapePair pair, ReadOnlySpan<Vector3> v, ReadOnlySpan<int> top, int k, Vector3 n,
        out Vector3 pe, out Vector3 qe)
    {
        pe = qe = default;
        float best = float.MaxValue;
        int used = 0;
        Vector3 c = pair.Centre;
        if (k == 1)
        {
            Vector3 a = c + v[top[0]];
            Consider(WheelNearest(pair, a), a, 1, ref best, ref pe, ref qe, ref used);
            return best > 1e-12f ? used : 0;
        }
        // Triangles first: one whose inside holds its nearest point covers its edges, and any edge covers its ends.
        int covered = 0;
        for (int i = 0; i < k; i++)
            for (int j = i + 1; j < k; j++)
                for (int l = j + 1; l < k; l++)
                    if (OnTriangle(pair, c + v[top[i]], c + v[top[j]], c + v[top[l]], n, out Vector3 ps, out Vector3 qs, out bool whole))
                    {
                        Consider(ps, qs, (1 << i) | (1 << j) | (1 << l), ref best, ref pe, ref qe, ref used);
                        if (whole) covered |= Edge(i, j) | Edge(j, l) | Edge(i, l);
                    }
        for (int i = 0; i < k; i++)
            for (int j = i + 1; j < k; j++)
                if ((covered & Edge(i, j)) == 0)
                {
                    OnSegment(pair, c + v[top[i]], c + v[top[j]], out Vector3 ps, out Vector3 qs);
                    Consider(ps, qs, (1 << i) | (1 << j), ref best, ref pe, ref qe, ref used);
                }
        return best > 1e-12f && best < float.MaxValue ? used : 0;
    }

    private static int Edge(int i, int j) => 1 << (i * HullTop + j);

    private const int HullTop = 4;
    private const float HullLevel = 1e-2f;
    /// <summary>Vertices swapped in at most, and how far (m) one may stand above the pair's plane, float rounding.</summary>
    private const int HullRounds = 4;
    private const float HullCertify = 2e-7f;

    private static void Consider(Vector3 p, Vector3 q, int feature, ref float best, ref Vector3 pe, ref Vector3 qe, ref int used)
    {
        float d = Vector3.DistanceSquared(p, q);
        if (d < best)
        {
            best = d;
            pe = p;
            qe = q;
            used = feature;
        }
    }

    /// <summary>
    /// The pair between the inner cylinder and the triangle's inside, when the cylinder's nearest point drops into it:
    /// its farthest point toward the plane, or, for a plane along the axle, the lower end of the tread's line where it
    /// stands over the triangle (the middle when level). False otherwise (the edges then hold the nearest); whole says
    /// the pair is the nearest of the whole triangle.
    /// </summary>
    private static bool OnTriangle(in ShapePair pair, Vector3 a, Vector3 b, Vector3 c, Vector3 toward, out Vector3 pe, out Vector3 qe, out bool whole)
    {
        pe = qe = default;
        whole = true;
        Vector3 e0 = b - a, e1 = c - a, face = Vector3.Cross(e0, e1);
        float ff = face.LengthSquared();
        if (!(ff > 1e-8f * e0.LengthSquared() * e1.LengthSquared())) return false;
        Vector3 nf = face / MathF.Sqrt(ff);
        if (Vector3.Dot(nf, toward) < 0) nf = -nf;
        float along = Vector3.Dot(nf, pair.Axle);
        if (MathF.Abs(along) < FlatSine)
        {
            Vector3 down = along * pair.Axle - nf;
            Vector3 rim = pair.Offset + pair.CoreRadius / down.Length() * down;
            Vector3 x0 = rim - pair.CoreHalfWidth * pair.Axle, x1 = rim + pair.CoreHalfWidth * pair.Axle;
            float lo = 0, hi = 1;
            if (!Clip(a, e0, e1, face, ff, x0, x1, ref lo, ref hi)) return false;
            float h0 = Vector3.Dot(nf, x0 - a), h1 = Vector3.Dot(nf, x1 - a);
            float t = h0 < h1 ? lo : h1 < h0 ? hi : 0.5f * (lo + hi);
            // Cut short by an edge, the line's lowest point need not be the nearest of the triangle.
            whole = h0 < h1 ? lo == 0 : h1 < h0 ? hi == 1 : true;
            pe = x0 + t * (x1 - x0);
        }
        else
            pe = pair.WheelSupport(-nf);
        float height = Vector3.Dot(nf, pe - a);
        if (!(height > 0)) return false;
        qe = pe - height * nf;
        Vector3 aq = qe - a;
        float u = Vector3.Dot(Vector3.Cross(aq, e1), face), w = Vector3.Dot(Vector3.Cross(e0, aq), face);
        return u >= 0 && w >= 0 && u + w <= ff;
    }

    /// <summary>Clips the segment x0 x1, dropped onto the triangle's plane, to the triangle: [lo, hi] along it.</summary>
    private static bool Clip(Vector3 a, Vector3 e0, Vector3 e1, Vector3 face, float ff, Vector3 x0, Vector3 x1, ref float lo, ref float hi)
    {
        // Barycentric weights are linear along the segment; dropping along the face normal leaves them unchanged.
        Vector3 r0 = x0 - a, r1 = x1 - a;
        float u0 = Vector3.Dot(Vector3.Cross(r0, e1), face), u1 = Vector3.Dot(Vector3.Cross(r1, e1), face);
        float w0 = Vector3.Dot(Vector3.Cross(e0, r0), face), w1 = Vector3.Dot(Vector3.Cross(e0, r1), face);
        return Narrow(u0, u1, ref lo, ref hi) && Narrow(w0, w1, ref lo, ref hi) && Narrow(ff - u0 - w0, ff - u1 - w1, ref lo, ref hi);
    }

    /// <summary>Narrows [lo, hi] to where f0 + t (f1 - f0) is not negative.</summary>
    private static bool Narrow(float f0, float f1, ref float lo, ref float hi)
    {
        if (f0 < 0 && f1 < 0) return false;
        if (f0 < 0) lo = MathF.Max(lo, f0 / (f0 - f1));
        else if (f1 < 0) hi = MathF.Min(hi, f0 / (f0 - f1));
        return lo <= hi;
    }

    /// <summary>
    /// The feature the shape point q lies on: 0 a point, 1 a straight edge from a to b, 2 a flat face with outward
    /// normal a (toward the wheel point p), 4 a cylinder's rim, 5 its side, 3 unknown.
    /// </summary>
    private static int Feature(in ShapePair pair, in Simplex simplex, Vector3 q, Vector3 p, out Vector3 a, out Vector3 b)
    {
        a = b = default;
        Vector3 c = pair.Centre, rel = q - c;
        switch (pair.Kind)
        {
            case ShapeKind.Sphere:
                return 0;
            case ShapeKind.Capsule:
                a = c - new Vector3(0, pair.Half.Y, 0);
                b = c + new Vector3(0, pair.Half.Y, 0);
                return 1;
            case ShapeKind.Box:
            {
                Vector3 h = pair.Half;
                bool x = MathF.Abs(rel.X) >= h.X, y = MathF.Abs(rel.Y) >= h.Y, z = MathF.Abs(rel.Z) >= h.Z;
                int bounds = (x ? 1 : 0) + (y ? 1 : 0) + (z ? 1 : 0);
                if (bounds == 3) return 0;
                if (bounds == 2)
                {
                    Vector3 free = !x ? new Vector3(h.X, 0, 0) : !y ? new Vector3(0, h.Y, 0) : new Vector3(0, 0, h.Z);
                    Vector3 middle = q - (!x ? new Vector3(rel.X, 0, 0) : !y ? new Vector3(0, rel.Y, 0) : new Vector3(0, 0, rel.Z));
                    a = middle - free;
                    b = middle + free;
                    return 1;
                }
                if (bounds == 0) return 3;
                a = x ? new Vector3(MathF.Sign(rel.X), 0, 0) : y ? new Vector3(0, MathF.Sign(rel.Y), 0) : new Vector3(0, 0, MathF.Sign(rel.Z));
                return 2;
            }
            case ShapeKind.Cylinder:
            {
                float radial = MathF.Sqrt(rel.X * rel.X + rel.Z * rel.Z);
                bool side = radial >= pair.Half.X * (1 - 1e-6f), cap = MathF.Abs(rel.Y) >= pair.Half.Y;
                if (side && cap) return 4;
                if (side) return 5;
                if (!cap) return 3;
                a = new Vector3(0, MathF.Sign(rel.Y), 0);
                return 2;
            }
            case ShapeKind.Triangle:
            {
                ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, 3);
                return TriangleFeature(c + v[0], c + v[1], c + v[2], q, p, out a, out b);
            }
            default:
                return 3;
        }
    }

    private static int TriangleFeature(Vector3 t0, Vector3 t1, Vector3 t2, Vector3 q, Vector3 p, out Vector3 a, out Vector3 b)
    {
        a = b = default;
        float scale = 1e-6f * MathF.Max(1, MathF.Max((t1 - t0).Length(), (t2 - t0).Length()));
        bool e01 = SegmentDistance(q, t0, t1) <= scale, e12 = SegmentDistance(q, t1, t2) <= scale, e20 = SegmentDistance(q, t2, t0) <= scale;
        int edges = (e01 ? 1 : 0) + (e12 ? 1 : 0) + (e20 ? 1 : 0);
        if (edges >= 2) return 0;
        if (edges == 1)
        {
            (a, b) = e01 ? (t0, t1) : e12 ? (t1, t2) : (t2, t0);
            return 1;
        }
        Vector3 n = Vector3.Cross(t1 - t0, t2 - t0);
        float length = n.Length();
        if (!(length > 0)) return 3;
        a = n / length;
        if (Vector3.Dot(a, p - q) < 0) a = -a;
        b = t0;
        return 2;
    }

    /// <summary>
    /// The pair on a flat face through q with outward normal n: under the tread, the tread's line on the face's side
    /// bisected over where the shape is; facing a cap, the disc; otherwise the cylinder's farthest point toward it.
    /// False when that point is not over the face (an edge is then nearest).
    /// </summary>
    private static bool OnFace(in ShapePair pair, in Simplex simplex, Vector3 q, Vector3 n, out Vector3 pe, out Vector3 qe)
    {
        float along = Vector3.Dot(n, pair.Axle);
        if (MathF.Abs(along) < FlatSine)
        {
            Vector3 down = along * pair.Axle - n;
            Vector3 rim = pair.Offset + pair.CoreRadius / down.Length() * down;
            float t = NearestAlongLine(pair, simplex, rim, n);
            pe = rim + t * pair.Axle;
        }
        else if (MathF.Abs(along) > 0.9999f)
        {
            // Facing a cap: the disc's point over q.
            Vector3 outward = along < 0 ? pair.Axle : -pair.Axle;
            Vector3 rel = q - pair.Offset;
            Vector3 across = rel - Vector3.Dot(rel, pair.Axle) * pair.Axle;
            float length = across.Length();
            if (length > pair.CoreRadius) across *= pair.CoreRadius / length;
            pe = pair.Offset + pair.CoreHalfWidth * outward + across;
        }
        else
            pe = pair.WheelSupport(-n);
        float height = Vector3.Dot(n, pe - q);
        qe = pe - height * n;
        if (!(height > 0)) return false;
        // Still on the shape: its exact point under pe is where pe dropped.
        Vector3 check = Near(pair, simplex, pe, n);
        return Vector3.DistanceSquared(check, qe) <= 1e-12f * MathF.Max(1, Vector3.Dot(qe - pair.Centre, qe - pair.Centre));
    }

    /// <summary>
    /// The point of a cylinder's rim (the circle q lies on) nearest the wheel: the slope of the distance along the
    /// circle bisected over a small arc around q, which the search's point lies well within. False when the arc does
    /// not hold the minimum.
    /// </summary>
    private static bool OnRim(in ShapePair pair, Vector3 q, out Vector3 pe, out Vector3 qe)
    {
        Vector3 rel = q - pair.Centre;
        Vector3 centre = pair.Centre + new Vector3(0, MathF.Sign(rel.Y) * pair.Half.Y, 0);
        pe = qe = default;
        if (!OnCircle(pair, centre, MathF.Atan2(rel.Z, rel.X), out float angle)) return false;
        qe = centre + pair.Half.X * new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        pe = WheelNearest(pair, qe);
        return true;
    }

    /// <summary>
    /// The point of a cylinder's side nearest the wheel: around the circle at q's height, then along the side line
    /// there, and again, as the side curves only one way.
    /// </summary>
    private static bool OnSide(in ShapePair pair, Vector3 q, out Vector3 pe, out Vector3 qe)
    {
        Vector3 rel = q - pair.Centre;
        float angle = MathF.Atan2(rel.Z, rel.X), height = rel.Y;
        pe = qe = default;
        for (int round = 0; round < 3; round++)
        {
            if (!OnCircle(pair, pair.Centre + new Vector3(0, height, 0), angle, out angle)) return false;
            Vector3 radial = pair.Half.X * new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            OnSegment(pair, pair.Centre + radial - new Vector3(0, pair.Half.Y, 0), pair.Centre + radial + new Vector3(0, pair.Half.Y, 0), out pe, out qe);
            height = qe.Y - pair.Centre.Y;
        }
        return true;
    }

    /// <summary>
    /// The angle on the shape's circle (radius Half.X about the local Y axis through centre) nearest the wheel: the
    /// slope of the distance bisected over a small arc around the start, which the search's point lies well within.
    /// </summary>
    private static bool OnCircle(in ShapePair pair, Vector3 centre, float start, out float angle)
    {
        float lo = start - 0.2f, hi = start + 0.2f;
        angle = start;
        if (CircleSlope(pair, centre, lo) >= 0 || CircleSlope(pair, centre, hi) <= 0) return false;
        for (int i = 0; i < 32; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (CircleSlope(pair, centre, mid) > 0) hi = mid;
            else lo = mid;
        }
        angle = 0.5f * (lo + hi);
        return true;
    }

    private static float CircleSlope(in ShapePair pair, Vector3 centre, float angle)
    {
        Vector3 x = centre + pair.Half.X * new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
        Vector3 tangent = new(-MathF.Sin(angle), 0, MathF.Cos(angle));
        return Vector3.Dot(tangent, x - WheelNearest(pair, x));
    }

    /// <summary>Nearest points taken in turns, for the curves of a shape.</summary>
    private static void TakeTurns(in ShapePair pair, in Simplex simplex, ref GjkResult g)
    {
        Vector3 q = g.PointB;
        for (int round = 0; round < 6; round++)
        {
            Vector3 p = WheelNearest(pair, q);
            if (p == q) return;
            Vector3 next = Near(pair, simplex, p, g.Normal);
            if (!Set(pair, ref g, p, next)) return;
            if (Vector3.DistanceSquared(next, q) < 1e-14f) return;
            q = next;
        }
    }

    private static Vector3 Near(in ShapePair pair, in Simplex simplex, Vector3 p, Vector3 toward) =>
        pair.Kind == ShapeKind.Hull ? OnFeature(simplex, p) : CorePoint(pair, p, toward);

    /// <summary>
    /// Where along the tread's line (rim + t axle, |t| up to the half width) the shape is nearest. The squared
    /// distance to a convex body is convex along a line, with slope 2 axle.(p - nearest point), so the slope's sign is
    /// bisected: exact to float where the distance itself would only give the square root of float's precision.
    /// </summary>
    private static float NearestAlongLine(in ShapePair pair, in Simplex simplex, Vector3 rim, Vector3 toward)
    {
        float lo = -pair.CoreHalfWidth, hi = pair.CoreHalfWidth;
        if (Slope(pair, simplex, rim + lo * pair.Axle, toward) >= 0) return lo;
        if (Slope(pair, simplex, rim + hi * pair.Axle, toward) <= 0) return hi;
        for (int i = 0; i < 32 && hi - lo > 1e-7f; i++)
        {
            float mid = 0.5f * (lo + hi);
            float slope = Slope(pair, simplex, rim + mid * pair.Axle, toward);
            if (slope == 0) return mid;
            if (slope > 0) hi = mid;
            else lo = mid;
        }
        return 0.5f * (lo + hi);
    }

    private static float Slope(in ShapePair pair, in Simplex simplex, Vector3 p, Vector3 toward) =>
        Vector3.Dot(pair.Axle, p - Near(pair, simplex, p, toward));

    /// <summary>The inner cylinder's point nearest x (x itself inside).</summary>
    private static Vector3 WheelNearest(in ShapePair pair, Vector3 x)
    {
        Vector3 rel = x - pair.Offset;
        float along = Vector3.Dot(rel, pair.Axle);
        Vector3 across = rel - along * pair.Axle;
        float length = across.Length();
        if (length > pair.CoreRadius) across *= pair.CoreRadius / length;
        return pair.Offset + Math.Clamp(along, -pair.CoreHalfWidth, pair.CoreHalfWidth) * pair.Axle + across;
    }

    /// <summary><paramref name="x"/> less its nearest point of the inner cylinder, computed without cancellation.</summary>
    private static Vector3 WheelGap(in ShapePair pair, Vector3 x)
    {
        Vector3 rel = x - pair.Offset;
        float along = Vector3.Dot(rel, pair.Axle);
        Vector3 across = rel - along * pair.Axle;
        float length = across.Length();
        Vector3 gap = length > pair.CoreRadius ? across * ((length - pair.CoreRadius) / length) : Vector3.Zero;
        return gap + (along - Math.Clamp(along, -pair.CoreHalfWidth, pair.CoreHalfWidth)) * pair.Axle;
    }

    private static float SegmentDistance(Vector3 x, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float t = Math.Clamp(Vector3.Dot(x - a, ab) / MathF.Max(Vector3.Dot(ab, ab), 1e-30f), 0, 1);
        return (a + t * ab - x).Length();
    }

    /// <summary>The point of segment ab nearest the cylinder, by bisecting the slope of the distance (convex along it).</summary>
    private static bool OnSegment(in ShapePair pair, Vector3 a, Vector3 b, out Vector3 pe, out Vector3 qe)
    {
        Vector3 ab = b - a;
        float abLength = ab.Length();
        float lo = 0, hi = 1, s;
        float flo = Vector3.Dot(ab, a - WheelNearest(pair, a)), fhi = Vector3.Dot(ab, b - WheelNearest(pair, b));
        if (flo >= 0) s = 0;
        else if (fhi <= 0) s = 1;
        else
        {
            // Regula falsi with the Illinois halving: the slope is smooth in pieces, so this takes a few steps
            // where bisection takes thirty. A step that rounds onto an end of the bracket (one end's slope many
            // orders below the other's, as for an edge lying along the tread close to it) halves the bracket
            // instead: stopping there left the point up to millimetres short and tilted the normal by degrees.
            int side = 0;
            s = 0.5f;
            for (int i = 0; i < 60 && hi - lo > 1e-7f; i++)
            {
                s = lo - flo * (hi - lo) / (fhi - flo);
                if (!(s > lo && s < hi))
                {
                    s = 0.5f * (lo + hi);
                    if (!(s > lo && s < hi)) break;
                    side = 0;
                }
                Vector3 x = a + s * ab;
                Vector3 gap = x - WheelNearest(pair, x);
                float f = Vector3.Dot(ab, gap);
                // Level to float noise (an edge along the axle): any point here is as near; moving on only stirs the noise.
                if (MathF.Abs(f) <= 1e-6f * abLength * gap.Length()) break;
                if (f > 0)
                {
                    hi = s;
                    fhi = f;
                    if (side == 1) flo *= 0.5f;
                    side = 1;
                }
                else if (f < 0)
                {
                    lo = s;
                    flo = f;
                    if (side == -1) fhi *= 0.5f;
                    side = -1;
                }
                else break;
            }
        }
        qe = a + s * ab;
        pe = WheelNearest(pair, qe);
        return true;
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

    /// <summary>
    /// A sphere's core is its centre, a point: its distance to the inner cylinder in closed form (nearest of side, caps
    /// and rim; inside, minus the nearer way out through side or caps), with no search and no memory, so the same pose
    /// always gives the same answer. <paramref name="normal"/> is the wheel's way out; <paramref name="along"/> the
    /// axle coordinate of the wheel's nearest point.
    /// </summary>
    private static void Sphere(in ShapePair pair, out Vector3 normal, out float core, out float along)
    {
        Vector3 p = pair.Centre - pair.Offset;
        float a = Vector3.Dot(p, pair.Axle);
        Vector3 radial = p - a * pair.Axle;
        float rho = radial.Length();
        float h = pair.CoreHalfWidth, r = pair.CoreRadius;
        if (MathF.Abs(a) <= h && rho <= r)
        {
            along = a;
            float side = r - rho, cap = h - MathF.Abs(a);
            if (side < cap && rho > 1e-9f)
            {
                normal = -radial / rho;
                core = -side;
            }
            else
            {
                normal = a >= 0 ? -pair.Axle : pair.Axle;
                core = -cap;
            }
            return;
        }
        along = Math.Clamp(a, -h, h);
        Vector3 nearest = along * pair.Axle + (rho > r ? radial * (r / rho) : radial);
        Vector3 gap = nearest - p;
        core = gap.Length();
        normal = gap / core;
    }

    /// <summary>The single closest contact, whatever the angle; depth may be negative (apart).</summary>
    private static void Single(in Tread tread, in ShapePair pair, out Vector3 normal, out Vector3 point, out float depth,
        out int iterations)
    {
        if (pair.Kind == ShapeKind.Sphere)
        {
            Sphere(pair, out normal, out float score, out _);
            iterations = 0;
            point = pair.Centre + pair.Rounding * normal;
            depth = tread.Rounding - (score - pair.Rounding);
            return;
        }
        GjkResult g = Gjk.Distance(pair, -pair.Centre, out Simplex simplex);
        iterations = g.Iterations;
        if (NeedsWayOut(pair, simplex, ref g) && WayOut(tread, pair, g, default, false, out normal, out point, out depth))
            return;
        float core = g.Distance;
        normal = g.Normal;
        point = g.PointB + pair.Rounding * normal;
        depth = tread.Rounding - (core - pair.Rounding);
    }

    /// <summary>
    /// For overlapping or nearly touching cores, grow the inner cylinder by <see cref="CoreGrow"/> so that the
    /// expanding polytope finds the least way out. Measure depth along that direction on the original cores.
    /// A continuous crossing of a thin plate can restrict the direction to the entry side remembered in
    /// <paramref name="came"/>. False when the polytope cannot be built.
    /// </summary>
    private static bool WayOut(in Tread tread, in ShapePair pair, in GjkResult first, Vector3 came, bool sided, out Vector3 normal,
        out Vector3 point, out float depth)
    {
        normal = point = default;
        depth = 0;
        ShapePair grown = pair;
        grown.Grow = CoreGrow;
        // For a given pose, build the same polytope and contact witness regardless of the distance search's history.
        Vector3 hint = first.Overlap ? default : first.V;
        GjkResult g = Gjk.Distance(grown, hint.LengthSquared() > 1e-20f ? hint : -pair.Centre, out Simplex simplex);
        if (!g.Overlap) return false;
        Vector3 from = came.LengthSquared() > 1e-20f ? Vector3.Normalize(came) : default;
        Vector3 side = default;
        bool thin = sided && Thin(pair) && from != default && PastMiddle(pair, from, out side);
        if (!Epa.WayOut(grown, simplex, hint, thin ? from : default, 0, true, CoreGrow,
                out Vector3 n, out _, out Vector3 local, out _, out bool hasLocal))
            return false;
        // The memory picks the side only where the least way out goes through the plate to its far face; one over an
        // edge leaves the plate as it is, and so does any way out of the side the wheel came from.
        thin = thin && Vector3.Dot(n, side) < -ThroughCos;
        if (thin)
        {
            if (!hasLocal) return false;
            n = local;
        }
        // Which directions may be taken: a plate pressed past its middle is left only on the side the wheel came
        // from; everywhere else the least way out wins, whatever the memory says.
        Vector3 cone = thin ? from : default;
        float coneCos = thin ? 0 : -2;
        n = Sharpen(pair, n, cone, coneCos);
        float best = (float)ClearExact(pair, n);
        if (pair.Kind == ShapeKind.Box && WholeClear(pair, n) > best + 1e-4f)
        {
            // The box was cut down around the wheel; a wheel deep inside a large one must not leave through a cut face.
            best = float.MaxValue;
            for (int k = 0; k < 6; k++)
            {
                Vector3 axis = (k & 1) == 0 ? Unit(k >> 1) : -Unit(k >> 1);
                if (thin && Vector3.Dot(axis, from) < 0) continue;
                float clear = WholeClear(pair, axis);
                if (clear < best)
                {
                    best = clear;
                    n = axis;
                }
            }
        }
        normal = n;
        // Negative when the cores are just apart: then it is minus their distance, as the search gives.
        depth = tread.Rounding + best;
        // The force acts at the shape's point nearest the wheel's lowest one: where touching cores meet, so it moves
        // on smoothly as they overlap.
        point = CorePoint(pair, WheelLowest(pair, n), n) + pair.Rounding * n;
        return true;
    }

    /// <summary>
    /// The polytope's facets leave the way out rough: its clearance is within <see cref="Epa"/>'s tolerance of the
    /// least, but on a flat minimum the direction can be off by degrees, and the force with it. The least clearance
    /// lies along a direction a pair of features makes, so those are measured exactly and the least taken: a face's
    /// normal, an edge across the axle, a vertex straight away from the axle, the axle itself (a cap), and the closest
    /// points of the wheel lifted clear along the way out (a curved shape). Every direction's clearance is at least
    /// the least, so the pick is never deeper than the polytope's own. Only directions within acos
    /// <paramref name="coneCos"/> of <paramref name="cone"/> count. (Taking the lifted closest points alone, as before,
    /// put the depth up to millimetres too deep near an edge, and the warm and cold searches apart.)
    /// </summary>
    [SkipLocalsInit]
    private static Vector3 Sharpen(in ShapePair pair, Vector3 n, Vector3 cone, float coneCos)
    {
        double best = ClearExact(pair, n);
        bool rough = true;
        Vector3 a = pair.Axle, o = pair.Offset;
        Try(pair, a, cone, coneCos, ref best, ref n, ref rough);
        Try(pair, -a, cone, coneCos, ref best, ref n, ref rough);
        Span<Vector3> v = stackalloc Vector3[HullTop];
        int k = 0;
        switch (pair.Kind)
        {
            case ShapeKind.Hull:
            {
                Span<int> top = stackalloc int[HullTop];
                k = TopVertices(pair, n, top, false);
                for (int i = 0; i < k; i++) v[i] = pair.Centre + pair.Vertices[pair.First + top[i]];
                break;
            }
            case ShapeKind.Triangle:
                k = 3;
                for (int i = 0; i < 3; i++) v[i] = pair.Centre + pair.Vertices[pair.First + i];
                break;
            case ShapeKind.Capsule:
                k = 2;
                v[0] = pair.Centre - new Vector3(0, pair.Half.Y, 0);
                v[1] = pair.Centre + new Vector3(0, pair.Half.Y, 0);
                break;
            case ShapeKind.Box:
            {
                // The four corners standing highest along the way out: the face, edge or corner it leaves.
                Vector3 h = pair.Half;
                Vector3 s = new(n.X >= 0 ? h.X : -h.X, n.Y >= 0 ? h.Y : -h.Y, n.Z >= 0 ? h.Z : -h.Z);
                Vector3 ax = new(MathF.Abs(n.X) * h.X, MathF.Abs(n.Y) * h.Y, MathF.Abs(n.Z) * h.Z);
                // Flip the two axes along which the box stands least high: their corners are the next highest.
                int lo = ax.X <= ax.Y && ax.X <= ax.Z ? 0 : ax.Y <= ax.Z ? 1 : 2;
                int mid = lo == 0 ? (ax.Y <= ax.Z ? 1 : 2) : lo == 1 ? (ax.X <= ax.Z ? 0 : 2) : (ax.X <= ax.Y ? 0 : 1);
                k = 4;
                v[0] = pair.Centre + s;
                v[1] = pair.Centre + Flip(s, lo);
                v[2] = pair.Centre + Flip(s, mid);
                v[3] = pair.Centre + Flip(Flip(s, lo), mid);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 axis = Unit(i);
                    Try(pair, axis, cone, coneCos, ref best, ref n, ref rough);
                    Try(pair, -axis, cone, coneCos, ref best, ref n, ref rough);
                }
                break;
            }
            case ShapeKind.Cylinder:
            {
                // Caps, and side against side.
                Try(pair, Vector3.UnitY, cone, coneCos, ref best, ref n, ref rough);
                Try(pair, -Vector3.UnitY, cone, coneCos, ref best, ref n, ref rough);
                Vector3 c = Vector3.Cross(Vector3.UnitY, a);
                Try(pair, c, cone, coneCos, ref best, ref n, ref rough);
                Try(pair, -c, cone, coneCos, ref best, ref n, ref rough);
                break;
            }
        }
        for (int i = 0; i < k; i++)
        {
            // A vertex against the side: straight away from the axle.
            Vector3 r = o - v[i];
            Try(pair, r - Vector3.Dot(r, a) * a, cone, coneCos, ref best, ref n, ref rough);
            for (int j = i + 1; j < k; j++)
            {
                // An edge against the side's straight line.
                Vector3 c = Vector3.Cross(v[j] - v[i], a);
                Try(pair, c, cone, coneCos, ref best, ref n, ref rough);
                Try(pair, -c, cone, coneCos, ref best, ref n, ref rough);
                for (int l = j + 1; l < k; l++)
                {
                    // A face against a rim point or a cap.
                    Vector3 f = Vector3.Cross(v[j] - v[i], v[l] - v[i]);
                    Try(pair, f, cone, coneCos, ref best, ref n, ref rough);
                    Try(pair, -f, cone, coneCos, ref best, ref n, ref rough);
                }
            }
        }
        // A curved shape or an edge against the rim: the closest points with the wheel lifted clear along the way out.
        for (int i = 0; i < Lifts; i++)
        {
            ShapePair lifted = pair;
            lifted.Offset = pair.Offset + (Clear(pair, n) + CoreTouch) * n;
            GjkResult apart = Gjk.Distance(lifted, n, out Simplex near);
            if (apart.Overlap || !(apart.Distance > 0)) break;
            Polish(lifted, near, ref apart);
            Vector3 before = n;
            Try(pair, apart.Normal, cone, coneCos, ref best, ref n, ref rough);
            if (n == before) break;
        }
        if (best > DeepSettle) Settle(pair, cone, coneCos, ref best, ref n, ref rough);
        return n;
    }

    /// <summary>
    /// Deep in, the force's place hangs from the direction by the wheel's whole reach, and near the axle (the flat
    /// side against the shape) by the reach over the little the direction leans off it: a lift leaves a least that is
    /// flat to rounding off by up to 1e-3 rad, millimetres of place, and the warm and cold searches apart. A pattern
    /// search on the sphere (eight directions, the step halved from 1e-3 to 1e-7 rad where none clears less) settles
    /// it; it follows a ridge between features too, where a Newton step would not.
    /// </summary>
    private static void Settle(in ShapePair pair, Vector3 cone, float coneCos, ref double best, ref Vector3 n, ref bool rough)
    {
        for (int round = 0; round < 3; round++)
        {
            Vector3 before = n;
            Compass(pair, cone, coneCos, ref best, ref n, ref rough);
            // A least on a ridge between two features: followed along the great circle square to the edge that makes
            // it (the axle's rims, a round shape's axis, the edge between a box's, triangle's or hull's top corners).
            Along(pair, pair.Axle, cone, coneCos, ref best, ref n, ref rough);
            switch (pair.Kind)
            {
                case ShapeKind.Capsule:
                case ShapeKind.Cylinder:
                    Along(pair, Vector3.UnitY, cone, coneCos, ref best, ref n, ref rough);
                    break;
                case ShapeKind.Box:
                    for (int i = 0; i < 3; i++) Along(pair, Unit(i), cone, coneCos, ref best, ref n, ref rough);
                    break;
                case ShapeKind.Triangle:
                {
                    ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, 3);
                    for (int i = 0; i < 3; i++) Along(pair, v[(i + 1) % 3] - v[i], cone, coneCos, ref best, ref n, ref rough);
                    break;
                }
                case ShapeKind.Hull:
                {
                    // The two corners standing highest along the way out.
                    ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, pair.Count);
                    int a = -1, b = -1;
                    float ha = float.MinValue, hb = float.MinValue;
                    for (int i = 0; i < v.Length; i++)
                    {
                        float h = Vector3.Dot(v[i], n);
                        if (h > ha) { b = a; hb = ha; a = i; ha = h; }
                        else if (h > hb) { b = i; hb = h; }
                    }
                    if (b >= 0) Along(pair, v[a] - v[b], cone, coneCos, ref best, ref n, ref rough);
                    break;
                }
            }
            if (n == before) return;
        }
    }

    /// <summary>The least along the great circle through <paramref name="n"/> square to <paramref name="edge"/>, searched close by.</summary>
    private static void Along(in ShapePair pair, Vector3 edge, Vector3 cone, float coneCos, ref double best, ref Vector3 n, ref bool rough)
    {
        float length = edge.Length();
        if (!(length > 1e-9f)) return;
        Vector3 e = edge / length;
        Vector3 on = n - Vector3.Dot(n, e) * e;
        if (!(on.LengthSquared() > 1e-6f)) return;
        on = Vector3.Normalize(on);
        if ((on - n).LengthSquared() > 1e-4f) return;   // not on this ridge
        Try(pair, on, cone, coneCos, ref best, ref n, ref rough);
        Vector3 w = Vector3.Cross(e, on);
        double t = 0;
        for (double step = 1e-3; step > 1e-8;)
        {
            Vector3 before = n;
            Vector3 lo = (float)Math.Cos(t - step) * on + (float)Math.Sin(t - step) * w;
            Try(pair, lo, cone, coneCos, ref best, ref n, ref rough);
            if (n != before) { t -= step; continue; }
            Vector3 hi = (float)Math.Cos(t + step) * on + (float)Math.Sin(t + step) * w;
            Try(pair, hi, cone, coneCos, ref best, ref n, ref rough);
            if (n != before) { t += step; continue; }
            step *= 0.5;
        }
    }

    private static void Compass(in ShapePair pair, Vector3 cone, float coneCos, ref double best, ref Vector3 n, ref bool rough)
    {
        Vector3 u = Vector3.Normalize(Vector3.Cross(n, MathF.Abs(n.X) < 0.6f ? Vector3.UnitX : Vector3.UnitY));
        Vector3 v = Vector3.Cross(n, u);
        const float Diagonal = 0.70710678f;
        int moves = 0;
        for (float step = 1e-3f; step > 1e-7f && moves < SettleMoves;)
        {
            Vector3 before = n;
            for (int k = 0; k < 8 && n == before; k++)
            {
                float a = (k & 1) == 0 ? 1 : Diagonal;
                Vector3 d = k switch { 0 => u, 1 => u + v, 2 => v, 3 => v - u, 4 => -u, 5 => -u - v, 6 => -v, _ => u - v };
                Try(pair, n + step * a * d, cone, coneCos, ref best, ref n, ref rough);
            }
            if (n == before) step *= 0.5f;
            else
            {
                moves++;
                // Keep the frame square to the new direction.
                u = Vector3.Normalize(u - Vector3.Dot(u, n) * n);
                v = Vector3.Cross(n, u);
            }
        }
    }

    /// <summary>Most moves <see cref="Settle"/> takes (each at most eight clearances).</summary>
    private const int SettleMoves = 40;

    private static Vector3 Flip(Vector3 s, int axis) =>
        axis == 0 ? new Vector3(-s.X, s.Y, s.Z) : axis == 1 ? new Vector3(s.X, -s.Y, s.Z) : new Vector3(s.X, s.Y, -s.Z);

    /// <summary>Takes <paramref name="d"/> (any length) when it is allowed and clears in less than the best so far.</summary>
    /// <summary>Clearances this close (m) are a tie to rounding.</summary>
    private const double RoughTie = 1e-8;

    private static void Try(in ShapePair pair, Vector3 d, Vector3 cone, float coneCos, ref double best, ref Vector3 n, ref bool rough)
    {
        float length = d.Length();
        if (!(length > 1e-12f)) return;
        d /= length;
        if (coneCos > -1 && Vector3.Dot(d, cone) < coneCos) return;
        double clear = ClearExact(pair, d);
        // The polytope's own direction is only rough: a feature's direction as good to rounding replaces it.
        if (clear < best || rough && clear <= best + RoughTie)
        {
            best = clear;
            n = d;
            rough = false;
        }
    }

    /// <summary>
    /// <see cref="Clear"/> summed in double, the wheel's support too. Near a smooth least the clearance changes by the
    /// square of the angle, so in float two directions a few hundredths of a degree apart read alike and the pick
    /// between them came down to rounding, turning the force a little from one step to the next.
    /// </summary>
    private static double ClearExact(in ShapePair pair, Vector3 n)
    {
        // Made unit in double too: a float's 6e-8 off unit outweighs the clearance's own change near its least.
        double nx = n.X, ny = n.Y, nz = n.Z, unit = 1 / Math.Sqrt(nx * nx + ny * ny + nz * nz);
        nx *= unit;
        ny *= unit;
        nz *= unit;
        double ax = pair.Axle.X, ay = pair.Axle.Y, az = pair.Axle.Z;
        // The wheel's support against n: the rim point farthest along -n.
        double along = -(nx * ax + ny * ay + nz * az);
        double cx = -nx - along * ax, cy = -ny - along * ay, cz = -nz - along * az;
        // The axle is unit only to float rounding: what is left along it is taken out once more, as in the support.
        double rest = cx * ax + cy * ay + cz * az;
        cx -= rest * ax;
        cy -= rest * ay;
        cz -= rest * az;
        double across = Math.Sqrt(cx * cx + cy * cy + cz * cz);
        double wx = pair.Offset.X, wy = pair.Offset.Y, wz = pair.Offset.Z;
        if (across > 1e-7 * Math.Abs(along))
        {
            double k = pair.CoreRadius / across;
            wx += cx * k;
            wy += cy * k;
            wz += cz * k;
        }
        double side = along > 0 ? pair.CoreHalfWidth : along < 0 ? -pair.CoreHalfWidth : 0;
        wx += side * ax;
        wy += side * ay;
        wz += side * az;
        Vector3 s = pair.ShapeSupport(n);
        return nx * (s.X - wx) + ny * (s.Y - wy) + nz * (s.Z - wz) + pair.Rounding;
    }

    private static Vector3 Unit(int axis) => axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;

    /// <summary>
    /// The hub lies beyond the plate's middle plane from the side <paramref name="from"/> (the remembered way out)
    /// leaves by (<paramref name="side"/>, the plate's unit normal on that side): only then has the wheel been pressed
    /// through the middle, and only then may the memory pick the side.
    /// </summary>
    private static bool PastMiddle(in ShapePair pair, Vector3 from, out Vector3 side)
    {
        Vector3 f, middle;
        if (pair.Kind == ShapeKind.Triangle)
        {
            ReadOnlySpan<Vector3> v = pair.Vertices.AsSpan(pair.First, 3);
            f = Vector3.Cross(v[1] - v[0], v[2] - v[0]);
            middle = pair.Centre + v[0];
        }
        else
        {
            Vector3 h = pair.WholeHalf;
            f = Unit(h.X <= h.Y && h.X <= h.Z ? 0 : h.Y <= h.Z ? 1 : 2);
            middle = pair.WholeCentre;
        }
        f = Vector3.Normalize(f);
        side = Vector3.Dot(from, f) < 0 ? -f : f;
        return Vector3.Dot(pair.Offset - middle, side) < 0;
    }

    /// <summary>A way out within 45 degrees of straight through a plate goes through it rather than over an edge.</summary>
    private const float ThroughCos = 0.7071f;

    /// <summary>A plate the wheel can be pressed past the middle of: a triangle, or a box thinner than the inner radius.</summary>
    private static bool Thin(in ShapePair pair) =>
        pair.Kind == ShapeKind.Triangle
        || pair.Kind == ShapeKind.Box && MathF.Min(pair.WholeHalf.X, MathF.Min(pair.WholeHalf.Y, pair.WholeHalf.Z)) < pair.CoreRadius;

    /// <summary>Beyond this the normal is along the axle: the flat side faces the shape and touches all over.</summary>
    private const float AxialCosine = 0.999999f;

    /// <summary>The wheel's lowest point against <paramref name="n"/>: its support, or a flat side's centre.</summary>
    private static Vector3 WheelLowest(in ShapePair pair, Vector3 n)
    {
        float along = Vector3.Dot(n, pair.Axle);
        return MathF.Abs(along) > AxialCosine ? pair.Offset - MathF.Sign(along) * pair.CoreHalfWidth * pair.Axle : pair.WheelSupport(-n);
    }

    /// <summary>How far the wheel must move along <paramref name="n"/> to clear the shape (negative: already clear).</summary>
    private static float Clear(in ShapePair pair, Vector3 n) => Vector3.Dot(n, Lowest(pair, n));

    /// <summary>The support point of the shape less the wheel's inner cylinder along <paramref name="n"/>.</summary>
    private static Vector3 Lowest(in ShapePair pair, Vector3 n) =>
        pair.ShapeSupport(n) + pair.Rounding * n - pair.WheelSupport(-n);

    /// <summary>The clearance against the whole box, before it was cut down around the wheel.</summary>
    private static float WholeClear(in ShapePair pair, Vector3 n) =>
        Vector3.Dot(n, pair.WholeCentre) + Vector3.Dot(Vector3.Abs(n), pair.WholeHalf) + pair.Rounding
        - Vector3.Dot(n, pair.WheelSupport(-n));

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

    /// <summary>
    /// Copies the hits found, shape by shape. When they do not all fit, the shapes pressing deepest (their hits' depths
    /// summed) are kept, each as a unit: a wheel standing on a face keeps both its hits, or where one place is left
    /// they become one hit at their centre of pressure, so the force and where it acts stay the same.
    /// </summary>
    [SkipLocalsInit]
    private static int Keep(Span<WheelHit> hits, ReadOnlySpan<WheelHit> found, ReadOnlySpan<int> starts)
    {
        if (found.Length <= hits.Length)
        {
            found.CopyTo(hits);
            return found.Length;
        }
        int groups = starts.Length;
        Span<int> order = stackalloc int[ObstacleSet.MaxObstacles];
        Span<float> weight = stackalloc float[ObstacleSet.MaxObstacles];
        Span<int> chosen = stackalloc int[ObstacleSet.MaxObstacles];
        for (int g = 0; g < groups; g++)
        {
            int end = g + 1 < groups ? starts[g + 1] : found.Length;
            float depth = 0;
            for (int k = starts[g]; k < end; k++) depth += found[k].Depth;
            weight[g] = depth;
            chosen[g] = 0;
            int at = g;
            for (; at > 0 && weight[order[at - 1]] < depth; at--) order[at] = order[at - 1];
            order[at] = g;
        }
        int room = hits.Length;
        for (int i = 0; i < groups && room > 0; i++)
        {
            int g = order[i];
            int size = Math.Min((g + 1 < groups ? starts[g + 1] : found.Length) - starts[g], room);
            chosen[g] = size;
            room -= size;
        }
        int kept = 0;
        for (int g = 0; g < groups; g++)
        {
            if (chosen[g] == 0) continue;
            int start = starts[g], end = g + 1 < groups ? starts[g + 1] : found.Length;
            if (chosen[g] == end - start)
            {
                for (int k = start; k < end; k++) hits[kept++] = found[k];
                continue;
            }
            WheelHit one = found[start];
            if (weight[g] > 0)
            {
                Vector3 point = default, normal = default;
                for (int k = start; k < end; k++)
                {
                    point += found[k].Depth * found[k].Point;
                    normal += found[k].Depth * found[k].Normal;
                }
                one.Point = point / weight[g];
                one.Normal = Vector3.Normalize(normal);
                one.Depth = weight[g];
            }
            hits[kept++] = one;
        }
        return kept;
    }
}
