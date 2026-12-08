// Ported from Ghostty (MIT), src/font/sprite/draw/powerline.zig.
// Powerline + Powerline Extra Symbols | U+E0B0...U+E0BF, U+E0D2, U+E0D4

namespace TerminalKit.Text.Sprites;

/// <summary>The geometric Powerline glyphs Ghostty draws (not the stylized ones).</summary>
internal static class Powerline
{
    /// <summary>Coefficient for approximating a quarter circle with a cubic.</summary>
    private const float Kappa = (1.41421356f - 1f) * 4f / 3f;

    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float w = p.W, h = p.H;
        switch (cp)
        {
            case 0xE0B0: p.Triangle(0, 0, w, h / 2f, 0, h); break;
            case 0xE0B1: Chevron(ref p); break;
            case 0xE0B2: p.Triangle(w, 0, 0, h / 2f, w, h); break;
            case 0xE0B3:
                p.FlipX = true;
                Chevron(ref p);
                p.FlipX = false;
                break;
            case 0xE0B4: HalfDisc(ref p); break;
            case 0xE0B5: HalfCircleOutline(ref p); break;
            case 0xE0B6:
                p.FlipX = true;
                HalfDisc(ref p);
                p.FlipX = false;
                break;
            case 0xE0B7:
                p.FlipX = true;
                HalfCircleOutline(ref p);
                p.FlipX = false;
                break;
            case 0xE0B8: p.Triangle(0, 0, w, h, 0, h); break;
            case 0xE0B9: BoxDrawing.LightDiagonalUpperLeftToLowerRight(ref p); break;
            case 0xE0BA: p.Triangle(w, 0, w, h, 0, h); break;
            case 0xE0BB: BoxDrawing.LightDiagonalUpperRightToLowerLeft(ref p); break;
            case 0xE0BC: p.Triangle(0, 0, w, 0, 0, h); break;
            case 0xE0BD: BoxDrawing.LightDiagonalUpperRightToLowerLeft(ref p); break;
            case 0xE0BE: p.Triangle(0, 0, w, 0, w, h); break;
            case 0xE0BF: BoxDrawing.LightDiagonalUpperLeftToLowerRight(ref p); break;
            case 0xE0D2: Flame(ref p); break;
            case 0xE0D4:
                p.FlipX = true;
                Flame(ref p);
                p.FlipX = false;
                break;
        }
    }

    /// <summary>
    /// : the open polyline (0,0) → (w,h/2) → (0,h) stroked with butt caps and a miter join, as
    /// z2d strokes it. The miter tip and the caps overhang the cell slightly, like in Ghostty.
    /// </summary>
    private static void Chevron<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float ht = p.Light / 2f;
        V2 a = new(0, 0), b = new(p.W, p.H / 2f), c = new(0, p.H);
        V2 d1 = b - a, d2 = c - b;
        V2 n1 = V2.Normal(d1) * ht, n2 = V2.Normal(d2) * ht;

        if (!GeometricShapes.LineIntersect(a + n1, d1, b + n2, d2, out V2 j1)) j1 = b + n1;
        if (!GeometricShapes.LineIntersect(a - n1, d1, b - n2, d2, out V2 j2)) j2 = b - n1;

        V2 s0 = a + n1, e0 = c + n2, e1 = c - n2, s1 = a - n1;
        p.Begin(s0.X, s0.Y);
        p.L(j1.X, j1.Y);
        p.L(e0.X, e0.Y);
        p.L(e1.X, e1.Y);
        p.L(j2.X, j2.Y);
        p.L(s1.X, s1.Y);
        p.End();
    }

    /// <summary>: a filled half circle (or capsule end) against the left edge.</summary>
    private static void HalfDisc<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float h = p.H;
        float r = MathF.Min(p.W, h / 2f);
        float c = Kappa;
        p.Begin(0, 0);
        p.C(r * c, 0, r, r - r * c, r, r);
        p.L(r, h - r);
        p.C(r, h - r + r * c, r * c, h, 0, h);
        p.End();
    }

    /// <summary>
    /// : the outline of , stroked on the inside with the light thickness. The inner side is the
    /// concentric quarter circles of radius r − t (the exact offset of a circular arc).
    /// </summary>
    private static void HalfCircleOutline<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float h = p.H, t = p.Light;
        float r = MathF.Min(p.W, h / 2f);
        float c = Kappa;
        float ri = MathF.Max(0f, r - t);

        p.Begin(0, 0);
        p.L(1, 0);
        p.C(r * c, 0, r, r - r * c, r, r);
        p.L(r, h - r);
        p.C(r, h - r + r * c, r * c, h, 1, h);
        p.L(0, h);
        // Inner side, going back up.
        p.L(0, h - t);
        if (ri > 0f)
        {
            p.C(ri * c, h - t, ri, h - r + ri * c, ri, h - r);
            p.L(ri, r);
            p.C(ri, r - ri * c, ri * c, t, 0, t);
        }

        p.End();
    }

    /// <summary>: two wedges meeting at the middle, leaving a light line's gap between them.</summary>
    private static void Flame<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float w = p.W, h = p.H, t = p.Light;

        p.Begin(0, 0);
        p.L(w, 0);
        p.L(w / 2f, h / 2f - t / 2f);
        p.L(0, h / 2f - t / 2f);
        p.End();

        p.Begin(0, h);
        p.L(w, h);
        p.L(w / 2f, h / 2f + t / 2f);
        p.L(0, h / 2f + t / 2f);
        p.End();
    }
}
