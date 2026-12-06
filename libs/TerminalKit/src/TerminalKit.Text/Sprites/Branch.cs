// Ported from Ghostty (MIT), src/font/sprite/draw/branch.zig.
// Branch Drawing Characters | U+F5D0...U+F60D (git-graph glyphs, Kitty's private-use set)

namespace TerminalKit.Text.Sprites;

/// <summary>Branch drawing (U+F5D0–U+F60D): lines, rounded corners, fading lines and commit nodes.</summary>
internal static class Branch
{
    private const int Up = 1, Right = 2, Down = 4, Left = 8, Filled = 16;

    private enum Edge
    {
        Top,
        Left,
        Bottom,
        Right,
    }

    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float l = p.Light;
        switch (cp)
        {
            case 0xF5D0: BoxDrawing.HLineMiddle(ref p, l); return;
            case 0xF5D1: BoxDrawing.VLineMiddle(ref p, l); return;
            case 0xF5D2: FadingLine(ref p, Edge.Right); return;
            case 0xF5D3: FadingLine(ref p, Edge.Left); return;
            case 0xF5D4: FadingLine(ref p, Edge.Bottom); return;
            case 0xF5D5: FadingLine(ref p, Edge.Top); return;
            case 0xF5D6: Arc(ref p, BoxDrawing.Corner.BR); return;
            case 0xF5D7: Arc(ref p, BoxDrawing.Corner.BL); return;
            case 0xF5D8: Arc(ref p, BoxDrawing.Corner.TR); return;
            case 0xF5D9: Arc(ref p, BoxDrawing.Corner.TL); return;
            case 0xF5DA: BoxDrawing.VLineMiddle(ref p, l); Arc(ref p, BoxDrawing.Corner.TR); return;
            case 0xF5DB: BoxDrawing.VLineMiddle(ref p, l); Arc(ref p, BoxDrawing.Corner.BR); return;
            case 0xF5DC: Arc(ref p, BoxDrawing.Corner.TR); Arc(ref p, BoxDrawing.Corner.BR); return;
            case 0xF5DD: BoxDrawing.VLineMiddle(ref p, l); Arc(ref p, BoxDrawing.Corner.TL); return;
            case 0xF5DE: BoxDrawing.VLineMiddle(ref p, l); Arc(ref p, BoxDrawing.Corner.BL); return;
            case 0xF5DF: Arc(ref p, BoxDrawing.Corner.TL); Arc(ref p, BoxDrawing.Corner.BL); return;
            case 0xF5E0: Arc(ref p, BoxDrawing.Corner.BL); BoxDrawing.HLineMiddle(ref p, l); return;
            case 0xF5E1: Arc(ref p, BoxDrawing.Corner.BR); BoxDrawing.HLineMiddle(ref p, l); return;
            case 0xF5E2: Arc(ref p, BoxDrawing.Corner.BR); Arc(ref p, BoxDrawing.Corner.BL); return;
            case 0xF5E3: Arc(ref p, BoxDrawing.Corner.TL); BoxDrawing.HLineMiddle(ref p, l); return;
            case 0xF5E4: Arc(ref p, BoxDrawing.Corner.TR); BoxDrawing.HLineMiddle(ref p, l); return;
            case 0xF5E5: Arc(ref p, BoxDrawing.Corner.TR); Arc(ref p, BoxDrawing.Corner.TL); return;
            case 0xF5E6:
                BoxDrawing.VLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.TL);
                Arc(ref p, BoxDrawing.Corner.TR);
                return;
            case 0xF5E7:
                BoxDrawing.VLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.BL);
                Arc(ref p, BoxDrawing.Corner.BR);
                return;
            case 0xF5E8:
                BoxDrawing.HLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.BL);
                Arc(ref p, BoxDrawing.Corner.TL);
                return;
            case 0xF5E9:
                BoxDrawing.HLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.TR);
                Arc(ref p, BoxDrawing.Corner.BR);
                return;
            case 0xF5EA:
                BoxDrawing.VLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.TL);
                Arc(ref p, BoxDrawing.Corner.BR);
                return;
            case 0xF5EB:
                BoxDrawing.VLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.TR);
                Arc(ref p, BoxDrawing.Corner.BL);
                return;
            case 0xF5EC:
                BoxDrawing.HLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.TL);
                Arc(ref p, BoxDrawing.Corner.BR);
                return;
            case 0xF5ED:
                BoxDrawing.HLineMiddle(ref p, l);
                Arc(ref p, BoxDrawing.Corner.TR);
                Arc(ref p, BoxDrawing.Corner.BL);
                return;
        }

        if (cp >= 0xF5EE && cp <= 0xF60D) Node(ref p, NodeFor(cp));
    }

    private static void Arc<TSink>(ref SpritePainter<TSink> p, BoxDrawing.Corner corner) where TSink : struct, IPathSink =>
        BoxDrawing.Arc(ref p, corner);

    /// <summary>
    /// U+F5EE–U+F60D come in filled/hollow pairs over 16 connection sets (Ghostty's switch, tabulated).
    /// </summary>
    private static int NodeFor(int cp)
    {
        int i = cp - 0xF5EE;
        int connections = (i >> 1) switch
        {
            0 => 0,
            1 => Right,
            2 => Left,
            3 => Left | Right,
            4 => Down,
            5 => Up,
            6 => Up | Down,
            7 => Right | Down,
            8 => Left | Down,
            9 => Up | Right,
            10 => Up | Left,
            11 => Up | Down | Right,
            12 => Up | Down | Left,
            13 => Down | Left | Right,
            14 => Up | Left | Right,
            _ => Up | Down | Left | Right,
        };
        return (i & 1) == 0 ? connections | Filled : connections;
    }

    /// <summary>A commit node: a circle (filled or a ring) with optional lines to the edges.</summary>
    private static void Node<TSink>(ref SpritePainter<TSink> p, int node) where TSink : struct, IPathSink
    {
        float t = p.Light, w = p.W, h = p.H;
        float hTop = p.HalfSat(h, t), hBottom = hTop + t;
        float vLeft = p.HalfSat(w, t), vRight = vLeft + t;

        // Centred on the line positions so it lines up with box drawing.
        float cx = vLeft + t / 2f, cy = hTop + t / 2f;
        float r = MathF.Min(MathF.Min(cx, cy), MathF.Min(w - cx, h - cy));

        if ((node & Up) != 0) p.Box(vLeft, 0, vRight, Ceil(ref p, cy - r + t / 2f));
        if ((node & Right) != 0) p.Box(Floor(ref p, cx + r - t / 2f), hTop, w, hBottom);
        if ((node & Down) != 0) p.Box(vLeft, Floor(ref p, cy + r - t / 2f), vRight, h);
        if ((node & Left) != 0) p.Box(0, hTop, Ceil(ref p, cx - r + t / 2f), hBottom);

        if ((node & Filled) != 0)
        {
            p.Disc(cx, cy, r, r);
        }
        else
        {
            // z2d strokes the circle of radius r - t/2 with width t: a ring from r - t to r.
            p.Disc(cx, cy, r, r);
            p.Disc(cx, cy, r - t, r - t, hole: true);
        }
    }

    private static float Ceil<TSink>(ref SpritePainter<TSink> p, float v) where TSink : struct, IPathSink =>
        p.Snap ? MathF.Ceiling(v) : v;

    private static float Floor<TSink>(ref SpritePainter<TSink> p, float v) where TSink : struct, IPathSink =>
        p.Snap ? MathF.Floor(v) : v;

    /// <summary>
    /// A light line that fades out towards an edge. Ghostty writes a per-pixel alpha ramp; an outline
    /// cannot carry a gradient, so the line instead tapers linearly to a point. Snapped, each pixel row
    /// (column) of the line is its own wedge tapering to that row's centre, which gives exactly the
    /// linear coverage ramp per pixel; unsnapped (scalable) it is one wedge over the whole thickness.
    /// </summary>
    private static void FadingLine<TSink>(ref SpritePainter<TSink> p, Edge to) where TSink : struct, IPathSink
    {
        float t = p.Light, w = p.W, h = p.H;
        int strands = p.Snap ? Math.Max(1, (int)t) : 1;
        float s = t / strands;
        float hTop = p.HalfSat(h, t), vLeft = p.HalfSat(w, t);
        for (int i = 0; i < strands; i++)
        {
            float y0 = hTop + i * s, y1 = y0 + s, cy = y0 + s / 2f;
            float x0 = vLeft + i * s, x1 = x0 + s, cx = x0 + s / 2f;
            switch (to)
            {
                case Edge.Right: p.Triangle(0, y0, w, cy, 0, y1); break;
                case Edge.Left: p.Triangle(w, y0, w, y1, 0, cy); break;
                case Edge.Bottom: p.Triangle(x0, 0, x1, 0, cx, h); break;
                default: p.Triangle(x0, h, cx, 0, x1, h); break;
            }
        }
    }
}
