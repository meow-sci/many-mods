// Ported from Ghostty (MIT), src/font/sprite/draw/box.zig and src/font/sprite/draw/common.zig.
// Box Drawing | U+2500...U+257F

namespace TerminalKit.Text.Sprites;

/// <summary>Box Drawing (U+2500–U+257F) and the shared line helpers other sets reuse.</summary>
internal static class BoxDrawing
{
    // Line styles, two bits each, packed up|right|down|left (Ghostty's `Lines` packed struct).
    internal const int None = 0, Light = 1, Heavy = 2, Double = 3;

    internal static byte Lines(int up = None, int right = None, int down = None, int left = None) =>
        (byte)(up | (right << 2) | (down << 4) | (left << 6));

    internal enum Corner
    {
        TL,
        TR,
        BL,
        BR,
    }

    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float l = p.Light, h = p.Heavy;
        switch (cp)
        {
            case 0x2504: DashHorizontal(ref p, 3, l, MathF.Max(4f, l)); return;
            case 0x2505: DashHorizontal(ref p, 3, h, MathF.Max(4f, l)); return;
            case 0x2506: DashVertical(ref p, 3, l, MathF.Max(4f, l)); return;
            case 0x2507: DashVertical(ref p, 3, h, MathF.Max(4f, l)); return;
            case 0x2508: DashHorizontal(ref p, 4, l, MathF.Max(4f, l)); return;
            case 0x2509: DashHorizontal(ref p, 4, h, MathF.Max(4f, l)); return;
            case 0x250A: DashVertical(ref p, 4, l, MathF.Max(4f, l)); return;
            case 0x250B: DashVertical(ref p, 4, h, MathF.Max(4f, l)); return;
            case 0x254C: DashHorizontal(ref p, 2, l, l); return;
            case 0x254D: DashHorizontal(ref p, 2, h, h); return;
            case 0x254E: DashVertical(ref p, 2, l, h); return;
            case 0x254F: DashVertical(ref p, 2, h, h); return;
            case 0x256D: Arc(ref p, Corner.BR); return;
            case 0x256E: Arc(ref p, Corner.BL); return;
            case 0x256F: Arc(ref p, Corner.TL); return;
            case 0x2570: Arc(ref p, Corner.TR); return;
            case 0x2571: LightDiagonalUpperRightToLowerLeft(ref p); return;
            case 0x2572: LightDiagonalUpperLeftToLowerRight(ref p); return;
            case 0x2573: LightDiagonalCross(ref p); return;
        }

        LinesChar(ref p, LinesFor(cp));
    }

    /// <summary>The line specification of every plain intersection-style codepoint.</summary>
    private static byte LinesFor(int cp) => cp switch
    {
        0x2500 => Lines(left: Light, right: Light),
        0x2501 => Lines(left: Heavy, right: Heavy),
        0x2502 => Lines(up: Light, down: Light),
        0x2503 => Lines(up: Heavy, down: Heavy),
        0x250C => Lines(down: Light, right: Light),
        0x250D => Lines(down: Light, right: Heavy),
        0x250E => Lines(down: Heavy, right: Light),
        0x250F => Lines(down: Heavy, right: Heavy),
        0x2510 => Lines(down: Light, left: Light),
        0x2511 => Lines(down: Light, left: Heavy),
        0x2512 => Lines(down: Heavy, left: Light),
        0x2513 => Lines(down: Heavy, left: Heavy),
        0x2514 => Lines(up: Light, right: Light),
        0x2515 => Lines(up: Light, right: Heavy),
        0x2516 => Lines(up: Heavy, right: Light),
        0x2517 => Lines(up: Heavy, right: Heavy),
        0x2518 => Lines(up: Light, left: Light),
        0x2519 => Lines(up: Light, left: Heavy),
        0x251A => Lines(up: Heavy, left: Light),
        0x251B => Lines(up: Heavy, left: Heavy),
        0x251C => Lines(up: Light, down: Light, right: Light),
        0x251D => Lines(up: Light, down: Light, right: Heavy),
        0x251E => Lines(up: Heavy, right: Light, down: Light),
        0x251F => Lines(down: Heavy, right: Light, up: Light),
        0x2520 => Lines(up: Heavy, down: Heavy, right: Light),
        0x2521 => Lines(down: Light, right: Heavy, up: Heavy),
        0x2522 => Lines(up: Light, right: Heavy, down: Heavy),
        0x2523 => Lines(up: Heavy, down: Heavy, right: Heavy),
        0x2524 => Lines(up: Light, down: Light, left: Light),
        0x2525 => Lines(up: Light, down: Light, left: Heavy),
        0x2526 => Lines(up: Heavy, left: Light, down: Light),
        0x2527 => Lines(down: Heavy, left: Light, up: Light),
        0x2528 => Lines(up: Heavy, down: Heavy, left: Light),
        0x2529 => Lines(down: Light, left: Heavy, up: Heavy),
        0x252A => Lines(up: Light, left: Heavy, down: Heavy),
        0x252B => Lines(up: Heavy, down: Heavy, left: Heavy),
        0x252C => Lines(down: Light, left: Light, right: Light),
        0x252D => Lines(left: Heavy, right: Light, down: Light),
        0x252E => Lines(right: Heavy, left: Light, down: Light),
        0x252F => Lines(down: Light, left: Heavy, right: Heavy),
        0x2530 => Lines(down: Heavy, left: Light, right: Light),
        0x2531 => Lines(right: Light, left: Heavy, down: Heavy),
        0x2532 => Lines(left: Light, right: Heavy, down: Heavy),
        0x2533 => Lines(down: Heavy, left: Heavy, right: Heavy),
        0x2534 => Lines(up: Light, left: Light, right: Light),
        0x2535 => Lines(left: Heavy, right: Light, up: Light),
        0x2536 => Lines(right: Heavy, left: Light, up: Light),
        0x2537 => Lines(up: Light, left: Heavy, right: Heavy),
        0x2538 => Lines(up: Heavy, left: Light, right: Light),
        0x2539 => Lines(right: Light, left: Heavy, up: Heavy),
        0x253A => Lines(left: Light, right: Heavy, up: Heavy),
        0x253B => Lines(up: Heavy, left: Heavy, right: Heavy),
        0x253C => Lines(up: Light, down: Light, left: Light, right: Light),
        0x253D => Lines(left: Heavy, right: Light, up: Light, down: Light),
        0x253E => Lines(right: Heavy, left: Light, up: Light, down: Light),
        0x253F => Lines(up: Light, down: Light, left: Heavy, right: Heavy),
        0x2540 => Lines(up: Heavy, down: Light, left: Light, right: Light),
        0x2541 => Lines(down: Heavy, up: Light, left: Light, right: Light),
        0x2542 => Lines(up: Heavy, down: Heavy, left: Light, right: Light),
        0x2543 => Lines(left: Heavy, up: Heavy, right: Light, down: Light),
        0x2544 => Lines(right: Heavy, up: Heavy, left: Light, down: Light),
        0x2545 => Lines(left: Heavy, down: Heavy, right: Light, up: Light),
        0x2546 => Lines(right: Heavy, down: Heavy, left: Light, up: Light),
        0x2547 => Lines(down: Light, up: Heavy, left: Heavy, right: Heavy),
        0x2548 => Lines(up: Light, down: Heavy, left: Heavy, right: Heavy),
        0x2549 => Lines(right: Light, left: Heavy, up: Heavy, down: Heavy),
        0x254A => Lines(left: Light, right: Heavy, up: Heavy, down: Heavy),
        0x254B => Lines(up: Heavy, down: Heavy, left: Heavy, right: Heavy),
        0x2550 => Lines(left: Double, right: Double),
        0x2551 => Lines(up: Double, down: Double),
        0x2552 => Lines(down: Light, right: Double),
        0x2553 => Lines(down: Double, right: Light),
        0x2554 => Lines(down: Double, right: Double),
        0x2555 => Lines(down: Light, left: Double),
        0x2556 => Lines(down: Double, left: Light),
        0x2557 => Lines(down: Double, left: Double),
        0x2558 => Lines(up: Light, right: Double),
        0x2559 => Lines(up: Double, right: Light),
        0x255A => Lines(up: Double, right: Double),
        0x255B => Lines(up: Light, left: Double),
        0x255C => Lines(up: Double, left: Light),
        0x255D => Lines(up: Double, left: Double),
        0x255E => Lines(up: Light, down: Light, right: Double),
        0x255F => Lines(up: Double, down: Double, right: Light),
        0x2560 => Lines(up: Double, down: Double, right: Double),
        0x2561 => Lines(up: Light, down: Light, left: Double),
        0x2562 => Lines(up: Double, down: Double, left: Light),
        0x2563 => Lines(up: Double, down: Double, left: Double),
        0x2564 => Lines(down: Light, left: Double, right: Double),
        0x2565 => Lines(down: Double, left: Light, right: Light),
        0x2566 => Lines(down: Double, left: Double, right: Double),
        0x2567 => Lines(up: Light, left: Double, right: Double),
        0x2568 => Lines(up: Double, left: Light, right: Light),
        0x2569 => Lines(up: Double, left: Double, right: Double),
        0x256A => Lines(up: Light, down: Light, left: Double, right: Double),
        0x256B => Lines(up: Double, down: Double, left: Light, right: Light),
        0x256C => Lines(up: Double, down: Double, left: Double, right: Double),
        0x2574 => Lines(left: Light),
        0x2575 => Lines(up: Light),
        0x2576 => Lines(right: Light),
        0x2577 => Lines(down: Light),
        0x2578 => Lines(left: Heavy),
        0x2579 => Lines(up: Heavy),
        0x257A => Lines(right: Heavy),
        0x257B => Lines(down: Heavy),
        0x257C => Lines(left: Light, right: Heavy),
        0x257D => Lines(up: Light, down: Heavy),
        0x257E => Lines(left: Heavy, right: Light),
        0x257F => Lines(up: Heavy, down: Light),
        _ => 0,
    };

    /// <summary>Ghostty's <c>linesChar</c>: up to four line arms of any style meeting in the middle.</summary>
    public static void LinesChar<TSink>(ref SpritePainter<TSink> p, byte lines) where TSink : struct, IPathSink
    {
        int up = lines & 3, right = (lines >> 2) & 3, down = (lines >> 4) & 3, left = (lines >> 6) & 3;
        float lightPx = p.Light, heavyPx = p.Heavy, w = p.W, h = p.H;

        float hLightTop = p.HalfSat(h, lightPx);
        float hLightBottom = hLightTop + lightPx;
        float hHeavyTop = p.HalfSat(h, heavyPx);
        float hHeavyBottom = hHeavyTop + heavyPx;
        float hDoubleTop = SpritePainter<TSink>.Sat(hLightTop, lightPx);
        float hDoubleBottom = hLightBottom + lightPx;

        float vLightLeft = p.HalfSat(w, lightPx);
        float vLightRight = vLightLeft + lightPx;
        float vHeavyLeft = p.HalfSat(w, heavyPx);
        float vHeavyRight = vHeavyLeft + heavyPx;
        float vDoubleLeft = SpritePainter<TSink>.Sat(vLightLeft, lightPx);
        float vDoubleRight = vLightRight + lightPx;

        float upBottom = left == Heavy || right == Heavy ? hHeavyBottom
            : left != right || down == up ? (left == Double || right == Double ? hDoubleBottom : hLightBottom)
            : left == None && right == None ? hLightBottom
            : hLightTop;

        float downTop = left == Heavy || right == Heavy ? hHeavyTop
            : left != right || up == down ? (left == Double || right == Double ? hDoubleTop : hLightTop)
            : left == None && right == None ? hLightTop
            : hLightBottom;

        float leftRight = up == Heavy || down == Heavy ? vHeavyRight
            : up != down || left == right ? (up == Double || down == Double ? vDoubleRight : vLightRight)
            : up == None && down == None ? vLightRight
            : vLightLeft;

        float rightLeft = up == Heavy || down == Heavy ? vHeavyLeft
            : up != down || right == left ? (up == Double || down == Double ? vDoubleLeft : vLightLeft)
            : up == None && down == None ? vLightLeft
            : vLightRight;

        // A straight-through light or heavy line is drawn as one box (the union of Ghostty's two arms),
        // so continuous outlines have no overlapping edges along it.
        if (left == right && (left == Light || left == Heavy))
        {
            float top = left == Light ? hLightTop : hHeavyTop, bottom = left == Light ? hLightBottom : hHeavyBottom;
            if (rightLeft <= leftRight)
            {
                p.Box(0, top, w, bottom);
                left = right = None;
            }
        }

        if (up == down && (up == Light || up == Heavy))
        {
            float l = up == Light ? vLightLeft : vHeavyLeft, r = up == Light ? vLightRight : vHeavyRight;
            if (downTop <= upBottom)
            {
                p.Box(l, 0, r, h);
                up = down = None;
            }
        }

        switch (up)
        {
            case Light: p.Box(vLightLeft, 0, vLightRight, upBottom); break;
            case Heavy: p.Box(vHeavyLeft, 0, vHeavyRight, upBottom); break;
            case Double:
            {
                float leftBottom = left == Double ? hLightTop : upBottom;
                float rightBottom = right == Double ? hLightTop : upBottom;
                p.Box(vDoubleLeft, 0, vLightLeft, leftBottom);
                p.Box(vLightRight, 0, vDoubleRight, rightBottom);
                break;
            }
        }

        switch (right)
        {
            case Light: p.Box(rightLeft, hLightTop, w, hLightBottom); break;
            case Heavy: p.Box(rightLeft, hHeavyTop, w, hHeavyBottom); break;
            case Double:
            {
                float topLeft = up == Double ? vLightRight : rightLeft;
                float bottomLeft = down == Double ? vLightRight : rightLeft;
                p.Box(topLeft, hDoubleTop, w, hLightTop);
                p.Box(bottomLeft, hLightBottom, w, hDoubleBottom);
                break;
            }
        }

        switch (down)
        {
            case Light: p.Box(vLightLeft, downTop, vLightRight, h); break;
            case Heavy: p.Box(vHeavyLeft, downTop, vHeavyRight, h); break;
            case Double:
            {
                float leftTop = left == Double ? hLightBottom : downTop;
                float rightTop = right == Double ? hLightBottom : downTop;
                p.Box(vDoubleLeft, leftTop, vLightLeft, h);
                p.Box(vLightRight, rightTop, vDoubleRight, h);
                break;
            }
        }

        switch (left)
        {
            case Light: p.Box(0, hLightTop, leftRight, hLightBottom); break;
            case Heavy: p.Box(0, hHeavyTop, leftRight, hHeavyBottom); break;
            case Double:
            {
                float topRight = up == Double ? vLightLeft : leftRight;
                float bottomRight = down == Double ? vLightLeft : leftRight;
                p.Box(0, hDoubleTop, topRight, hLightTop);
                p.Box(0, hLightBottom, bottomRight, hDoubleBottom);
                break;
            }
        }
    }

    /// <summary>Centered horizontal line across the cell (common.zig <c>hlineMiddle</c>).</summary>
    public static void HLineMiddle<TSink>(ref SpritePainter<TSink> p, float thickness) where TSink : struct, IPathSink
    {
        float y = p.HalfSat(p.H, thickness);
        p.Box(0, y, p.W, y + thickness);
    }

    /// <summary>Centered vertical line down the cell (common.zig <c>vlineMiddle</c>).</summary>
    public static void VLineMiddle<TSink>(ref SpritePainter<TSink> p, float thickness) where TSink : struct, IPathSink
    {
        float x = p.HalfSat(p.W, thickness);
        p.Box(x, 0, x + thickness, p.H);
    }

    // The diagonals overshoot the corners a little (keeping the slope) so that they join across the
    // corners of neighbouring cells, like Ghostty; their ink therefore leaves the cell slightly.
    public static void LightDiagonalUpperRightToLowerLeft<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float w = p.W, h = p.H;
        float sx = MathF.Min(1f, w / h), sy = MathF.Min(1f, h / w);
        p.StrokeLine(w + 0.5f * sx, -0.5f * sy, -0.5f * sx, h + 0.5f * sy, p.Light);
    }

    public static void LightDiagonalUpperLeftToLowerRight<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float w = p.W, h = p.H;
        float sx = MathF.Min(1f, w / h), sy = MathF.Min(1f, h / w);
        p.StrokeLine(-0.5f * sx, -0.5f * sy, w + 0.5f * sx, h + 0.5f * sy, p.Light);
    }

    public static void LightDiagonalCross<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        LightDiagonalUpperRightToLowerLeft(ref p);
        LightDiagonalUpperLeftToLowerRight(ref p);
    }

    /// <summary>
    /// Rounded corner (╭╮╯╰): a light stroke from the edge midpoints into a curve, centred on the light
    /// line positions so it joins straight box lines exactly. <paramref name="corner"/> names the
    /// corner of the curve's virtual circle (Ghostty's naming).
    /// </summary>
    public static void Arc<TSink>(ref SpritePainter<TSink> p, Corner corner) where TSink : struct, IPathSink
    {
        float thick = p.Light, w = p.W, h = p.H;
        float cx = p.HalfSat(w, thick) + thick / 2f;
        float cy = p.HalfSat(h, thick) + thick / 2f;
        float r = MathF.Min(w, h) / 2f;
        const float s = 0.25f;

        // Ghostty's path runs edge → curve start → curve → edge. When the curve already reaches past
        // the edge (an even cell with an odd line: half a pixel), its straight end would double back;
        // it is left out, so the curve's end overhangs the cell by that half pixel, as in Ghostty.
        bool top = corner is Corner.TL or Corner.TR, left = corner is Corner.TL or Corner.BL;
        float sy = top ? -1f : 1f, sx = left ? -1f : 1f;
        float edgeY = top ? 0f : h, edgeX = left ? 0f : w;
        float curveY = cy + sy * r, curveX = cx + sx * r;
        if ((edgeY - curveY) * sy > 0f)
        {
            p.PathBegin(cx, edgeY);
            p.PathL(cx, curveY);
        }
        else
        {
            p.PathBegin(cx, curveY);
        }

        p.PathC(cx, cy + sy * s * r, cx + sx * s * r, cy, curveX, cy);
        if ((edgeX - curveX) * sx > 0f) p.PathL(edgeX, cy);

        p.Stroke(thick);
    }

    /// <summary>
    /// Horizontal dashes that tile seamlessly: half gaps at both ends, leftover pixels go into the
    /// dashes, gaps never take more than half the width.
    /// </summary>
    private static void DashHorizontal<TSink>(ref SpritePainter<TSink> p, int count, float thick, float desiredGap)
        where TSink : struct, IPathSink
    {
        float w = p.W;
        int gapCount = count;
        if (w < count + gapCount)
        {
            HLineMiddle(ref p, p.Light);
            return;
        }

        float gap = MathF.Min(desiredGap, p.Div(w, 2 * count));
        float totalDash = w - gapCount * gap;
        float dash = p.Div(totalDash, count);
        float extra = p.Snap ? totalDash - dash * count : 0f;
        float y = p.HalfSat(p.H, thick);
        float x = p.Div(gap, 2);
        for (int i = 0; i < count; i++)
        {
            float x1 = x + dash;
            if (extra > 0f)
            {
                extra -= 1f;
                x1 += 1f;
            }

            p.Box(x, y, x1, y + thick);
            x = x1 + gap;
        }
    }

    /// <summary>Vertical dashes: one full gap at the bottom instead of two half gaps.</summary>
    private static void DashVertical<TSink>(ref SpritePainter<TSink> p, int count, float thick, float desiredGap)
        where TSink : struct, IPathSink
    {
        float h = p.H;
        int gapCount = count;
        if (h < count + gapCount)
        {
            VLineMiddle(ref p, p.Light);
            return;
        }

        float gap = MathF.Min(desiredGap, p.Div(h, 2 * count));
        float totalDash = h - gapCount * gap;
        float dash = p.Div(totalDash, count);
        float extra = p.Snap ? totalDash - dash * count : 0f;
        float x = p.HalfSat(p.W, thick);
        float y = 0f;
        for (int i = 0; i < count; i++)
        {
            float y1 = y + dash;
            if (extra > 0f)
            {
                extra -= 1f;
                y1 += 1f;
            }

            p.Box(x, y, x + thick, y1);
            y = y1 + gap;
        }
    }
}
