// Ported from Ghostty (MIT), src/font/sprite/draw/braille.zig.
// Braille Patterns | U+2800...U+28FF

namespace TerminalKit.Text.Sprites;

/// <summary>Braille Patterns (U+2800–U+28FF) as square dots on a 2×4 grid.</summary>
internal static class Braille
{
    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float w, xm, xs, ym, ys;
        if (p.Snap) Layout(p.W, p.H, out w, out xm, out xs, out ym, out ys);
        else LayoutContinuous(p.W, p.H, out w, out xm, out xs, out ym, out ys);

        float x0 = xm, x1 = xm + w + xs;
        float y0 = ym, y1 = y0 + w + ys, y2 = y1 + w + ys, y3 = y2 + w + ys;

        // Bit layout matches the codepoint: dots 1,2,3 (left), 4,5,6 (right), 7 (left), 8 (right).
        int bits = cp & 0xFF;
        if ((bits & 0x01) != 0) p.Box(x0, y0, x0 + w, y0 + w);
        if ((bits & 0x02) != 0) p.Box(x0, y1, x0 + w, y1 + w);
        if ((bits & 0x04) != 0) p.Box(x0, y2, x0 + w, y2 + w);
        if ((bits & 0x08) != 0) p.Box(x1, y0, x1 + w, y0 + w);
        if ((bits & 0x10) != 0) p.Box(x1, y1, x1 + w, y1 + w);
        if ((bits & 0x20) != 0) p.Box(x1, y2, x1 + w, y2 + w);
        if ((bits & 0x40) != 0) p.Box(x0, y3, x0 + w, y3 + w);
        if ((bits & 0x80) != 0) p.Box(x1, y3, x1 + w, y3 + w);
    }

    /// <summary>Ghostty's integer layout: hand out the leftover pixels in a fixed priority order.</summary>
    internal static void Layout(float width, float height, out float dot, out float xMargin, out float xSpacing,
        out float yMargin, out float ySpacing)
    {
        int cw = (int)width, ch = (int)height;
        int w = Math.Min(cw / 4, ch / 8);
        int xs = cw / 4, ys = ch / 8;
        int xm = xs / 2, ym = ys / 2;
        int xLeft = cw - 2 * xm - xs - 2 * w;
        int yLeft = ch - 2 * ym - 3 * ys - 4 * w;

        // First, try hard to ensure the dot width is non-zero.
        if (xLeft >= 2 && yLeft >= 4 && w == 0)
        {
            w++;
            xLeft -= 2;
            yLeft -= 4;
        }

        // Second, prefer a non-zero margin.
        if (xLeft >= 2 && xm == 0)
        {
            xm = 1;
            xLeft -= 2;
        }

        if (yLeft >= 2 && ym == 0)
        {
            ym = 1;
            yLeft -= 2;
        }

        // Third, increase spacing.
        if (xLeft >= 1)
        {
            xs++;
            xLeft--;
        }

        if (yLeft >= 3)
        {
            ys++;
            yLeft -= 3;
        }

        // Fourth, margins.
        if (xLeft >= 2)
        {
            xm++;
            xLeft -= 2;
        }

        if (yLeft >= 2)
        {
            ym++;
            yLeft -= 2;
        }

        // Last, increase dot width.
        if (xLeft >= 2 && yLeft >= 4)
        {
            w++;
        }

        dot = w;
        xMargin = xm;
        xSpacing = xs;
        yMargin = ym;
        ySpacing = ys;
    }

    /// <summary>
    /// The continuous counterpart: dots of min(w/4, h/8), the rest split margin : spacing : margin as
    /// 1 : 2 : 1 across and 1 : 2 : 2 : 2 : 1 down, which is what Ghostty's layout converges to.
    /// </summary>
    private static void LayoutContinuous(float width, float height, out float dot, out float xMargin, out float xSpacing,
        out float yMargin, out float ySpacing)
    {
        dot = MathF.Min(width / 4f, height / 8f);
        float xRest = width - 2f * dot, yRest = height - 4f * dot;
        xMargin = xRest / 4f;
        xSpacing = xRest / 2f;
        yMargin = yRest / 8f;
        ySpacing = yRest / 4f;
    }
}
