using System.Diagnostics;
using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Lab;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>Wheels against solid shapes: docs/rovers/physics.md, "Obstacles", and the shape rows of "Checks".</summary>
internal static partial class ObstacleTests
{
    private const float Deg = MathF.PI / 180f;
    private static readonly Vector3 Up = Vector3.UnitY;

    public static readonly (string, Action)[] All =
    [
        ("Every_shape_against_brute_force", Every_shape_against_brute_force),
        ("Hull_vertices_are_rotated_with_the_shape", Hull_vertices_are_rotated_with_the_shape),
        ("Deep_overlap_returns_a_finite_push_out", Deep_overlap_returns_a_finite_push_out),
        ("Degenerate_and_touching_shapes_finish_in_32_iterations", Degenerate_and_touching_shapes_finish_in_32_iterations),
        ("Flat_wheel_on_a_face_gets_two_even_contacts", Flat_wheel_on_a_face_gets_two_even_contacts),
        ("Contacts_do_not_jump_while_rolling_on_a_floor", Contacts_do_not_jump_while_rolling_on_a_floor),
        ("Contacts_do_not_jump_while_tilting_or_crossing_an_edge", Contacts_do_not_jump_while_tilting_or_crossing_an_edge),
        ("Contacts_do_not_jump_as_the_core_first_overlaps", Contacts_do_not_jump_as_the_core_first_overlaps),
        ("Thin_plates_push_back_the_way_the_wheel_came", Thin_plates_push_back_the_way_the_wheel_came),
        ("Fast_relative_sweeps_keep_the_entry_side_of_thin_plates", Fast_relative_sweeps_keep_the_entry_side_of_thin_plates),
        ("Too_few_places_keep_a_flat_pair_whole", Too_few_places_keep_a_flat_pair_whole),
        ("Rock_contacts_do_not_jump_near_core_touch", Rock_contacts_do_not_jump_near_core_touch),
        ("Near_core_touch_costs_few_searches", Near_core_touch_costs_few_searches),
        ("Wheel_half_over_an_edge_touches_only_on_the_shape", Wheel_half_over_an_edge_touches_only_on_the_shape),
        ("First_touch_never_passes_a_shape", First_touch_never_passes_a_shape),
        ("Floor_pieces_weigh_like_one_floor", Floor_pieces_weigh_like_one_floor),
        ("Kerbs_and_boulders_are_not_floor", Kerbs_and_boulders_are_not_floor),
        ("Warm_start_changes_only_the_time", Warm_start_changes_only_the_time),
        ("Find_allocates_nothing", Find_allocates_nothing),
        ("Obstacle_benchmark", Obstacle_benchmark),
    ];

    // ---- shapes ----

    private static ConvexShape Shape(ShapeKind kind, Vector3 position, Quaternion orientation, Vector3 half) =>
        new() { Kind = kind, Position = position, Orientation = orientation, HalfSize = half, Grip = 0.7f };

    private static ConvexShape Vertices(ObstacleSet set, ShapeKind kind, ReadOnlySpan<Vector3> vertices, Vector3 position,
        Quaternion orientation)
    {
        var s = Shape(kind, position, orientation, default);
        s.FirstVertex = set.AddVertices(vertices);
        s.VertexCount = vertices.Length;
        return s;
    }

    private static Vector3[] RockVertices(Random random, int count, Vector3 radii)
    {
        var v = new Vector3[count];
        for (int i = 0; i < count; i++) v[i] = RandomUnit(random) * radii * (0.8f + 0.2f * random.NextSingle());
        return v;
    }

    private static Vector3[] Centred(Vector3[] v)
    {
        Vector3 mean = default;
        foreach (var p in v) mean += p / v.Length;
        for (int i = 0; i < v.Length; i++) v[i] -= mean;
        return v;
    }

    private static Vector3[] BoxVertices(Vector3 half)
    {
        var v = new Vector3[8];
        for (int i = 0; i < 8; i++)
            v[i] = new Vector3((i & 1) != 0 ? half.X : -half.X, (i & 2) != 0 ? half.Y : -half.Y, (i & 4) != 0 ? half.Z : -half.Z);
        return v;
    }

    private static Vector3 RandomUnit(Random random)
    {
        while (true)
        {
            var v = new Vector3(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
            float l = v.LengthSquared();
            if (l > 0.01f && l <= 1) return v / MathF.Sqrt(l);
        }
    }

    private static Quaternion RandomRotation(Random random)
    {
        var q = new Quaternion(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1,
            random.NextSingle() * 2 - 1);
        return q.LengthSquared() < 1e-3f ? Quaternion.Identity : Quaternion.Normalize(q);
    }

    private static float Rounding(WheelSpec w) => MathF.Min(0.25f * w.Radius, 0.45f * w.Width);
    private static float CoreHalfWidth(WheelSpec w) => 0.5f * w.Width - Rounding(w);

    // ---- reference: the distance between convex sets is the largest separation over directions ----

    /// <summary>Support of the wheel's inner cylinder, written out again for the reference.</summary>
    private static Vector3 WheelSupport(WheelSpec w, Vector3 hub, Vector3 axle, Vector3 d)
    {
        float m = Rounding(w);
        Vector3 across = d - Vector3.Dot(d, axle) * axle;
        across -= Vector3.Dot(across, axle) * axle;
        Vector3 p = hub;
        // Along the axle the whole cap is a support; rounding left over must not pick a rim point.
        if (across.LengthSquared() > 1e-10f * d.LengthSquared()) p += Vector3.Normalize(across) * (w.Radius - m);
        return p + MathF.Sign(Vector3.Dot(d, axle)) * (0.5f * w.Width - m) * axle;
    }

    /// <summary>Support of a shape's core in world axes from its world vertices or axes; also its rounding.</summary>
    private static Func<Vector3, Vector3> ShapeSupport(ObstacleSet set, int index, out float rounding)
    {
        var s = set[index];
        Vector3 ex = Vector3.Transform(Vector3.UnitX, s.Orientation), ey = Vector3.Transform(Vector3.UnitY, s.Orientation),
            ez = Vector3.Transform(Vector3.UnitZ, s.Orientation);
        Vector3 p = s.Position, h = s.HalfSize;
        rounding = 0;
        switch (s.Kind)
        {
            case ShapeKind.Sphere:
                rounding = h.X;
                return _ => p;
            case ShapeKind.Capsule:
                rounding = h.X;
                return d => p + (Vector3.Dot(d, ey) >= 0 ? h.Y : -h.Y) * ey;
            case ShapeKind.Box:
                return d => p + MathF.Sign(Vector3.Dot(d, ex)) * h.X * ex + MathF.Sign(Vector3.Dot(d, ey)) * h.Y * ey
                    + MathF.Sign(Vector3.Dot(d, ez)) * h.Z * ez;
            case ShapeKind.Cylinder:
                return d =>
                {
                    Vector3 across = d - Vector3.Dot(d, ey) * ey;
                    across -= Vector3.Dot(across, ey) * ey;
                    Vector3 q = p + MathF.Sign(Vector3.Dot(d, ey)) * h.Y * ey;
                    return across.LengthSquared() > 1e-10f * d.LengthSquared() ? q + Vector3.Normalize(across) * h.X : q;
                };
            default:
            {
                var world = new Vector3[s.VertexCount];
                for (int i = 0; i < world.Length; i++)
                    world[i] = p + Vector3.Transform(set.VerticesOf(s)[i], s.Orientation);
                return d =>
                {
                    Vector3 best = world[0];
                    foreach (var v in world)
                        if (Vector3.Dot(v, d) > Vector3.Dot(best, d)) best = v;
                    return best;
                };
            }
        }
    }

    /// <summary>
    /// Distance between the cores and the direction toward the wheel: the largest of min over the wheel minus max over
    /// the shape along u, a concave function maximised over the unit ball by the ellipsoid method (exact for kinks).
    /// Only meaningful when the cores are apart.
    /// </summary>
    private static (double Distance, Vector3 Direction) Separation(Func<Vector3, Vector3> wheel, Func<Vector3, Vector3> shape)
    {
        double[] x = new double[3];
        double[,] p = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        double best = double.MinValue;
        Vector3 bestDir = Vector3.UnitY;
        for (int it = 0; it < 420; it++)
        {
            var u = new Vector3((float)x[0], (float)x[1], (float)x[2]);
            double r2 = x[0] * x[0] + x[1] * x[1] + x[2] * x[2];
            double[] g;
            if (r2 > 1)
                g = [x[0], x[1], x[2]];
            else
            {
                // Supports are taken along the unit direction: a short u would lose the wheel's radius to rounding.
                Vector3 unit = r2 > 1e-30 ? Vector3.Normalize(u) : Vector3.UnitY;
                Vector3 a = wheel(-unit), b = shape(unit);
                Vector3 w = a - b;
                double f = (double)unit.X * w.X + (double)unit.Y * w.Y + (double)unit.Z * w.Z;
                if (f > best)
                {
                    best = f;
                    bestDir = unit;
                }
                g = [-w.X, -w.Y, -w.Z];
            }
            double[] pg = new double[3];
            for (int i = 0; i < 3; i++) pg[i] = p[i, 0] * g[0] + p[i, 1] * g[1] + p[i, 2] * g[2];
            double gpg = g[0] * pg[0] + g[1] * pg[1] + g[2] * pg[2];
            if (!(gpg > 1e-30)) break;
            double norm = Math.Sqrt(gpg);
            for (int i = 0; i < 3; i++)
            {
                pg[i] /= norm;
                x[i] -= pg[i] / 4;
            }
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                p[i, j] = 9.0 / 8.0 * (p[i, j] - 0.5 * pg[i] * pg[j]);
        }
        return (best, bestDir);
    }

    private static double ReferenceCoreDistance(WheelSpec wheel, Vector3 hub, Vector3 axle, ObstacleSet set, int index,
        out Vector3 direction, out float rounding)
    {
        var shape = ShapeSupport(set, index, out rounding);
        var (distance, dir) = Separation(d => WheelSupport(wheel, hub, axle, d), shape);
        direction = dir;
        return distance;
    }

    private static void Every_shape_against_brute_force()
    {
        var random = new Random(1234);
        var lines = new List<string>();
        foreach (ShapeKind kind in Enum.GetValues<ShapeKind>())
        {
            int compared = 0, normals = 0;
            double worstDistance = 0, worstAngle = 0;
            for (int pose = 0; pose < 10_000; pose++)
            {
                var set = new ObstacleSet();
                var wheel = LabWheels.All[random.Next(LabWheels.All.Length)];
                Vector3 hub = new(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
                Vector3 axle = RandomUnit(random);
                float wheelBound = wheel.Radius + 0.5f * wheel.Width;
                // Some axles lie within a few degrees of a shape axis, the case of a wheel standing on a face.
                Quaternion rotation = RandomRotation(random);
                if (random.Next(4) == 0)
                    axle = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, rotation) + 0.05f * RandomUnit(random));
                ConvexShape shape;
                bool big = kind == ShapeKind.Box && random.Next(5) == 0;
                if (big)
                {
                    // A floor 400 m across, the wheel somewhere above its top face.
                    Vector3 half = new(200, 0.5f, 200);
                    Vector3 top = Vector3.Transform(Vector3.UnitY, rotation);
                    Vector3 offset = Vector3.Transform(new Vector3(random.NextSingle() * 380 - 190, 0, random.NextSingle() * 380 - 190), rotation);
                    float height = wheel.Radius * (0.6f + 0.6f * random.NextSingle());
                    shape = Shape(kind, hub - offset - (0.5f + height) * top, rotation, half);
                }
                else
                {
                    float size = 0.05f + random.NextSingle() * 0.6f;
                    Vector3 half = new Vector3(size, size * (0.2f + random.NextSingle()), size * (0.2f + random.NextSingle()));
                    float shapeBound = half.Length();
                    Vector3 position = hub + RandomUnit(random) * (random.NextSingle() * (wheelBound + shapeBound + 0.05f));
                    shape = kind switch
                    {
                        ShapeKind.Sphere => Shape(kind, position, rotation, new Vector3(size, 0, 0)),
                        ShapeKind.Capsule => Shape(kind, position, rotation, new Vector3(0.4f * size, half.Y, 0)),
                        ShapeKind.Cylinder => Shape(kind, position, rotation, new Vector3(size, half.Y, 0)),
                        ShapeKind.Hull => Vertices(set, kind, RockVertices(random, 32, half), position, rotation),
                        ShapeKind.Triangle => Vertices(set, kind, RockVertices(random, 3, half), position, rotation),
                        _ => Shape(kind, position, rotation, half),
                    };
                }
                Check.True(set.TryAdd(shape), $"{kind} added");

                double reference = ReferenceCoreDistance(wheel, hub, axle, set, 0, out Vector3 refNormal, out float rounding);
                if (reference < 1e-4) continue;   // cores overlap: the push-out test covers those
                float distance = WheelContact.Distance(wheel, hub, axle, set, 0, out Vector3 normal, out _, out _);
                double core = distance + Rounding(wheel) + rounding;
                compared++;
                double error = Math.Abs(core - reference);
                worstDistance = Math.Max(worstDistance, error);
                Check.Below($"{kind} pose {pose}: distance error (m), found {core:F5} reference {reference:F5}", error, 0.001);
                double depth = Rounding(wheel) - (reference - rounding);
                if (depth > 0.005)
                {
                    normals++;
                    double angle = Math.Acos(Math.Clamp(Vector3.Dot(normal, refNormal), -1, 1)) / Deg;
                    worstAngle = Math.Max(worstAngle, angle);
                    Check.Below($"{kind} pose {pose}: normal error (degrees), found {normal} reference {refNormal}", angle, 1);
                }
            }
            lines.Add($"{kind}: {compared} compared, worst {worstDistance * 1000:F4} mm; {normals} normals, worst {worstAngle:F4} deg");
            Check.Above($"{kind}: poses compared", compared, 2000);
            Check.Above($"{kind}: normals compared", normals, 300);
        }
        foreach (var l in lines) Report(l);
    }

    private static void Hull_vertices_are_rotated_with_the_shape()
    {
        var wheel = LabWheels.Scout;
        // A bar 1 m long along its own X, turned to lie along world Z, 1 m away along Z from its centre.
        Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -90 * Deg);
        var hullSet = new ObstacleSet();
        Check.True(hullSet.TryAdd(Vertices(hullSet, ShapeKind.Hull, BoxVertices(new Vector3(0.5f, 0.05f, 0.05f)), Vector3.Zero, turn)), "added");
        var boxSet = new ObstacleSet();
        Check.True(boxSet.TryAdd(Shape(ShapeKind.Box, Vector3.Zero, turn, new Vector3(0.5f, 0.05f, 0.05f))), "added");
        Vector3 hub = new(0, 0.05f + wheel.Radius - 0.01f, 0.45f);
        float onHull = WheelContact.Distance(wheel, hub, Vector3.UnitX, hullSet, 0, out Vector3 n, out _, out _);
        float onBox = WheelContact.Distance(wheel, hub, Vector3.UnitX, boxSet, 0, out _, out _, out _);
        Report($"wheel over the turned bar's end: {onHull * 1000:F3} mm on the hull, {onBox * 1000:F3} mm on the box");
        Check.Near("depth on the turned hull (m)", onHull, -0.01, 1e-5);
        Check.Near("hull against an equal box (m)", onHull, onBox, 1e-5);
        Check.Near("normal is up", Vector3.Dot(n, Up), 1, 1e-5);
        // Unturned, the bar would lie along X and miss a hub 0.45 m along Z.
        hullSet[0].Orientation = Quaternion.Identity;
        Check.Above("unturned bar is missed (m)", WheelContact.Distance(wheel, hub, Vector3.UnitX, hullSet, 0, out _, out _, out _), 0.2);
    }

    private static void Deep_overlap_returns_a_finite_push_out()
    {
        var random = new Random(99);
        Span<WheelHit> hits = stackalloc WheelHit[4];
        ReadOnlySpan<int> first = [0];
        int deep = 0;
        float worstLeft = 0;
        foreach (ShapeKind kind in Enum.GetValues<ShapeKind>())
        for (int pose = 0; pose < 2000; pose++)
        {
            var set = new ObstacleSet();
            var wheel = LabWheels.All[random.Next(LabWheels.All.Length)];
            Vector3 hub = Vector3.Zero, axle = RandomUnit(random);
            Quaternion rotation = RandomRotation(random);
            float size = 0.1f + random.NextSingle() * 0.5f;
            Vector3 half = new(size, size * (0.3f + random.NextSingle()), size * (0.3f + random.NextSingle()));
            // Centres within a few centimetres of the hub, and on the hub itself.
            Vector3 position = pose % 10 == 0 ? hub : hub + RandomUnit(random) * (0.05f * random.NextSingle());
            var shape = kind switch
            {
                ShapeKind.Sphere => Shape(kind, position, rotation, new Vector3(size, 0, 0)),
                ShapeKind.Capsule => Shape(kind, position, rotation, new Vector3(0.4f * size, half.Y, 0)),
                ShapeKind.Cylinder => Shape(kind, position, rotation, new Vector3(size, half.Y, 0)),
                ShapeKind.Hull => Vertices(set, kind, RockVertices(random, 32, half), position, rotation),
                ShapeKind.Triangle => Vertices(set, kind, Centred(RockVertices(random, 3, half)), position, rotation),
                _ => Shape(kind, position, rotation, half),
            };
            set.TryAdd(shape);
            int n = WheelContact.Find(wheel, hub, axle, set, first, hits);
            Check.True(n >= 1, $"{kind} pose {pose}: overlap found");
            if (n != 1 || hits[0].Depth <= Rounding(wheel)) continue;
            deep++;
            WheelHit h = hits[0];
            string at = $"{kind} pose {pose}";
            Check.True(float.IsFinite(h.Depth) && float.IsFinite(h.Point.X + h.Point.Y + h.Point.Z), $"{at}: finite");
            Check.Near($"{at}: normal length", h.Normal.Length(), 1, 1e-4);
            Check.Below($"{at}: depth (m)", h.Depth, 3);
            // Moved out along the normal by the depth, the wheel is clear (a little more for a thin triangle's far side).
            float left = -WheelContact.Distance(wheel, hub + h.Normal * (h.Depth + 1e-3f), axle, set, 0, out _, out _, out _);
            worstLeft = MathF.Max(worstLeft, left);
            Check.Below($"{at}: overlap left after the push-out (m)", left, 1e-3);
        }
        Report($"{deep} deep overlaps, worst overlap left after the push-out {worstLeft * 1000:F3} mm");
        Check.Above("deep overlaps tested", deep, 5000);
    }

    private static void Degenerate_and_touching_shapes_finish_in_32_iterations()
    {
        var wheel = LabWheels.Chevron;
        float R = wheel.Radius;
        Vector3 c = new(0, -0.3f, 0);
        var q = Quaternion.Identity;
        var shapes = new List<(string, Func<ObstacleSet, ConvexShape>)>
        {
            ("point box", _ => Shape(ShapeKind.Box, c, q, Vector3.Zero)),
            ("flat box", _ => Shape(ShapeKind.Box, c, q, new Vector3(1, 0, 1))),
            ("line box", _ => Shape(ShapeKind.Box, c, q, new Vector3(1, 0, 0))),
            ("capsule of no length", _ => Shape(ShapeKind.Capsule, c, q, new Vector3(0.1f, 0, 0))),
            ("one-point hull", s => Vertices(s, ShapeKind.Hull, [Vector3.Zero], c, q)),
            ("two-point hull", s => Vertices(s, ShapeKind.Hull, [Vector3.Zero, Vector3.UnitX], c, q)),
            ("collinear hull", s => Vertices(s, ShapeKind.Hull, [-Vector3.UnitX, Vector3.Zero, 0.5f * Vector3.UnitX, Vector3.UnitX], c, q)),
            ("flat hull", s => Vertices(s, ShapeKind.Hull, [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1), new(0, 0, 0.3f)], c, q)),
            ("hull of one point thrice", s => Vertices(s, ShapeKind.Hull, [Vector3.One, Vector3.One, Vector3.One], c, q)),
            ("collinear triangle", s => Vertices(s, ShapeKind.Triangle, [-Vector3.UnitX, Vector3.Zero, Vector3.UnitX], c, q)),
            ("triangle of one point", s => Vertices(s, ShapeKind.Triangle, [Vector3.Zero, Vector3.Zero, Vector3.Zero], c, q)),
            ("floor touched exactly", _ => Shape(ShapeKind.Box, new Vector3(0, -R - 1, 0), q, new Vector3(5, 1, 5))),
            ("cylinder touched exactly on its cap", _ => Shape(ShapeKind.Cylinder, new Vector3(0, -R - 1, 0), q, new Vector3(2, 1, 0))),
            ("triangle touched exactly", s => Vertices(s, ShapeKind.Triangle, [new(-1, 0, -1), new(1, 0, -1), new(0, 0, 1)], new Vector3(0, -R, 0), q)),
            ("cores touching", _ => Shape(ShapeKind.Box, new Vector3(0, -(R - Rounding(wheel)) - 1, 0), q, new Vector3(5, 1, 5))),
        };
        var axles = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Normalize(new Vector3(1, 1, 0)), Vector3.Normalize(new Vector3(1, 0.17f, 0.3f)) };
        Span<WheelHit> hits = stackalloc WheelHit[4];
        int worst = 0;
        foreach (var (name, make) in shapes)
        {
            var set = new ObstacleSet();
            Check.True(set.TryAdd(make(set)), $"{name}: accepted");
            foreach (var axle in axles)
            foreach (var hub in new[] { Vector3.Zero, new Vector3(0.3f, 0.01f, -0.2f), new Vector3(0, -0.3f, 0) })
            {
                float d = WheelContact.Distance(wheel, hub, axle, set, 0, out Vector3 n, out Vector3 p, out int iterations);
                worst = Math.Max(worst, iterations);
                Check.True(iterations <= 32, $"{name}: {iterations} iterations");
                Check.True(float.IsFinite(d) && float.IsFinite(n.X + n.Y + n.Z + p.X + p.Y + p.Z), $"{name}, axle {axle}, hub {hub}: finite");
                int count = WheelContact.Find(wheel, hub, axle, set, [0], hits);
                for (int i = 0; i < count; i++)
                    Check.True(float.IsFinite(hits[i].Depth + hits[i].Point.X + hits[i].Point.Y + hits[i].Point.Z + hits[i].Normal.X),
                        $"{name}: finite hit");
                float t = WheelContact.FirstTouch(wheel, hub + Up, axle, -2 * Up, set, [0]);
                Check.True(t >= 0 && t <= 1, $"{name}: first touch {t}");
            }
        }
        Report($"worst iterations over degenerate and touching shapes: {worst}");
    }

    // ---- standing on faces ----

    private static ObstacleSet Floor(float halfSize = 200)
    {
        var set = new ObstacleSet();
        set.TryAdd(Shape(ShapeKind.Box, new Vector3(0, -0.5f, 0), Quaternion.Identity, new Vector3(halfSize, 0.5f, halfSize)));
        return set;
    }

    private static void Flat_wheel_on_a_face_gets_two_even_contacts()
    {
        Span<WheelHit> hits = stackalloc WheelHit[4];
        foreach (var wheel in LabWheels.All)
        {
            float h = CoreHalfWidth(wheel), depth = 0.3f * Rounding(wheel);
            var faces = new List<(string, ObstacleSet)>
            {
                ("floor box", Floor()),
                ("box hull", HullFloor()),
                ("cylinder cap", OneShape(Shape(ShapeKind.Cylinder, new Vector3(0, -0.5f, 0), Quaternion.Identity, new Vector3(30, 0.5f, 0)))),
                ("triangle", TriangleFloor()),
                ("floor turned 30 degrees about up", OneShape(Shape(ShapeKind.Box, new Vector3(3, -0.5f, 1), Quaternion.CreateFromAxisAngle(Up, 30 * Deg), new Vector3(10, 0.5f, 10)))),
            };
            foreach (var (name, set) in faces)
            foreach (var at in new[] { new Vector3(0.11f, 0, -0.37f), new Vector3(-1.3f, 0, 2.2f) })
            {
                Vector3 hub = at + (wheel.Radius - depth) * Up;
                Vector3 axle = Vector3.Normalize(new Vector3(1, 0, 0.4f));
                int n = WheelContact.Find(wheel, hub, axle, set, [0], hits);
                string what = $"{wheel.Id} on the {name} at {at}";
                Check.True(n == 2, $"{what}: {n} contacts");
                Check.Near($"{what}: depths add up (m)", hits[0].Depth + hits[1].Depth, depth, 2e-5);
                Check.Near($"{what}: first contact's share", hits[0].Depth / depth, 0.5, 0.01);
                for (int i = 0; i < 2; i++)
                {
                    float along = Vector3.Dot(hits[i].Point - hub, axle);
                    Check.Near($"{what}: contact {i} along the axle (m)", along, i == 0 ? -h : h, 1e-3);
                    Check.Near($"{what}: contact {i} on the face (m)", hits[i].Point.Y, 0, 1e-4);
                    Check.Near($"{what}: normal {i} up", Vector3.Dot(hits[i].Normal, Up), 1, 1e-5);
                }
            }
        }
    }

    private static ObstacleSet OneShape(ConvexShape s)
    {
        var set = new ObstacleSet();
        set.TryAdd(s);
        return set;
    }

    private static ObstacleSet HullFloor()
    {
        var set = new ObstacleSet();
        set.TryAdd(Vertices(set, ShapeKind.Hull, BoxVertices(new Vector3(20, 0.5f, 20)), new Vector3(0, -0.5f, 0), Quaternion.Identity));
        return set;
    }

    private static ObstacleSet TriangleFloor()
    {
        var set = new ObstacleSet();
        set.TryAdd(Vertices(set, ShapeKind.Triangle, [new(-30, 0, -30), new(30, 0, -30), new(0, 0, 40)], Vector3.Zero, Quaternion.Identity));
        return set;
    }

    /// <summary>
    /// The force and moment the hits stand for (depth along the normal, summed; moment about the hub). A jump in either
    /// would shake the rover, so each must change by little more than the motion that caused it.
    /// </summary>
    private static (Vector3 Force, Vector3 Moment) Load(ReadOnlySpan<WheelHit> hits, Vector3 hub)
    {
        Vector3 f = default, m = default;
        foreach (var h in hits)
        {
            f += h.Depth * h.Normal;
            m += Vector3.Cross(h.Point - hub, h.Depth * h.Normal);
        }
        return (f, m);
    }

    /// <summary>Walks a wheel through poses t = 0..1 in equal steps; the largest change of force and moment per step.</summary>
    private static (float Force, float Moment) WorstChange(WheelSpec wheel, ObstacleSet set, int steps,
        Func<float, (Vector3 Hub, Vector3 Axle)> pose)
    {
        Span<WheelHit> hits = stackalloc WheelHit[8];
        Span<int> all = stackalloc int[set.Count];
        for (int i = 0; i < all.Length; i++) all[i] = i;
        (Vector3 F, Vector3 M) previous = default;
        float worstF = 0, worstM = 0;
        for (int s = 0; s <= steps; s++)
        {
            var (hub, axle) = pose((float)s / steps);
            int n = WheelContact.Find(wheel, hub, axle, set, all, hits);
            var load = Load(hits[..n], hub);
            if (s > 0)
            {
                worstF = MathF.Max(worstF, (load.Force - previous.F).Length());
                worstM = MathF.Max(worstM, (load.Moment - previous.M).Length());
            }
            previous = load;
        }
        return (worstF, worstM);
    }

    /// <summary>
    /// A jump is a change that does not shrink with the step: walked again in steps ten times shorter, the largest
    /// change of force and of moment must shrink at least threefold (or stay within float noise).
    /// </summary>
    private static string Smooth(string what, WheelSpec wheel, ObstacleSet set, int steps, Func<float, (Vector3 Hub, Vector3 Axle)> pose,
        float noise = 2e-6f)
    {
        var coarse = WorstChange(wheel, set, steps, pose);
        var fine = WorstChange(wheel, set, 10 * steps, pose);
        Check.Below($"{what}: largest force change in short steps against long ones (m), long {coarse.Force:G3}",
            fine.Force, coarse.Force / 3 + noise);
        Check.Below($"{what}: largest moment change in short steps against long ones (m2), long {coarse.Moment:G3}",
            fine.Moment, coarse.Moment / 3 + 5e-7);
        return $"{coarse.Force * 1e6:F0}>{fine.Force * 1e6:F1}";
    }

    private static void Contacts_do_not_jump_while_rolling_on_a_floor()
    {
        // 2 m, slightly tilted and pressed in by a little more and less on the way.
        var lines = new List<string>();
        foreach (var wheel in LabWheels.All)
        {
            var line = $"{wheel.Id}:";
            foreach (var (name, set) in new[] { ("floor box", Floor()), ("box hull", HullFloor()), ("triangle", TriangleFloor()) })
            {
                float depth = 0.3f * Rounding(wheel);
                line += " " + name + " " + Smooth($"{wheel.Id} rolling on the {name}", wheel, set, 500, t =>
                {
                    float x = 2 * t;
                    float tilt = 3 * Deg * MathF.Sin(x * 3);
                    Vector3 axle = Vector3.Normalize(new Vector3(MathF.Cos(tilt), MathF.Sin(tilt), 0));
                    return (new Vector3(0.2f, wheel.Radius - depth * (1 + 0.2f * MathF.Sin(x * 5)), -1 + x), axle);
                });
            }
            lines.Add(line);
        }
        Report("largest force change per step, long steps > short steps (um of depth):");
        foreach (var l in lines) Report("  " + l);
    }

    /// <summary>
    /// Pressing on through the moment the inner cylinder first overlaps (which first touch allows: it stops the core at
    /// contact) changes depth and normal smoothly: a kerb's edge, a box corner and a triangle's edge.
    /// </summary>
    private static void Contacts_do_not_jump_as_the_core_first_overlaps()
    {
        var kerb = new ObstacleSet();
        kerb.TryAdd(Shape(ShapeKind.Box, new Vector3(1, 0.1f, 0), Quaternion.Identity, new Vector3(1, 0.1f, 1)));
        var edge = new ObstacleSet();
        edge.TryAdd(Vertices(edge, ShapeKind.Triangle, [new(0, 0.2f, -1), new(0, 0.2f, 1), new(2, 0.2f, 0)], Vector3.Zero, Quaternion.Identity));
        var cases = new (string Name, ObstacleSet Set, Vector3 Corner, Vector3 Way, Vector3 Axle)[]
        {
            ("kerb edge", kerb, new(0, 0.2f, 0), new(-1, 1, 0), Vector3.UnitZ),
            ("box corner", kerb, new(0, 0.2f, 1), new(-1, 1, 1), Vector3.UnitZ),
            ("box corner, axle across", kerb, new(0, 0.2f, 1), new(-1, 1, 1), Vector3.UnitX),
            ("triangle edge", edge, new(0, 0.2f, 0), new(-1, 1, 0), Vector3.UnitZ),
        };
        Span<WheelHit> hits = stackalloc WheelHit[8];
        var lines = new List<string>();
        foreach (var wheel in LabWheels.All)
        {
            float m = Rounding(wheel);
            var line = $"{wheel.Id}:";
            foreach (var c in cases)
            {
                Vector3 way = Vector3.Normalize(c.Way);
                // Where the cores just touch: the tread pressed in by its whole rounding.
                float near = 0, far = 2 * wheel.Radius;
                for (int k = 0; k < 50; k++)
                {
                    float mid = 0.5f * (near + far);
                    int n = WheelContact.Find(wheel, c.Corner + mid * way, c.Axle, c.Set, [0], hits);
                    if (TotalDepth(hits[..n]) > m) near = mid; else far = mid;
                }
                float touch = 0.5f * (near + far);
                (Vector3, Vector3) Pose(float t) => (c.Corner + (touch + 0.003f - 0.006f * t) * way, c.Axle);
                float before = 0, after = 0;
                for (int k = 0; k <= 2; k += 2)
                {
                    var (hub, axle) = Pose(0.5f + (k - 1) * 0.001f);
                    int n = WheelContact.Find(wheel, hub, axle, c.Set, [0], hits);
                    if (k == 0) before = TotalDepth(hits[..n]); else after = TotalDepth(hits[..n]);
                }
                Check.Below($"{wheel.Id} {c.Name}: depth change over 12 um through the first overlap (m)", MathF.Abs(after - before), 5e-5);
                // Stated exception: 50 um of force change may stay at the 20 um switch to the way out (measured 18.5 um,
                // Scout on the kerb edge), where two exact readings meet with float rounding between them.
                line += $" {c.Name} " + Smooth($"{wheel.Id} pressing into the {c.Name}", wheel, c.Set, 300, Pose, 5e-5f);
            }
            lines.Add(line);
        }
        Report("through the first overlap, largest force change per step, long > short (um):");
        foreach (var l in lines) Report("  " + l);
    }

    /// <summary>One rock of 32 vertices, a wheel heading at it and where their inner cylinders just touch.</summary>
    private static (ObstacleSet Set, Vector3 Way, Vector3 Axle, float Touch) RockApproach(Random random, WheelSpec wheel, int id)
    {
        var set = new ObstacleSet();
        var rock = Vertices(set, ShapeKind.Hull, RockVertices(random, 32, new Vector3(0.3f, 0.2f, 0.25f)), Vector3.Zero, RandomRotation(random));
        rock.Id = id;
        set.TryAdd(rock);
        Vector3 axle = RandomUnit(random), way = RandomUnit(random);
        float m = Rounding(wheel), near = 0, far = 3;
        for (int k = 0; k < 50; k++)
        {
            float mid = 0.5f * (near + far);
            if (WheelContact.Distance(wheel, mid * way, axle, set, 0, out _, out _, out _) < -m) near = mid; else far = mid;
        }
        return (set, way, axle, 0.5f * (near + far));
    }

    /// <summary>
    /// Wheels pressed into rocks, 200 per wheel, in 10 um steps from 3 mm before their inner cylinders touch to 3 mm
    /// past, each with its memory as in a rover, held to the truth (<see cref="LeastWayOut"/>, ruling of 2026-12-16): at
    /// every step the depth found is within 1 mm of the true least depth and its direction is a way out no more than
    /// 1 mm deeper; the force (depth times normal, summed) never changes by 1 mm in a step, except where the direction
    /// passes between two ways out the truth holds equal within that 1 mm (counted).
    /// </summary>
    private static void Rock_contacts_do_not_jump_near_core_touch()
    {
        // Stated exception: one pose per wheel may change by up to 2 mm in a step (measured 1.78 mm, Scout rock 5 at the
        // 20 um switch to the way out).
        const float Step = 10e-6f, Jump = 1e-3f, OneJump = 2e-3f;
        var lines = new List<string>();
        var over = new List<(string What, double Value)>();   // judged together at the end, the worst first
        foreach (var wheel in LabWheels.All)
        {
            var random = new Random(23);
            var approaches = new (ObstacleSet Set, Vector3 Way, Vector3 Axle, float Touch)[200];
            for (int pose = 0; pose < approaches.Length; pose++) approaches[pose] = RockApproach(random, wheel, 50 + pose);
            // The truth is slow: the poses run side by side, their findings are judged in order afterwards.
            var results = new RockRun[approaches.Length];
            Parallel.For(0, approaches.Length, pose => results[pose] = PressIntoRock(wheel, approaches[pose], pose, Step, Jump));
            int switches = 0, roughPose = -1;
            double worst = 0, worstDepth = 0, worstWay = 0;
            for (int pose = 0; pose < results.Length; pose++)
            {
                RockRun r = results[pose];
                switches += r.Switches;
                worstDepth = Math.Max(worstDepth, r.WorstDepth);
                worstWay = Math.Max(worstWay, r.WorstWay);
                if (r.Failure is { } failure) over.Add((failure.What, failure.Value));
                foreach (var (what, change) in r.Jumps)
                {
                    worst = Math.Max(worst, change);
                    if (change <= OneJump && (roughPose < 0 || roughPose == pose))
                    {
                        roughPose = pose;
                        continue;
                    }
                    over.Add((what, change));
                }
            }
            lines.Add($"{wheel.Id}: depth off the truth at most {worstDepth * 1000:F3} mm, direction's depth over it {worstWay * 1000:F3} mm; largest change not between equal ways out {worst * 1000:F3} mm; {switches} passes between equal ways out"
                + (roughPose >= 0 ? $"; rock {roughPose} allowed up to {OneJump * 1000:F1} mm" : ""));
        }
        Report("200 rocks per wheel through the inner cylinders' touch, 10 um steps, against the brute-force least way out (conservative error bounds between reference evaluations):");
        foreach (var l in lines) Report("  " + l);
        foreach (var (what, value) in over.OrderByDescending(o => o.Value)) Check.Below(what, value, Jump);
    }

    private sealed record RockRun(int Switches, double WorstDepth, double WorstWay, (string What, double Value)? Failure, List<(string What, double Change)> Jumps);

    /// <summary>One rock of the near-touch check, step by step against the truth.</summary>
    private static RockRun PressIntoRock(WheelSpec wheel, (ObstacleSet Set, Vector3 Way, Vector3 Axle, float Touch) a, int pose, float step, float jump)
    {
        Span<WheelHit> hits = stackalloc WheelHit[8];
        var (set, way, axle, touch) = a;
        var truth = new LeastWayOut(wheel, set, 0, axle);
        truth.Prune(touch * way, 0.0031);
        var memory = new WheelContactMemory();
        Vector3 before = default, wayBefore = default;
        int switches = 0;
        double worstDepth = 0, worstWay = 0;
        (string, double)? failure = null;
        var jumps = new List<(string, double)>();
        Vector3 referenceHub = default;
        double referenceDepth = 0;
        for (int i = 0; i <= 600; i++)
        {
            float s = touch + 0.003f - i * step;
            Vector3 hub = s * way;
            int n = WheelContact.Find(wheel, hub, axle, set, [0], hits, memory);
            Vector3 force = default;
            for (int k = 0; k < n; k++) force += hits[k].Depth * hits[k].Normal;
            float depth = TotalDepth(hits[..n]);
            Vector3 found = force.LengthSquared() > 0 ? Vector3.Normalize(force) : default;
            // The least depth is the minimum of functions that each change by at most the hub's
            // displacement (unit support directions). Bound it between reference evaluations, and
            // run the full independent search whenever the bounds cannot establish a pass.
            bool exact = i % 50 == 0;
            if (exact)
            {
                truth.Narrow(hub, 50 * step + 1e-7);
                (referenceDepth, _) = truth.At(hub);
                referenceHub = hub;
            }
            double travel = exact ? 0 : Vector3.Distance(referenceHub, hub) + 1e-7;
            double low = referenceDepth - travel, high = referenceDepth + travel;
            // Keep an exhaustive reference comparison on the first rock for each wheel to check
            // the interval bound and the reference search's convergence between anchor poses.
            if (pose == 0 && !exact)
            {
                var (exhaustive, _) = truth.At(hub);
                if (exhaustive < low || exhaustive > high)
                    failure ??= ($"{wheel.Id} rock {pose}, step {i}: reference outside its travel bound (m)", double.PositiveInfinity);
            }
            double along = n > 0 ? truth.Along(hub, found) : 0;
            double off = Math.Max(Math.Abs(depth - Math.Max(low, 0)), Math.Abs(depth - Math.Max(high, 0)));
            double over = n > 0 ? along - low : 0;
            if (!exact && (off > jump || over > jump))
            {
                (referenceDepth, _) = truth.At(hub);
                referenceHub = hub;
                off = Math.Abs(depth - Math.Max(referenceDepth, 0));
                over = n > 0 ? along - referenceDepth : 0;
                exact = true;
            }
            worstDepth = Math.Max(worstDepth, off);
            if (off > jump) failure ??= ($"{wheel.Id} rock {pose}, step {i}: depth found off the true least depth (m)", off);
            if (n > 0)
            {
                worstWay = Math.Max(worstWay, over);
                if (over > jump) failure ??= ($"{wheel.Id} rock {pose}, step {i}: depth along the direction found over the true least (m)", over);
            }
            float change = (force - before).Length();
            Vector3 last = wayBefore;
            before = force;
            wayBefore = found;
            if (i == 0 || change <= jump) continue;
            // Two ways out the truth holds equal within the limit: the one found before and the one found now.
            if (n > 0 && last.LengthSquared() > 0 && Vector3.Dot(last, found) < 1 - 1e-6f)
            {
                if (!exact)
                {
                    (referenceDepth, _) = truth.At(hub);
                    referenceHub = hub;
                }
                if (truth.Along(hub, last) - referenceDepth <= jump)
                {
                    switches++;
                    continue;
                }
            }
            jumps.Add(($"{wheel.Id} rock {pose}, step {i} (inner cylinders overlapping by {(depth - Rounding(wheel)) * 1000:F3} mm): force change in one step, not between two equal ways out (m)", change));
        }
        return new RockRun(switches, worstDepth, worstWay, failure, jumps);
    }

    /// <summary>
    /// Near and through the inner cylinders' touch (which first touch makes routine), a wheel on a rock costs few
    /// searches: on average at most 3.5 distance searches and 150 hull supports per Find (counts, not time).
    /// </summary>
    private static void Near_core_touch_costs_few_searches()
    {
        Span<WheelHit> hits = stackalloc WheelHit[8];
        foreach (var wheel in LabWheels.All)
        {
            var random = new Random(29);
            long calls = 0, searches = 0, supports = 0;
            long worstSearches = 0, worstSupports = 0;
            for (int pose = 0; pose < 50; pose++)
            {
                var (set, way, axle, touch) = RockApproach(random, wheel, 50 + pose);
                var memory = new WheelContactMemory();
                for (int i = 0; i <= 100; i++)
                {
                    float s = touch + 0.0005f - i * 1e-5f;
                    long s0 = SearchCount.Searches, p0 = SearchCount.Supports;
                    WheelContact.Find(wheel, s * way, axle, set, [0], hits, memory);
                    long ds = SearchCount.Searches - s0, dp = SearchCount.Supports - p0;
                    calls++;
                    searches += ds;
                    supports += dp;
                    worstSearches = Math.Max(worstSearches, ds);
                    worstSupports = Math.Max(worstSupports, dp);
                }
            }
            double meanSearches = (double)searches / calls, meanSupports = (double)supports / calls;
            Report($"{wheel.Id}: per Find {meanSearches:F2} searches (most {worstSearches}), {meanSupports:F0} hull supports (most {worstSupports})");
            // Stated exception: 3.5 rather than 3, the way out's own search and its lift on top of the first.
            Check.Below($"{wheel.Id}: distance searches per Find near the inner cylinders' touch", meanSearches, 3.5);
            Check.Below($"{wheel.Id}: hull supports per Find near the inner cylinders' touch", meanSupports, 150);
        }
    }

    /// <summary>
    /// With fewer places than hits, the deepest shape comes first and a wheel standing on a face never loses one of
    /// its two hits alone: in the last place they become one at their centre of pressure, same force, same moment.
    /// </summary>
    private static void Too_few_places_keep_a_flat_pair_whole()
    {
        var wheel = LabWheels.Chevron;
        float m = Rounding(wheel);
        var set = new ObstacleSet();
        set.TryAdd(Shape(ShapeKind.Box, new Vector3(0, -0.5f, 0), Quaternion.Identity, new Vector3(2, 0.5f, 2)));
        // A rock pressing the tread from the front, deeper than the floor.
        set.TryAdd(Shape(ShapeKind.Sphere, new Vector3(0, 0.1f, wheel.Radius + 0.05f), Quaternion.Identity, new Vector3(0.1f, 0, 0)));
        Vector3 hub = new(0.03f, wheel.Radius - 0.2f * m, 0.01f), axle = Vector3.Normalize(new Vector3(1, 0.03f, 0));
        Span<WheelHit> all = stackalloc WheelHit[8], three = stackalloc WheelHit[3], two = stackalloc WheelHit[2];
        int n = WheelContact.Find(wheel, hub, axle, set, [0, 1], all);
        Check.True(n == 4, $"flat pairs on the floor and on the rock ({n} hits)");
        float rockDepth = 0, floorDepth = 0;
        foreach (var h in all[..n])
            if (h.Obstacle == 1) rockDepth += h.Depth; else floorDepth += h.Depth;
        Check.True(rockDepth > floorDepth, $"the rock presses deepest ({rockDepth * 1000:F1} mm against {floorDepth * 1000:F1} mm)");
        (Vector3 Force, Vector3 Moment, int Hits) Sum(ReadOnlySpan<WheelHit> hits, int obstacle)
        {
            Vector3 f = default, t = default;
            int count = 0;
            foreach (var h in hits)
                if (h.Obstacle == obstacle)
                {
                    f += h.Depth * h.Normal;
                    t += Vector3.Cross(h.Point - hub, h.Depth * h.Normal);
                    count++;
                }
            return (f, t, count);
        }
        var floor = Sum(all[..n], 0);
        var rock = Sum(all[..n], 1);
        int k = WheelContact.Find(wheel, hub, axle, set, [0, 1], three);
        var rockThree = Sum(three[..k], 1);
        var floorThree = Sum(three[..k], 0);
        Check.True(k == 3 && rockThree.Hits == 2 && floorThree.Hits == 1, "three places: the rock's pair and the floor's as one");
        Check.Below("rock force kept in three places (m)", (rockThree.Force - rock.Force).Length(), 1e-7);
        Check.Below("floor force kept in three places (m)", (floorThree.Force - floor.Force).Length(), 1e-6);
        Check.Below("floor moment kept in three places (m2)", (floorThree.Moment - floor.Moment).Length(), 1e-6);
        k = WheelContact.Find(wheel, hub, axle, set, [0, 1], two);
        Check.True(k == 2 && Sum(two[..k], 1).Hits == 2, "two places: the rock's pair, not one hit of each");
    }

    /// <summary>
    /// A wheel driven down through a thin plate (after a missed step) is pushed back up, the side it came from, even
    /// once its hub is past the plate's middle; its memory knows the side.
    /// </summary>
    private static void Thin_plates_push_back_the_way_the_wheel_came()
    {
        var plate = new ObstacleSet();
        var box = Shape(ShapeKind.Box, new Vector3(0, -0.004f, 0), Quaternion.Identity, new Vector3(1, 0.004f, 1));
        box.Id = 1;
        plate.TryAdd(box);
        var sheet = new ObstacleSet();
        var triangle = Vertices(sheet, ShapeKind.Triangle, [new(-1, 0, -1), new(0, 0, 1.5f), new(1, 0, -1)], Vector3.Zero, Quaternion.Identity);
        triangle.Id = 2;
        sheet.TryAdd(triangle);
        Span<WheelHit> hits = stackalloc WheelHit[8];
        foreach (var wheel in LabWheels.All)
            foreach (var (name, set, below) in new[] { ("plate", plate, -0.008f), ("triangle", sheet, 0f) })
            {
                var memory = new WheelContactMemory();
                float top = wheel.Radius + 0.01f, bottom = below - 0.3f * wheel.Radius;
                for (int step = 0; step <= 400; step++)
                {
                    Vector3 hub = new(0.05f, top + (bottom - top) * step / 400f, 0.02f);
                    int n = WheelContact.Find(wheel, hub, Vector3.UnitX, set, [0], hits, memory);
                    for (int k = 0; k < n; k++)
                        Check.Above($"{wheel.Id} through the {name}, hub at {hub.Y * 1000:F1} mm: push-out upward", hits[k].Normal.Y, 0.99f);
                }
            }
    }

    /// <summary>A real substep can carry the hub more than 1 cm. The same relative sweep works for a moving plate.</summary>
    private static void Fast_relative_sweeps_keep_the_entry_side_of_thin_plates()
    {
        const float Dt = 1f / 720;
        var wheel = LabWheels.FineTread;
        Span<WheelHit> hits = stackalloc WheelHit[8];
        foreach (float thickness in new[] { 0.01f, 0.02f, 0.04f })
        foreach (float speed in new[] { 5, 10, 20, 30 })
        foreach (float side in new[] { -1, 1 })
        foreach (bool movingPlate in new[] { false, true })
        {
            Vector3 travel = -side * speed * Vector3.UnitY;
            Vector3 hubVelocity = movingPlate ? Vector3.Zero : travel;
            var shape = Shape(ShapeKind.Box, Vector3.Zero, Quaternion.Identity, new Vector3(1, 0.5f * thickness, 1));
            shape.Id = 1;
            shape.Velocity = movingPlate ? -travel : Vector3.Zero;
            var set = OneShape(shape);
            var memory = new WheelContactMemory();
            string what = $"{thickness * 100:F0} cm plate, {speed:F0} m/s, side {side}, moving plate {movingPlate}";
            float from = wheel.Radius + 0.03f;
            int crossed = 0;
            for (int step = 0; ; step++)
            {
                float distance = from - step * speed * Dt;
                if (distance < -0.3f * wheel.Radius) break;
                Vector3 relative = side * distance * Vector3.UnitY;
                Vector3 hub = movingPlate ? Vector3.Zero : relative;
                set[0].Position = hub - relative;
                int count = WheelContact.Find(wheel, hub, Vector3.UnitX, set, [0], hits, memory, hubVelocity, Dt);
                if (distance < 0)
                {
                    Check.True(count > 0, $"{what}: contact while past the middle");
                    crossed++;
                }
                for (int k = 0; k < count; k++)
                    Check.Above($"{what}, hub {distance * 1000:F1} mm from middle: push toward entry side", side * hits[k].Normal.Y, 0.99f);
            }
            Check.True(crossed > 0, $"{what}: the hub crossed the middle");
        }

        var plate = OneShape(Shape(ShapeKind.Box, Vector3.Zero, Quaternion.Identity, new Vector3(1, 0.01f, 1)));
        foreach (bool integrated in new[] { false, true })
        {
            // The actual displacement differs from the predicted sweep by more than 1 cm. Only the solver's
            // own integration can establish continuity here, since the same positions could be a teleport.
            var memory = new WheelContactMemory();
            WheelContact.Find(wheel, new Vector3(0, 0.05f, 0), Vector3.UnitX, plate, [0], hits, memory, -30 * Vector3.UnitY, Dt);
            int after = WheelContact.Find(wheel, new Vector3(0, -0.05f, 0), Vector3.UnitX, plate, [0], hits, memory,
                Vector3.Zero, Dt, integrated);
            Check.True(after > 0, "the wheel still contacts the plate");
            float side = integrated ? 1 : -1;
            Check.Above($"integrated {integrated}, sweep prediction missed: the wheel exits on the correct face", side * hits[0].Normal.Y, 0.99f);
        }
    }

    private static void Contacts_do_not_jump_while_tilting_or_crossing_an_edge()
    {
        var lines = new List<string>();
        foreach (var wheel in LabWheels.All)
        {
            float depth = 0.3f * Rounding(wheel);
            float hubHeight = wheel.Radius - depth;
            var line = $"{wheel.Id}:";

            // Tilting from flat to 20 degrees and back about the hub.
            line += " tilt " + Smooth($"{wheel.Id} tilting", wheel, Floor(), 400, t =>
            {
                float angle = 20 * Deg * (t <= 0.5f ? 2 * t : 2 - 2 * t);
                return (new Vector3(0, hubHeight, 0), new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0));
            });

            // Rolling off a kerb: box ends at z = 0, axle along x.
            var kerb = OneShape(Shape(ShapeKind.Box, new Vector3(0, -0.5f, -5), Quaternion.Identity, new Vector3(5, 0.5f, 5)));
            line += " kerb " + Smooth($"{wheel.Id} rolling off an edge", wheel, kerb, 300, t => (new Vector3(0, hubHeight, -0.3f + 0.6f * t), Vector3.UnitX));

            // Sliding sideways off an edge: box ends at x = 0, axle along x.
            var side = OneShape(Shape(ShapeKind.Box, new Vector3(-5, -0.5f, 0), Quaternion.Identity, new Vector3(5, 0.5f, 5)));
            line += " side " + Smooth($"{wheel.Id} sliding off an edge sideways", wheel, side, 400, t => (new Vector3(-0.4f + 0.8f * t, hubHeight, 0), Vector3.UnitX));

            // Sideways over a 5 cm plank lying across the tread, and rolling over a round log along the axle.
            var plank = OneShape(Shape(ShapeKind.Box, new Vector3(0, -0.5f, 0), Quaternion.Identity, new Vector3(0.025f, 0.5f, 3)));
            line += " plank " + Smooth($"{wheel.Id} over a plank sideways", wheel, plank, 300, t => (new Vector3(-0.3f + 0.6f * t, hubHeight, 0), Vector3.UnitX));
            var log = OneShape(Shape(ShapeKind.Cylinder, new Vector3(0, -0.2f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 90 * Deg), new Vector3(0.2f, 0.6f, 0)));
            line += " log " + Smooth($"{wheel.Id} over a log", wheel, log, 400, t => (new Vector3(0, hubHeight, -0.4f + 0.8f * t), Vector3.UnitX));
            lines.Add(line);
        }
        Report("largest force change per step, long steps > short steps (um of depth):");
        foreach (var l in lines) Report("  " + l);
    }

    private static void Wheel_half_over_an_edge_touches_only_on_the_shape()
    {
        Span<WheelHit> hits = stackalloc WheelHit[4];
        foreach (var wheel in LabWheels.All)
        {
            float h = CoreHalfWidth(wheel), depth = 0.3f * Rounding(wheel);
            // Box ends at x = 0, under the middle of the tread.
            var set = OneShape(Shape(ShapeKind.Box, new Vector3(-5, -0.5f, 0), Quaternion.Identity, new Vector3(5, 0.5f, 5)));
            var tri = new ObstacleSet();
            tri.TryAdd(Vertices(tri, ShapeKind.Triangle, [new(0, 0, -30), new(0, 0, 30), new(-30, 0, 0)], Vector3.Zero, Quaternion.Identity));
            foreach (var (name, s) in new[] { ("box", set), ("triangle", tri) })
            {
                Vector3 hub = new(0, wheel.Radius - depth, 0);
                int n = WheelContact.Find(wheel, hub, Vector3.UnitX, s, [0], hits);
                string what = $"{wheel.Id} half over the {name}'s edge";
                Check.True(n == 2, $"{what}: {n} contacts");
                Check.Near($"{what}: one end of the tread (m)", hits[0].Point.X, -h, 1e-3);
                Check.Near($"{what}: the edge (m)", hits[1].Point.X, 0, 1e-3);
                Check.Near($"{what}: even shares", hits[0].Depth / depth, 0.5, 0.01);
                Check.Near($"{what}: depths add up (m)", hits[0].Depth + hits[1].Depth, depth, 2e-5);
            }
        }
    }

    // ---- sweeps ----

    private static void First_touch_never_passes_a_shape()
    {
        var random = new Random(7);
        var wheel = LabWheels.Scout;
        int hits = 0, misses = 0;
        float worstEarly = 0;
        for (int sweep = 0; sweep < 1000; sweep++)
        {
            var set = new ObstacleSet();
            ConvexShape rock = sweep % 5 == 4
                // A plate 5 cm thick and 0.6 m across, edge-on or flat.
                ? Shape(ShapeKind.Box, Vector3.Zero, RandomRotation(random), new Vector3(0.3f, 0.025f, 0.3f))
                : Vertices(set, ShapeKind.Hull, RockVertices(random, 32, new Vector3(0.15f, 0.12f, 0.14f)), Vector3.Zero, RandomRotation(random));
            set.TryAdd(rock);
            float speed = 5 + 55 * random.NextSingle();
            Vector3 direction = RandomUnit(random);
            Vector3 motion = direction * speed / 60;
            // Start a little before the rock, offset sideways by up to the sizes added.
            Vector3 side = Vector3.Normalize(Vector3.Cross(direction, RandomUnit(random)));
            float offset = (0.15f + wheel.Radius + 0.1f) * (random.NextSingle() * 2 - 1);
            Vector3 hub = -direction * (0.35f + random.NextSingle() * 0.6f * speed / 60) + side * offset;
            Vector3 axle = RandomUnit(random);
            if (WheelContact.Distance(wheel, hub, axle, set, 0, out _, out _, out _) <= 0) continue;

            float t = WheelContact.FirstTouch(wheel, hub, axle, motion, set, [0]);
            // Brute force: the first of 4000 points along the sweep where the tread overlaps.
            float firstOverlap = 2;
            for (int k = 1; k <= 4000; k++)
            {
                float s = k / 4000f;
                if (WheelContact.Distance(wheel, hub + s * motion, axle, set, 0, out _, out _, out _) <= 0)
                {
                    firstOverlap = s;
                    break;
                }
            }
            float at = WheelContact.Distance(wheel, hub + t * motion, axle, set, 0, out _, out _, out _);
            string what = $"sweep {sweep} at {speed:F1} m/s";
            Check.True(at >= -1e-5f, $"{what}: wheel is {-at * 1000:F3} mm into the rock at first touch {t}");
            if (firstOverlap <= 1)
            {
                hits++;
                Check.True(t < 1, $"{what}: the rock at {firstOverlap} was passed");
                Check.True(t <= firstOverlap, $"{what}: first touch {t} after the overlap at {firstOverlap}");
                Check.Below($"{what}: gap left at first touch (m)", at, 2e-4);
                worstEarly = MathF.Max(worstEarly, (firstOverlap - t) * motion.Length());
            }
            else
            {
                misses++;
                if (t < 1) Check.Below($"{what}: a grazing touch is a touch (m)", at, 2e-4);
            }
        }
        Report($"{hits} sweeps hit, {misses} missed; first touch at most {worstEarly * 1000:F2} mm before the sampled overlap");
        Check.Above("sweeps that hit", hits, 300);
    }

    // ---- floors of several pieces ----

    /// <summary>Square tiles of 2 m with their tops at y = 0: two side by side (seam along z at x = 0) or four meeting at the origin.</summary>
    private static ObstacleSet Tiles(int count)
    {
        var set = new ObstacleSet();
        Vector3[] centres = count == 2
            ? [new(-1, -0.5f, 0), new(1, -0.5f, 0)]
            : [new(-1, -0.5f, -1), new(1, -0.5f, -1), new(-1, -0.5f, 1), new(1, -0.5f, 1)];
        for (int i = 0; i < centres.Length; i++)
        {
            var tile = Shape(ShapeKind.Box, centres[i], Quaternion.Identity, new Vector3(1, 0.5f, 1));
            tile.Id = 10 + i;
            set.TryAdd(tile);
        }
        return set;
    }

    private static float TotalDepth(ReadOnlySpan<WheelHit> hits)
    {
        float sum = 0;
        foreach (var h in hits) sum += h.Depth;
        return sum;
    }

    private static void Floor_pieces_weigh_like_one_floor()
    {
        Span<WheelHit> hits = stackalloc WheelHit[8];
        var lines = new List<string>();
        var floor = Floor();
        foreach (var wheel in LabWheels.All)
        {
            float depth = 0.3f * Rounding(wheel), height = wheel.Radius - depth;
            float worstDepth = 0, worstForce = 0;
            var line = $"{wheel.Id}:";
            foreach (int count in new[] { 2, 4 })
            {
                var tiles = Tiles(count);
                ReadOnlySpan<int> all = count == 2 ? [0, 1] : [0, 1, 2, 3];
                foreach (float steer in new[] { 0f, 17, 45, 73, 90 })
                {
                    // Across the seam (or through the corner, a little off it) at this steering angle.
                    Vector3 axle = new(MathF.Cos(steer * Deg), 0, MathF.Sin(steer * Deg));
                    Vector3 path = count == 2 ? Vector3.UnitX : Vector3.Normalize(new Vector3(1, 0, 0.8f));
                    Vector3 off = count == 2 ? new Vector3(0, 0, 0.13f) : new Vector3(0.004f, 0, -0.006f);
                    (Vector3, Vector3) Pose(float t) => (off + (t - 0.5f) * 0.8f * path + height * Up, axle);
                    for (int step = 0; step <= 800; step++)
                    {
                        var (hub, _) = Pose(step / 800f);
                        int n = WheelContact.Find(wheel, hub, axle, tiles, all, hits);
                        var pieces = Load(hits[..n], hub);
                        float total = TotalDepth(hits[..n]);
                        int m = WheelContact.Find(wheel, hub, axle, floor, [0], hits);
                        var one = Load(hits[..m], hub);
                        float single = TotalDepth(hits[..m]);
                        float error = MathF.Abs(total - single) / single;
                        worstDepth = MathF.Max(worstDepth, error);
                        worstForce = MathF.Max(worstForce, (pieces.Force - one.Force).Length() / one.Force.Length());
                        Check.Below($"{wheel.Id} over {count} tiles steered {steer} degrees at {step}/800: total depth {total * 1000:F3} mm against one floor's {single * 1000:F3} (relative)", error, 0.01);
                    }
                    string what = $"{wheel.Id} over {count} tiles steered {steer} degrees";
                    string smooth = Smooth(what, wheel, tiles, 200, Pose);
                    if (steer == 45) line += $" {count} tiles {smooth}";
                }
            }
            line += $"; worst total depth off by {worstDepth * 100:F3} %, force by {worstForce * 100:F3} %";
            lines.Add(line);
        }
        Report("across seams and corners (force change per step, long > short, um), against one floor:");
        foreach (var l in lines) Report("  " + l);
    }

    private static void Kerbs_and_boulders_are_not_floor()
    {
        Span<WheelHit> both = stackalloc WheelHit[8], alone = stackalloc WheelHit[8];
        var random = new Random(5);
        foreach (var wheel in LabWheels.All)
        {
            float depth = 0.3f * Rounding(wheel), height = wheel.Radius - depth;
            // A kerb 3 cm high whose edge the tread touches, and a boulder sitting on the floor against the tread.
            var kerb = Shape(ShapeKind.Box, new Vector3(0, -0.5f + 0.03f, -1 - 0.2f * wheel.Radius), Quaternion.Identity, new Vector3(2, 0.5f, 1));
            foreach (string name in new[] { "kerb", "boulder" })
            {
                var set = Floor(20);
                set[0].Id = 1;
                ConvexShape other;
                if (name == "kerb") other = kerb;
                else
                {
                    var rock = RockVertices(random, 32, new Vector3(0.25f));
                    float bottom = rock.Min(v => v.Y);
                    other = Vertices(set, ShapeKind.Hull, rock, new Vector3(0, -bottom, -wheel.Radius - 0.2f), Quaternion.Identity);
                }
                other.Id = 2;
                set.TryAdd(other);
                // Slide the wheel toward it until the tread presses 3 mm into it.
                float lo = -1, hi = 1;
                for (int k = 0; k < 40; k++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (WheelContact.Distance(wheel, new Vector3(0, height, mid), Vector3.UnitX, set, 1, out _, out _, out _) < -0.003f) lo = mid; else hi = mid;
                }
                Vector3 hub = new(0, height, lo);
                int n = WheelContact.Find(wheel, hub, Vector3.UnitX, set, [0, 1], both);
                int a = WheelContact.Find(wheel, hub, Vector3.UnitX, set, [0], alone);
                int b = WheelContact.Find(wheel, hub, Vector3.UnitX, set, [1], alone[a..]);
                string what = $"{wheel.Id} on the floor against a {name}";
                Check.True(n == a + b && b > 0, $"{what}: {n} contacts together, {a} + {b} apart");
                Check.Near($"{what}: depths unchanged by the other (m)", TotalDepth(both[..n]), TotalDepth(alone[..(a + b)]), 1e-6);
            }
        }
    }

    /// <summary>
    /// Random shapes near random wheels, found cold, with a memory from a pose 2 cm and 5 degrees away, and with a
    /// memory of another shape under the same id, each held to the truth (<see cref="LeastWayOut"/>, ruling of
    /// 2026-12-16): the depth within 0.1 mm of the true least depth and the direction a way out no more than 0.1 mm
    /// deeper; warm and cold may differ in direction and place by more than 0.1 mm only where they found two different
    /// ways out, which the truth then holds equal within 0.1 mm.
    /// </summary>
    private static void Warm_start_changes_only_the_time()
    {
        const double Limit = 1e-4;
        var random = new Random(99);
        Span<WheelHit> cold = stackalloc WheelHit[8], warm = stackalloc WheelHit[8];
        var lines = new List<string>();
        var worsts = new List<(string, double)>();
        foreach (ShapeKind kind in Enum.GetValues<ShapeKind>())
        {
            double worst = 0, worstPlace = 0;
            string worstAt = "", placeAt = "";
            int compared = 0, twoWays = 0;
            for (int pose = 0; pose < 2000; pose++)
            {
                var wheel = LabWheels.All[random.Next(LabWheels.All.Length)];
                Vector3 hub = new(random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1, random.NextSingle() * 2 - 1);
                Vector3 axle = RandomUnit(random);
                var set = new ObstacleSet();
                set.TryAdd(RandomShape(random, set, kind, hub, wheel));
                var stranger = new ObstacleSet();
                stranger.TryAdd(RandomShape(random, stranger, kind, hub + 0.3f * RandomUnit(random), wheel));
                int n = WheelContact.Find(wheel, hub, axle, set, [0], cold, null);
                LeastWayOut? truth = null;
                double least = 0;
                for (int memoryKind = 0; memoryKind < 2; memoryKind++)
                {
                    var memory = new WheelContactMemory();
                    if (memoryKind == 0)
                        WheelContact.Find(wheel, hub + 0.02f * RandomUnit(random), Vector3.Transform(axle, Quaternion.CreateFromAxisAngle(RandomUnit(random), 5 * Deg)), set, [0], warm, memory);
                    else
                        WheelContact.Find(wheel, hub, RandomUnit(random), stranger, [0], warm, memory);
                    int m = WheelContact.Find(wheel, hub, axle, set, [0], warm, memory);
                    string what = $"pose {pose}, {(memoryKind == 0 ? "memory of a nearby pose" : "memory of another shape")}";
                    // Deep in a plate thinner than the wheel (the contact's own test), the memory says which side the wheel came from (Thin_plates_push_back_the_way_the_wheel_came);
                    // a slot of another shape says it wrongly, which is no longer a matter of time.
                    Vector3 half = set[0].HalfSize;
                    bool plate = kind == ShapeKind.Triangle
                        || kind == ShapeKind.Box && MathF.Min(half.X, MathF.Min(half.Y, half.Z)) < wheel.Radius - Rounding(wheel);
                    bool deep = TotalDepth(cold[..n]) >= Rounding(wheel);
                    if (memoryKind == 1 && plate && deep) continue;
                    if (n == 0 && m == 0) continue;
                    if (truth == null)
                    {
                        truth = new LeastWayOut(wheel, set, 0, axle);
                        least = truth.At(hub).Depth;
                    }
                    // Each search against the truth: depth, and its direction a way out.
                    double off = 0;
                    Vector3 coldWay = Way(cold[..n]), warmWay = Way(warm[..m]);
                    off = Math.Max(off, Math.Abs(TotalDepth(cold[..n]) - Math.Max(least, 0)));
                    off = Math.Max(off, Math.Abs(TotalDepth(warm[..m]) - Math.Max(least, 0)));
                    if (n > 0) off = Math.Max(off, truth.Along(hub, coldWay) - least);
                    if (m > 0) off = Math.Max(off, truth.Along(hub, warmWay) - least);
                    // Warm against cold: direction and place differ only between two ways out.
                    double apart = 0;
                    if (n == m)
                        for (int i = 0; i < n; i++)
                            apart = Math.Max(apart, Math.Max((cold[i].Point - warm[i].Point).Length(), (cold[i].Normal - warm[i].Normal).Length()));
                    else apart = double.PositiveInfinity;
                    bool two = n > 0 && m > 0 && Vector3.Dot(coldWay, warmWay) < 1 - 1e-6f;
                    if (apart > Limit && !two && n == m) off = Math.Max(off, apart);
                    else if (apart > Limit && two) twoWays++;
                    if (n == m && apart > worstPlace && !two) { worstPlace = apart; placeAt = what; }
                    compared += n;
                    if (off > worst)
                    {
                        worst = off;
                        worstAt = $"{what}, {wheel.Id}, true least {least * 1000:F2} mm, cold {TotalDepth(cold[..n]) * 1000:F2} mm, warm {TotalDepth(warm[..m]) * 1000:F2} mm"
                            + (n > 0 ? $", along cold's way {truth.Along(hub, coldWay) * 1000:F2} mm" : "") + (m > 0 ? $", along warm's {truth.Along(hub, warmWay) * 1000:F2} mm" : "");
                    }
                }
            }
            lines.Add($"{kind}: {compared} contacts, worst off the truth {worst * 1000:F4} mm ({worstAt}); warm and cold apart on one way out at most {worstPlace * 1000:F4} mm ({placeAt}); {twoWays} on two equal ways out");
            worsts.Add(($"{kind}, {worstAt}", worst));
        }
        Report("contacts found cold and with a memory, against the brute-force least way out:");
        foreach (var l in lines) Report("  " + l);
        foreach (var (what, worst) in worsts.OrderByDescending(w => w.Item2)) Check.Below($"{what}: contacts found off the true least way out (m)", worst, Limit);
    }

    /// <summary>The direction of a search's contacts: depth times normal summed, as the force takes it.</summary>
    private static Vector3 Way(ReadOnlySpan<WheelHit> hits)
    {
        Vector3 sum = default;
        foreach (var h in hits) sum += h.Depth * h.Normal;
        return sum.LengthSquared() > 0 ? Vector3.Normalize(sum) : default;
    }

    private static ConvexShape RandomShape(Random random, ObstacleSet set, ShapeKind kind, Vector3 hub, WheelSpec wheel)
    {
        Quaternion rotation = RandomRotation(random);
        float size = 0.05f + random.NextSingle() * 0.6f;
        Vector3 half = new(size, size * (0.2f + random.NextSingle()), size * (0.2f + random.NextSingle()));
        Vector3 position = hub + RandomUnit(random) * (random.NextSingle() * (wheel.Radius + 0.5f * wheel.Width + half.Length() + 0.05f));
        ConvexShape shape = kind switch
        {
            ShapeKind.Sphere => Shape(kind, position, rotation, new Vector3(size, 0, 0)),
            ShapeKind.Capsule => Shape(kind, position, rotation, new Vector3(0.4f * size, half.Y, 0)),
            ShapeKind.Cylinder => Shape(kind, position, rotation, new Vector3(size, half.Y, 0)),
            ShapeKind.Hull => Vertices(set, kind, RockVertices(random, 32, half), position, rotation),
            ShapeKind.Triangle => Vertices(set, kind, RockVertices(random, 3, half), position, rotation),
            _ => Shape(kind, position, rotation, half),
        };
        shape.Id = 7;
        return shape;
    }

    // ---- cost ----

    private static void Find_allocates_nothing()
    {
        var random = new Random(3);
        var set = new ObstacleSet();
        set.TryAdd(Vertices(set, ShapeKind.Hull, RockVertices(random, 32, new Vector3(0.2f)), new Vector3(0, -0.2f, 0.1f), RandomRotation(random)));
        set.TryAdd(Shape(ShapeKind.Box, new Vector3(0, -0.5f, 0), Quaternion.Identity, new Vector3(100, 0.5f, 100)));
        set.TryAdd(Shape(ShapeKind.Cylinder, new Vector3(0.2f, -0.1f, 0), Quaternion.Identity, new Vector3(0.3f, 0.1f, 0)));
        var wheel = LabWheels.Chevron;
        Span<WheelHit> hits = stackalloc WheelHit[4];
        ReadOnlySpan<int> all = [0, 1, 2];
        Vector3 hub = new(0, wheel.Radius - 0.01f, 0);
        var memory = new WheelContactMemory();
        WheelContact.Find(wheel, hub, Vector3.UnitX, set, all, hits);
        WheelContact.Find(wheel, hub, Vector3.UnitX, set, all, hits, memory);
        WheelContact.FirstTouch(wheel, hub, Vector3.UnitX, new Vector3(0, -0.5f, 0.5f), set, all);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
        {
            Vector3 at = hub + new Vector3(0, 0, i * 1e-5f);
            WheelContact.Find(wheel, at, Vector3.UnitX, set, all, hits);
            WheelContact.Find(wheel, at, Vector3.UnitX, set, all, hits, memory);
            WheelContact.FirstTouch(wheel, at, Vector3.UnitX, new Vector3(0.1f, -0.5f, 0.5f), set, all);
            WheelContact.Distance(wheel, at, Vector3.UnitX, set, 0, out _, out _, out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check.True(allocated == 0, $"{allocated} bytes allocated in 10 000 calls");
    }

    /// <summary>
    /// Find against one hull of 32 vertices the wheel touches, over 256 poses (some standing flat on a face), cold and
    /// with each wheel's memory from a pose 5 mm and 2 degrees away (a rover's substep at speed). Best of 8 rounds so
    /// other work on the machine counts less. It reports its numbers against the 1.5 us warm target and fails only
    /// at four times that, so a busy machine does not fail it; skipped on CI.
    /// </summary>
    private static void Obstacle_benchmark()
    {
        var random = new Random(11);
        var wheel = LabWheels.Chevron;
        const int Poses = 256;
        var sets = new ObstacleSet[Poses];
        var hubs = new Vector3[2 * Poses];
        var axles = new Vector3[2 * Poses];
        var memories = new WheelContactMemory[Poses];
        int touching = 0;
        Span<WheelHit> hits = stackalloc WheelHit[4];
        for (int i = 0; i < Poses; i++)
        {
            var set = new ObstacleSet();
            var rock = Vertices(set, ShapeKind.Hull, RockVertices(random, 32, new Vector3(0.3f, 0.2f, 0.25f)), Vector3.Zero, RandomRotation(random));
            rock.Id = 40 + i;
            set.TryAdd(rock);
            Vector3 axle = RandomUnit(random), dir = RandomUnit(random);
            // Back the wheel off along dir until it just touches, then press 1 to 2 cm in.
            float lo = 0, hi = 2;
            for (int k = 0; k < 40; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (WheelContact.Distance(wheel, dir * mid, axle, set, 0, out _, out _, out _) < 0) lo = mid; else hi = mid;
            }
            hubs[i] = dir * (hi - 0.01f - 0.01f * random.NextSingle());
            axles[i] = axle;
            // The same wheel a moment later.
            hubs[Poses + i] = hubs[i] + 0.005f * RandomUnit(random);
            axles[Poses + i] = Vector3.Transform(axle, Quaternion.CreateFromAxisAngle(RandomUnit(random), 2 * Deg));
            sets[i] = set;
            memories[i] = new WheelContactMemory();
            touching += WheelContact.Find(wheel, hubs[i], axle, set, [0], hits) > 0 ? 1 : 0;
        }
        double cold = Time(null), warm = Time(memories);
        Report($"benchmark WheelContact.Find, hull of 32 vertices, {touching}/{Poses} poses touching: cold {cold:F3} us, warm {warm:F3} us per call");
        Check.True(touching == Poses, "every pose touches");
        if (Environment.GetEnvironmentVariable("CI") == "true") return;
        Check.Below("microseconds per hull, warm (target 1.5)", warm, 4 * 1.5);

        double Time(WheelContactMemory[]? memory)
        {
            Span<WheelHit> found = stackalloc WheelHit[4];
            ReadOnlySpan<int> first = [0];
            // Pass after pass each wheel moves between its two poses, so the memory is always one step old.
            for (int i = 0; i < 20_000; i++)
            {
                int k = i & (Poses - 1), at = k + ((i >> 8) & 1) * Poses;
                WheelContact.Find(wheel, hubs[at], axles[at], sets[k], first, found, memory?[k]);
            }
            double best = double.MaxValue;
            var priority = Thread.CurrentThread.Priority;
            Thread.CurrentThread.Priority = ThreadPriority.Highest;
            try
            {
                const int Calls = 100_000;
                for (int round = 0; round < 8; round++)
                {
                    var clock = Stopwatch.StartNew();
                    for (int i = 0; i < Calls; i++)
                    {
                        int k = i & (Poses - 1), at = k + ((i >> 8) & 1) * Poses;
                        WheelContact.Find(wheel, hubs[at], axles[at], sets[k], first, found, memory?[k]);
                    }
                    best = Math.Min(best, clock.Elapsed.TotalMilliseconds * 1000 / Calls);
                }
            }
            finally
            {
                Thread.CurrentThread.Priority = priority;
            }
            return best;
        }
    }

    private static void Report(string line) => Console.WriteLine("     " + line);
}
