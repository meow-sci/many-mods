// Ported from Ghostty (MIT), src/font/sprite/draw/geometric_shapes.zig.
// Geometric Shapes | U+25A0...U+25FF (only ◢◣◤◥ ◸◹◺◿, like Ghostty)

namespace TerminalKit.Text.Sprites;

/// <summary>The corner triangles of Geometric Shapes Ghostty draws.</summary>
internal static class GeometricShapes
{
    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        switch (cp)
        {
            case 0x25E2: CornerTriangle(ref p, BoxDrawing.Corner.BR); break;
            case 0x25E3: CornerTriangle(ref p, BoxDrawing.Corner.BL); break;
            case 0x25E4: CornerTriangle(ref p, BoxDrawing.Corner.TL); break;
            case 0x25E5: CornerTriangle(ref p, BoxDrawing.Corner.TR); break;
            case 0x25F8: CornerTriangleOutline(ref p, BoxDrawing.Corner.TL); break;
            case 0x25F9: CornerTriangleOutline(ref p, BoxDrawing.Corner.TR); break;
            case 0x25FA: CornerTriangleOutline(ref p, BoxDrawing.Corner.BL); break;
            case 0x25FF: CornerTriangleOutline(ref p, BoxDrawing.Corner.BR); break;
        }
    }

    private static void Corners(float w, float h, BoxDrawing.Corner corner, out V2 a, out V2 b, out V2 c)
    {
        switch (corner)
        {
            case BoxDrawing.Corner.TL:
                a = new V2(0, 0);
                b = new V2(0, h);
                c = new V2(w, 0);
                break;
            case BoxDrawing.Corner.TR:
                a = new V2(0, 0);
                b = new V2(w, h);
                c = new V2(w, 0);
                break;
            case BoxDrawing.Corner.BL:
                a = new V2(0, 0);
                b = new V2(0, h);
                c = new V2(w, h);
                break;
            default:
                a = new V2(0, h);
                b = new V2(w, h);
                c = new V2(w, 0);
                break;
        }
    }

    /// <summary>A filled half-cell triangle in a corner (Ghostty's <c>cornerTriangleShade</c>).</summary>
    public static void CornerTriangle<TSink>(ref SpritePainter<TSink> p, BoxDrawing.Corner corner) where TSink : struct, IPathSink
    {
        Corners(p.W, p.H, corner, out V2 a, out V2 b, out V2 c);
        p.Triangle(a.X, a.Y, b.X, b.Y, c.X, c.Y);
    }

    /// <summary>
    /// The outline of a corner triangle, stroked on the inside with the light thickness (Ghostty's
    /// <c>innerStrokePath</c>): the triangle minus the triangle inset by the thickness.
    /// </summary>
    public static void CornerTriangleOutline<TSink>(ref SpritePainter<TSink> p, BoxDrawing.Corner corner) where TSink : struct, IPathSink
    {
        Corners(p.W, p.H, corner, out V2 a, out V2 b, out V2 c);
        InsetTriangleRing(ref p, a, b, c, p.Light);
    }

    /// <summary>Emits a triangle and, as a hole, the same triangle with its edges moved inwards by t.</summary>
    internal static void InsetTriangleRing<TSink>(ref SpritePainter<TSink> p, V2 a, V2 b, V2 c, float t) where TSink : struct, IPathSink
    {
        p.Triangle(a.X, a.Y, b.X, b.Y, c.X, c.Y);

        V2 centroid = (a + b + c) * (1f / 3f);
        if (!InsetEdge(a, b, centroid, t, out V2 ab0, out V2 abDir)
            || !InsetEdge(b, c, centroid, t, out V2 bc0, out V2 bcDir)
            || !InsetEdge(c, a, centroid, t, out V2 ca0, out V2 caDir))
        {
            return;
        }

        if (!LineIntersect(ca0, caDir, ab0, abDir, out V2 ia)
            || !LineIntersect(ab0, abDir, bc0, bcDir, out V2 ib)
            || !LineIntersect(bc0, bcDir, ca0, caDir, out V2 ic))
        {
            return;
        }

        // The inset triangle collapses (and turns over) when t is too large for the triangle.
        float outer = V2.Cross(b - a, c - a), inner = V2.Cross(ib - ia, ic - ia);
        if (MathF.Sign(outer) != MathF.Sign(inner) || MathF.Abs(inner) >= MathF.Abs(outer)) return;

        p.Begin(ia.X, ia.Y);
        p.L(ib.X, ib.Y);
        p.L(ic.X, ic.Y);
        p.End(hole: true);
    }

    private static bool InsetEdge(V2 p0, V2 p1, V2 inside, float t, out V2 origin, out V2 dir)
    {
        dir = p1 - p0;
        V2 n = V2.Normal(dir);
        if (V2.Dot(n, inside - p0) < 0f) n = n * -1f;
        origin = p0 + n * t;
        return dir.Length > 1e-9f;
    }

    internal static bool LineIntersect(V2 p, V2 u, V2 q, V2 v, out V2 r)
    {
        float cross = V2.Cross(u, v);
        if (MathF.Abs(cross) < 1e-12f)
        {
            r = default;
            return false;
        }

        float s = V2.Cross(q - p, v) / cross;
        r = p + u * s;
        return true;
    }
}
