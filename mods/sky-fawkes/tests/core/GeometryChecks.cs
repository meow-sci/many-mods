using System.Numerics;
using SkyFawkes.Geometry;

namespace SkyFawkes.CoreChecks;

/// <summary>Checks for src/Core/Geometry: the axes of a craft's box of gas, and finding a craft's windows.</summary>
public static class GeometryChecks
{
    public static void Run(CheckRunner checks)
    {
        checks.Group("flow frame", () => FlowFrameChecks(checks));
        checks.Group("windows: a glass mesh split into its windows", () => Windows(checks));
    }

    private static void FlowFrameChecks(CheckRunner checks)
    {
        var rng = new Rng(3);
        Vector3 minusA = -FlowFrame.ReferenceA;
        float worstUnit = 0f, worstOrtho = 0f, worstHanded = 1f, worstCross = 0f, worstTurn = 0f;
        int continuityCount = 0;
        const float step = 0.5f * MathF.PI / 180f;
        for (int i = 0; i < 400; i++)
        {
            Vector3 f = rng.OnSphere();
            FlowFrame.Compute(f, out Vector3 e1, out Vector3 e2);
            worstUnit = MathF.Max(worstUnit, MathF.Max(MathF.Abs(e1.Length() - 1f), MathF.Abs(e2.Length() - 1f)));
            worstOrtho = MathF.Max(worstOrtho, MathF.Max(MathF.Abs(Vector3.Dot(e1, f)),
                MathF.Max(MathF.Abs(Vector3.Dot(e2, f)), MathF.Abs(Vector3.Dot(e1, e2)))));
            worstHanded = MathF.Min(worstHanded, Vector3.Dot(Vector3.Cross(e1, e2), f));
            worstCross = MathF.Max(worstCross, (Vector3.Cross(f, e1) - e2).Length());

            // Continuity away from -A (outside a 45 degree cone around it).
            if (Vector3.Dot(f, minusA) < MathF.Cos(MathF.PI / 4f))
            {
                Vector3 side = Vector3.Normalize(Vector3.Cross(f, rng.OnSphere()));
                Vector3 g = f * MathF.Cos(step) + side * MathF.Sin(step);
                FlowFrame.Compute(g, out Vector3 g1, out _);
                worstTurn = MathF.Max(worstTurn, MathF.Acos(Math.Clamp(Vector3.Dot(e1, g1), -1f, 1f)) * 180f / MathF.PI);
                continuityCount++;
            }
        }

        checks.Check(worstUnit < 1e-5f, $"frame axes are unit length over 400 directions (worst {worstUnit:E1})");
        checks.Check(worstOrtho < 1e-5f, $"e1, e2 and flow are mutually orthogonal (worst {worstOrtho:E1})");
        checks.Check(worstHanded > 0.9999f && worstCross < 1e-6f, "frame is right-handed: cross(flow, e1) == e2");
        checks.Check(continuityCount > 200 && worstTurn < 2f,
            $"a 0.5 degree flow change turns e1 by < 2 degrees away from -A (worst {worstTurn:F3} over {continuityCount})");

        FlowFrame.Compute(Vector3.UnitZ, out Vector3 z1, out Vector3 z2);
        FlowFrame.Compute(Vector3.Zero, out Vector3 zero1, out Vector3 zero2);
        FlowFrame.Compute(new Vector3(float.NaN, 0f, 1f), out Vector3 nan1, out _);
        FlowFrame.Compute(new Vector3(0f, 0f, 7f), out Vector3 long1, out _);
        checks.Check(zero1 == z1 && zero2 == z2 && nan1 == z1 && (long1 - z1).Length() < 1e-6f,
            "zero / NaN flow falls back to +Z and non-unit flow is normalised");

        // Shader formula reproduced in float for +Z: k = dot(f,B)/max(1+dot(f,A),1e-4), e1 = normalize(B - (A+f)k).
        Vector3 a = FlowFrame.ReferenceA, b = FlowFrame.ReferenceB;
        float k = Vector3.Dot(Vector3.UnitZ, b) / MathF.Max(1f + Vector3.Dot(Vector3.UnitZ, a), 1e-4f);
        Vector3 expected = Vector3.Normalize(b - (a + Vector3.UnitZ) * k);
        checks.Check((expected - z1).Length() < 1e-6f, "matches the sfFlowFrame formula");
        FlowFrame.Compute(minusA, out Vector3 antipode, out _);
        checks.Check(float.IsFinite(antipode.X) && MathF.Abs(antipode.Length() - 1f) < 1e-5f, "flow == -A still yields a finite frame");
    }

    /// <summary>A disc of glass as a fan of triangles about <paramref name="center"/> in the plane of
    /// <paramref name="u"/> and <paramref name="v"/>, semi-axes <paramref name="a"/> and <paramref name="b"/>.</summary>
    private static void AddDisc(List<Vector3> triangles, Vector3 center, Vector3 u, Vector3 v, float a, float b, int segments, bool flip = false)
    {
        for (int i = 0; i < segments; i++)
        {
            float t0 = 2f * MathF.PI * i / segments, t1 = 2f * MathF.PI * (i + 1) / segments;
            Vector3 p0 = center + u * (a * MathF.Cos(t0)) + v * (b * MathF.Sin(t0));
            Vector3 p1 = center + u * (a * MathF.Cos(t1)) + v * (b * MathF.Sin(t1));
            triangles.Add(center);
            triangles.Add(flip ? p1 : p0);
            triangles.Add(flip ? p0 : p1);
        }
    }

    private static void Windows(CheckRunner checks)
    {
        // Two windows in one mesh, as a capsule's glass part holds them: a round one with an inner pane 2 cm behind
        // its outer one (wound the other way), and an oval one tilted 30 degrees, 0.9 m from it.
        var glass = new List<Vector3>();
        Vector3 roundAt = new(0.1f, 0.45f, -0.6f);
        AddDisc(glass, roundAt, Vector3.UnitX, Vector3.UnitY, 0.25f, 0.25f, 64);
        AddDisc(glass, roundAt + new Vector3(0f, 0f, 0.02f), Vector3.UnitX, Vector3.UnitY, 0.25f, 0.25f, 64, flip: true);
        Vector3 ovalAt = new(0.1f, -0.45f, -0.6f);
        Vector3 tiltU = Vector3.Normalize(new Vector3(1f, 0f, MathF.Tan(MathF.PI / 6f)));
        AddDisc(glass, ovalAt, tiltU, Vector3.UnitY, 0.3f, 0.15f, 48);
        // A speck of glass (a gauge's cover) is not a window, and junk triangles are left out.
        AddDisc(glass, new Vector3(1f, 1f, 1f), Vector3.UnitX, Vector3.UnitY, 0.01f, 0.01f, 8);
        glass.AddRange([new Vector3(float.NaN, 0f, 0f), Vector3.Zero, Vector3.UnitX, Vector3.One, Vector3.One, Vector3.One]);

        WindowShape[] windows = WindowShapes.Find(glass.ToArray());
        checks.Check(windows.Length == 2, $"two windows ({windows.Length}): the panes of one are one, the speck and the junk are none");
        if (windows.Length != 2)
        {
            return;
        }

        WindowShape round = windows.OrderBy(w => w.Center.Y).Last(), oval = windows.OrderBy(w => w.Center.Y).First();
        checks.Check(Vector3.Distance(round.Center, roundAt + new Vector3(0f, 0f, 0.01f)) < 1e-3f
                     && MathF.Abs(MathF.Abs(round.Normal.Z) - 1f) < 1e-4f,
            $"the round window's middle is between its panes ({round.Center}) and its normal along z ({round.Normal})");
        // A 64-sided polygon lets through a little less than its circle: its area over pi.
        float polygon = 0.5f * 64f * 0.25f * 0.25f * MathF.Sin(2f * MathF.PI / 64f) / MathF.PI;
        checks.Check(MathF.Abs(round.RadiusSquared - polygon) < 0.02f * polygon,
            $"two panes count once: r^2 {round.RadiusSquared:F4}, a pane's area over pi {polygon:F4}");
        Vector3 tiltN = Vector3.Cross(tiltU, Vector3.UnitY);
        float ellipse = 0.5f * 48f * 0.3f * 0.15f * MathF.Sin(2f * MathF.PI / 48f) / MathF.PI;
        checks.Check(Vector3.Distance(oval.Center, ovalAt) < 1e-3f && MathF.Abs(MathF.Abs(Vector3.Dot(oval.Normal, tiltN)) - 1f) < 1e-4f
                     && MathF.Abs(oval.RadiusSquared - ellipse) < 0.02f * ellipse,
            $"the tilted oval: middle {oval.Center}, normal {oval.Normal} along {tiltN}, r^2 {oval.RadiusSquared:F4} (a * b about {ellipse:F4})");

        // A window of two triangles (a quad 1 m by 0.5 m): a uniform rectangle's spread is w*h/3 against w*h/pi.
        var quad = new Vector3[]
        {
            new(0f, 0f, 0f), new(1f, 0f, 0f), new(1f, 0.5f, 0f),
            new(0f, 0f, 0f), new(1f, 0.5f, 0f), new(0f, 0.5f, 0f),
        };
        WindowShape[] one = WindowShapes.Find(quad);
        checks.Check(one.Length == 1 && MathF.Abs(one[0].RadiusSquared - 0.5f / 3f) < 1e-3f && MathF.Abs(one[0].Area - 0.5f) < 1e-5f,
            $"a quad is one window: r^2 {(one.Length > 0 ? one[0].RadiusSquared : float.NaN):F4} (w h / 3 = {0.5f / 3f:F4}), area {(one.Length > 0 ? one[0].Area : float.NaN):F4}");
        checks.Check(WindowShapes.Find([]).Length == 0 && WindowShapes.Find([Vector3.One, Vector3.One]).Length == 0,
            "no triangles, no windows");
    }

    private sealed class Rng(uint seed)
    {
        private uint state = seed == 0 ? 1u : seed;

        public float Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state >> 8) * (1f / 16777216f);
        }

        /// <summary>Uniform in [-h, h]^3.</summary>
        public Vector3 InCube(float half) => new((Next() * 2f - 1f) * half, (Next() * 2f - 1f) * half, (Next() * 2f - 1f) * half);

        public Vector3 OnSphere()
        {
            while (true)
            {
                Vector3 v = InCube(1f);
                float lengthSq = v.LengthSquared();
                if (lengthSq > 1e-4f && lengthSq <= 1f)
                {
                    return v / MathF.Sqrt(lengthSq);
                }
            }
        }
    }
}
