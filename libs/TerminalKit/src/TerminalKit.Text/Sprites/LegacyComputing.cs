// Ported from Ghostty (MIT), src/font/sprite/draw/symbols_for_legacy_computing.zig.
// Symbols for Legacy Computing | U+1FB00...U+1FBFF (the subset Ghostty draws)

namespace TerminalKit.Text.Sprites;

/// <summary>Symbols for Legacy Computing: sextants, smooth mosaics, eighth blocks, fills, diagonals, circles.</summary>
internal static class LegacyComputing
{
    // Smooth mosaic vertices, in contour order (Ghostty's SmoothMosaic packed struct).
    private const int TL = 1, UL = 2, LL = 4, BL = 8, BC = 16, BR = 32, LR = 64, UR = 128, TR = 256, TC = 512;

    /// <summary>Vertex flags of U+1FB3C..U+1FB67, parsed once from Ghostty's hand-written pictures.</summary>
    private static readonly ushort[] s_mosaics = BuildMosaics();

    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        if (cp <= 0x1FB3B)
        {
            Sextant(ref p, cp);
            return;
        }

        if (cp <= 0x1FB67)
        {
            SmoothMosaic(ref p, s_mosaics[cp - 0x1FB3C]);
            return;
        }

        float w = p.W, h = p.H;
        switch (cp)
        {
            case 0x1FB68: InvertedEdgeTriangle(ref p, 'l'); return;
            case 0x1FB69: InvertedEdgeTriangle(ref p, 't'); return;
            case 0x1FB6A: InvertedEdgeTriangle(ref p, 'r'); return;
            case 0x1FB6B: InvertedEdgeTriangle(ref p, 'b'); return;
            case 0x1FB6C: EdgeTriangle(ref p, 'l'); return;
            case 0x1FB6D: EdgeTriangle(ref p, 't'); return;
            case 0x1FB6E: EdgeTriangle(ref p, 'r'); return;
            case 0x1FB6F: EdgeTriangle(ref p, 'b'); return;
        }

        if (cp <= 0x1FB75)
        {
            int n = cp + 1 - 0x1FB70;
            BlockElements.Fill(ref p, n / 8.0, (n + 1) / 8.0, 0, 1);
            return;
        }

        if (cp <= 0x1FB7B)
        {
            HorizontalEighth(ref p, cp + 1 - 0x1FB76);
            return;
        }

        const BlockElements.HAlign Left = BlockElements.HAlign.Left, Right = BlockElements.HAlign.Right,
            Center = BlockElements.HAlign.Center;
        const BlockElements.VAlign Top = BlockElements.VAlign.Top, Bottom = BlockElements.VAlign.Bottom,
            Middle = BlockElements.VAlign.Middle;
        const double E1 = BlockElements.OneEighth, Q1 = BlockElements.OneQuarter, E3 = BlockElements.ThreeEighths,
            Half = BlockElements.Half, E5 = BlockElements.FiveEighths, Q3 = BlockElements.ThreeQuarters,
            E7 = BlockElements.SevenEighths;

        switch (cp)
        {
            case 0x1FB7C:
                BlockElements.Block(ref p, Left, Middle, E1, 1);
                BlockElements.Block(ref p, Center, Bottom, 1, E1);
                return;
            case 0x1FB7D:
                BlockElements.Block(ref p, Left, Middle, E1, 1);
                BlockElements.Block(ref p, Center, Top, 1, E1);
                return;
            case 0x1FB7E:
                BlockElements.Block(ref p, Right, Middle, E1, 1);
                BlockElements.Block(ref p, Center, Top, 1, E1);
                return;
            case 0x1FB7F:
                BlockElements.Block(ref p, Right, Middle, E1, 1);
                BlockElements.Block(ref p, Center, Bottom, 1, E1);
                return;
            case 0x1FB80:
                BlockElements.Block(ref p, Center, Top, 1, E1);
                BlockElements.Block(ref p, Center, Bottom, 1, E1);
                return;
            case 0x1FB81:
                // HORIZONTAL ONE EIGHTH BLOCK-1358
                HorizontalEighth(ref p, 0);
                HorizontalEighth(ref p, 2);
                HorizontalEighth(ref p, 4);
                HorizontalEighth(ref p, 7);
                return;
            case 0x1FB82: BlockElements.Block(ref p, Center, Top, 1, Q1); return;
            case 0x1FB83: BlockElements.Block(ref p, Center, Top, 1, E3); return;
            case 0x1FB84: BlockElements.Block(ref p, Center, Top, 1, E5); return;
            case 0x1FB85: BlockElements.Block(ref p, Center, Top, 1, Q3); return;
            case 0x1FB86: BlockElements.Block(ref p, Center, Top, 1, E7); return;
            case 0x1FB87: BlockElements.Block(ref p, Right, Middle, Q1, 1); return;
            case 0x1FB88: BlockElements.Block(ref p, Right, Middle, E3, 1); return;
            case 0x1FB89: BlockElements.Block(ref p, Right, Middle, E5, 1); return;
            case 0x1FB8A: BlockElements.Block(ref p, Right, Middle, Q3, 1); return;
            case 0x1FB8B: BlockElements.Block(ref p, Right, Middle, E7, 1); return;
            // Medium shade halves and fill (alpha via SpriteFont.LayerAlpha).
            case 0x1FB8C: BlockElements.Block(ref p, Left, Middle, Half, 1); return;
            case 0x1FB8D: BlockElements.Block(ref p, Right, Middle, Half, 1); return;
            case 0x1FB8E: BlockElements.Block(ref p, Center, Top, 1, Half); return;
            case 0x1FB8F: BlockElements.Block(ref p, Center, Bottom, 1, Half); return;
            case 0x1FB90: BlockElements.FullBlock(ref p); return;
            // Medium shade with a solid half: Ghostty paints the shade over the whole cell, then the
            // solid half over it. Layer 0 is the shaded remainder, layer 1 the solid half.
            case 0x1FB91:
            {
                float hh = p.FracMax(Half, h);
                p.Layer = 0;
                p.Box(0, hh, w, h);
                p.Layer = 1;
                BlockElements.Block(ref p, Center, Top, 1, Half);
                return;
            }

            case 0x1FB92:
            {
                float hh = p.FracMax(Half, h);
                p.Layer = 0;
                p.Box(0, 0, w, h - hh);
                p.Layer = 1;
                BlockElements.Block(ref p, Center, Bottom, 1, Half);
                return;
            }

            case 0x1FB94:
            {
                float hw = p.FracMax(Half, w);
                p.Layer = 0;
                p.Box(0, 0, w - hw, h);
                p.Layer = 1;
                BlockElements.Block(ref p, Right, Middle, Half, 1);
                return;
            }

            case 0x1FB95: Checkerboard(ref p, 0); return;
            case 0x1FB96: Checkerboard(ref p, 1); return;
            case 0x1FB97:
                p.Box(0, p.Div(h, 4), w, p.Div(2 * h, 4));
                p.Box(0, p.Div(3 * h, 4), w, h);
                return;
            case 0x1FB98: Hatch(ref p, false); return;
            case 0x1FB99: Hatch(ref p, true); return;
            case 0x1FB9A:
                EdgeTriangle(ref p, 't');
                EdgeTriangle(ref p, 'b');
                return;
            case 0x1FB9B:
                EdgeTriangle(ref p, 'l');
                EdgeTriangle(ref p, 'r');
                return;
            case 0x1FB9C: GeometricShapes.CornerTriangle(ref p, BoxDrawing.Corner.TL); return;
            case 0x1FB9D: GeometricShapes.CornerTriangle(ref p, BoxDrawing.Corner.TR); return;
            case 0x1FB9E: GeometricShapes.CornerTriangle(ref p, BoxDrawing.Corner.BR); return;
            case 0x1FB9F: GeometricShapes.CornerTriangle(ref p, BoxDrawing.Corner.BL); return;
            case 0x1FBA0: CornerDiagonalLines(ref p, 1); return;
            case 0x1FBA1: CornerDiagonalLines(ref p, 2); return;
            case 0x1FBA2: CornerDiagonalLines(ref p, 4); return;
            case 0x1FBA3: CornerDiagonalLines(ref p, 8); return;
            case 0x1FBA4: CornerDiagonalLines(ref p, 1 | 4); return;
            case 0x1FBA5: CornerDiagonalLines(ref p, 2 | 8); return;
            case 0x1FBA6: CornerDiagonalLines(ref p, 4 | 8); return;
            case 0x1FBA7: CornerDiagonalLines(ref p, 1 | 2); return;
            case 0x1FBA8: CornerDiagonalLines(ref p, 1 | 8); return;
            case 0x1FBA9: CornerDiagonalLines(ref p, 2 | 4); return;
            case 0x1FBAA: CornerDiagonalLines(ref p, 2 | 4 | 8); return;
            case 0x1FBAB: CornerDiagonalLines(ref p, 1 | 4 | 8); return;
            case 0x1FBAC: CornerDiagonalLines(ref p, 1 | 2 | 8); return;
            case 0x1FBAD: CornerDiagonalLines(ref p, 1 | 2 | 4); return;
            case 0x1FBAE: CornerDiagonalLines(ref p, 1 | 2 | 4 | 8); return;
            case 0x1FBAF:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(
                    up: BoxDrawing.Heavy, down: BoxDrawing.Heavy, left: BoxDrawing.Light, right: BoxDrawing.Light));
                return;
            case 0x1FBBD: InvertedDiagonalCross(ref p); return;
            case 0x1FBBE: InvertedCornerDiagonal(ref p); return;
            case 0x1FBBF: InvertedDiamond(ref p); return;
            case 0x1FBCE: BlockElements.Block(ref p, Left, Middle, BlockElements.TwoThirds, 1); return;
            case 0x1FBCF: BlockElements.Block(ref p, Left, Middle, BlockElements.OneThird, 1); return;
            // Cell diagonals. Points: 0 = start/left/top, 1 = centre/middle, 2 = end/right/bottom.
            case 0x1FBD0: CellDiagonal(ref p, 2, 1, 0, 2); return;
            case 0x1FBD1: CellDiagonal(ref p, 2, 0, 0, 1); return;
            case 0x1FBD2: CellDiagonal(ref p, 0, 0, 2, 1); return;
            case 0x1FBD3: CellDiagonal(ref p, 0, 1, 2, 2); return;
            case 0x1FBD4: CellDiagonal(ref p, 0, 0, 1, 2); return;
            case 0x1FBD5: CellDiagonal(ref p, 1, 0, 2, 2); return;
            case 0x1FBD6: CellDiagonal(ref p, 2, 0, 1, 2); return;
            case 0x1FBD7: CellDiagonal(ref p, 1, 0, 0, 2); return;
            case 0x1FBD8:
                CellDiagonal(ref p, 0, 0, 1, 1);
                CellDiagonal(ref p, 1, 1, 2, 0);
                return;
            case 0x1FBD9:
                CellDiagonal(ref p, 2, 0, 1, 1);
                CellDiagonal(ref p, 1, 1, 2, 2);
                return;
            case 0x1FBDA:
                CellDiagonal(ref p, 0, 2, 1, 1);
                CellDiagonal(ref p, 1, 1, 2, 2);
                return;
            case 0x1FBDB:
                CellDiagonal(ref p, 0, 0, 1, 1);
                CellDiagonal(ref p, 1, 1, 0, 2);
                return;
            case 0x1FBDC:
                CellDiagonal(ref p, 0, 0, 1, 2);
                CellDiagonal(ref p, 1, 2, 2, 0);
                return;
            case 0x1FBDD:
                CellDiagonal(ref p, 2, 0, 0, 1);
                CellDiagonal(ref p, 0, 1, 2, 2);
                return;
            case 0x1FBDE:
                CellDiagonal(ref p, 0, 2, 1, 0);
                CellDiagonal(ref p, 1, 0, 2, 2);
                return;
            case 0x1FBDF:
                CellDiagonal(ref p, 0, 0, 2, 1);
                CellDiagonal(ref p, 2, 1, 0, 2);
                return;
            // Circles centred on an edge or corner (positions as in CellDiagonal).
            case 0x1FBE0: Circle(ref p, 1, 0, false); return;
            case 0x1FBE1: Circle(ref p, 2, 1, false); return;
            case 0x1FBE2: Circle(ref p, 1, 2, false); return;
            case 0x1FBE3: Circle(ref p, 0, 1, false); return;
            case 0x1FBE4: BlockElements.Block(ref p, Center, Top, Half, Half); return;
            case 0x1FBE5: BlockElements.Block(ref p, Center, Bottom, Half, Half); return;
            case 0x1FBE6: BlockElements.Block(ref p, Left, Middle, Half, Half); return;
            case 0x1FBE7: BlockElements.Block(ref p, Right, Middle, Half, Half); return;
            case 0x1FBE8: Circle(ref p, 1, 0, true); return;
            case 0x1FBE9: Circle(ref p, 2, 1, true); return;
            case 0x1FBEA: Circle(ref p, 1, 2, true); return;
            case 0x1FBEB: Circle(ref p, 0, 1, true); return;
            case 0x1FBEC: Circle(ref p, 2, 0, true); return;
            case 0x1FBED: Circle(ref p, 0, 2, true); return;
            case 0x1FBEE: Circle(ref p, 2, 2, true); return;
            case 0x1FBEF: Circle(ref p, 0, 0, true); return;
        }
    }

    // ------------------------------------------------------------------ sextants and mosaics

    private static void Sextant<TSink>(ref SpritePainter<TSink> p, int cp) where TSink : struct, IPathSink
    {
        int idx = cp - 0x1FB00;
        // The sextants that equal half blocks are skipped by the encoding.
        int bits = idx + idx / 0x14 + 1;
        const double third = BlockElements.OneThird, twoThirds = BlockElements.TwoThirds, half = 0.5;
        if ((bits & 1) != 0) BlockElements.Fill(ref p, 0, half, 0, third);
        if ((bits & 2) != 0) BlockElements.Fill(ref p, half, 1, 0, third);
        if ((bits & 4) != 0) BlockElements.Fill(ref p, 0, half, third, twoThirds);
        if ((bits & 8) != 0) BlockElements.Fill(ref p, half, 1, third, twoThirds);
        if ((bits & 16) != 0) BlockElements.Fill(ref p, 0, half, twoThirds, 1);
        if ((bits & 32) != 0) BlockElements.Fill(ref p, half, 1, twoThirds, 1);
    }

    private static void SmoothMosaic<TSink>(ref SpritePainter<TSink> p, ushort m) where TSink : struct, IPathSink
    {
        // Ghostty uses unrounded thirds here (Fraction.float), snapping or not.
        float top = 0f, upper = p.H / 3f, lower = p.H * 2f / 3f, bottom = p.H;
        float left = 0f, center = p.W / 2f, right = p.W;
        bool started = false;
        Vertex(ref p, ref started, (m & TL) != 0, left, top);
        Vertex(ref p, ref started, (m & UL) != 0, left, upper);
        Vertex(ref p, ref started, (m & LL) != 0, left, lower);
        Vertex(ref p, ref started, (m & BL) != 0, left, bottom);
        Vertex(ref p, ref started, (m & BC) != 0, center, bottom);
        Vertex(ref p, ref started, (m & BR) != 0, right, bottom);
        Vertex(ref p, ref started, (m & LR) != 0, right, lower);
        Vertex(ref p, ref started, (m & UR) != 0, right, upper);
        Vertex(ref p, ref started, (m & TR) != 0, right, top);
        Vertex(ref p, ref started, (m & TC) != 0, center, top);
        if (started) p.End();
    }

    private static void Vertex<TSink>(ref SpritePainter<TSink> p, ref bool started, bool on, float x, float y)
        where TSink : struct, IPathSink
    {
        if (!on) return;
        if (!started)
        {
            p.Begin(x, y);
            started = true;
        }
        else
        {
            p.L(x, y);
        }
    }

    private static ushort[] BuildMosaics()
    {
        // Rows top to bottom of a 3×4 picture; only '#' matters (the slashes are Ghostty's hints).
        string[] pictures =
        [
            "...", "...", "#..", "##.", // 1FB3C
            "...", "...", @"#\.", "###", // 1FB3D
            "...", "#..", @"#\.", "##.", // 1FB3E
            "...", "#..", "##.", "###", // 1FB3F
            "#..", "#..", "##.", "##.", // 1FB40
            "/##", "###", "###", "###", // 1FB41
            "./#", "###", "###", "###", // 1FB42
            ".##", ".##", "###", "###", // 1FB43
            "..#", ".##", "###", "###", // 1FB44
            ".##", ".##", ".##", "###", // 1FB45
            "...", "./#", "###", "###", // 1FB46
            "...", "...", "..#", ".##", // 1FB47
            "...", "...", "./#", "###", // 1FB48
            "...", "..#", "./#", ".##", // 1FB49
            "...", "..#", ".##", "###", // 1FB4A
            "..#", "..#", ".##", ".##", // 1FB4B
            @"##\", "###", "###", "###", // 1FB4C
            @"#\.", "###", "###", "###", // 1FB4D
            "##.", "##.", "###", "###", // 1FB4E
            "#..", "##.", "###", "###", // 1FB4F
            "##.", "##.", "##.", "###", // 1FB50
            "...", @"#\.", "###", "###", // 1FB51
            "###", "###", "###", @"\##", // 1FB52
            "###", "###", "###", @".\#", // 1FB53
            "###", "###", ".##", ".##", // 1FB54
            "###", "###", ".##", "..#", // 1FB55
            "###", ".##", ".##", ".##", // 1FB56
            "##.", "#..", "...", "...", // 1FB57
            "###", "#/.", "...", "...", // 1FB58
            "##.", "#/.", "#..", "...", // 1FB59
            "###", "##.", "#..", "...", // 1FB5A
            "##.", "##.", "#..", "#..", // 1FB5B
            "###", "###", "#/.", "...", // 1FB5C
            "###", "###", "###", "##/", // 1FB5D
            "###", "###", "###", "#/.", // 1FB5E
            "###", "###", "##.", "##.", // 1FB5F
            "###", "###", "##.", "#..", // 1FB60
            "###", "##.", "##.", "##.", // 1FB61
            ".##", "..#", "...", "...", // 1FB62
            "###", @".\#", "...", "...", // 1FB63
            ".##", @".\#", "..#", "...", // 1FB64
            "###", ".##", "..#", "...", // 1FB65
            ".##", ".##", "..#", "..#", // 1FB66
            "###", "###", @".\#", "...", // 1FB67
        ];

        var result = new ushort[pictures.Length / 4];
        for (int i = 0; i < result.Length; i++)
        {
            string r0 = pictures[i * 4], r1 = pictures[i * 4 + 1], r2 = pictures[i * 4 + 2], r3 = pictures[i * 4 + 3];
            bool On(string row, int col) => row[col] == '#';
            int m = 0;
            if (On(r0, 0)) m |= TL;
            if (On(r1, 0) && (!On(r0, 0) || !On(r2, 0))) m |= UL;
            if (On(r2, 0) && (!On(r1, 0) || !On(r3, 0))) m |= LL;
            if (On(r3, 0)) m |= BL;
            if (On(r3, 1) && (!On(r3, 0) || !On(r3, 2))) m |= BC;
            if (On(r3, 2)) m |= BR;
            if (On(r2, 2) && (!On(r3, 2) || !On(r1, 2))) m |= LR;
            if (On(r1, 2) && (!On(r2, 2) || !On(r0, 2))) m |= UR;
            if (On(r0, 2)) m |= TR;
            if (On(r0, 1) && (!On(r0, 2) || !On(r0, 0))) m |= TC;
            result[i] = (ushort)m;
        }

        return result;
    }

    // ------------------------------------------------------------------ triangles, fills

    private static void HorizontalEighth<TSink>(ref SpritePainter<TSink> p, int n) where TSink : struct, IPathSink =>
        BlockElements.Fill(ref p, 0, 1, n / 8.0, (n + 1) / 8.0);

    private static void EdgeTriangleGeometry<TSink>(ref SpritePainter<TSink> p, out float cx, out float cy)
        where TSink : struct, IPathSink
    {
        cx = p.Rnd(p.W / 2f);
        cy = p.Rnd(p.H / 2f);
    }

    /// <summary>A triangle from an edge to the centre of the cell.</summary>
    private static void EdgeTriangle<TSink>(ref SpritePainter<TSink> p, char edge) where TSink : struct, IPathSink
    {
        EdgeTriangleGeometry(ref p, out float cx, out float cy);
        float w = p.W, h = p.H;
        switch (edge)
        {
            case 't': p.Triangle(cx, cy, w, 0, 0, 0); break;
            case 'l': p.Triangle(cx, cy, 0, 0, 0, h); break;
            case 'b': p.Triangle(cx, cy, 0, h, w, h); break;
            default: p.Triangle(cx, cy, w, h, w, 0); break;
        }
    }

    /// <summary>The cell minus <see cref="EdgeTriangle"/> (Ghostty inverts the canvas).</summary>
    private static void InvertedEdgeTriangle<TSink>(ref SpritePainter<TSink> p, char edge) where TSink : struct, IPathSink
    {
        EdgeTriangleGeometry(ref p, out float cx, out float cy);
        float w = p.W, h = p.H;
        p.Begin(0, 0);
        if (edge == 't') p.L(cx, cy);
        p.L(w, 0);
        if (edge == 'r') p.L(cx, cy);
        p.L(w, h);
        if (edge == 'b') p.L(cx, cy);
        p.L(0, h);
        if (edge == 'l') p.L(cx, cy);
        p.End();
    }

    private static void Checkerboard<TSink>(ref SpritePainter<TSink> p, int parity) where TSink : struct, IPathSink
    {
        const int xSize = 4;
        int ySize = (int)MathF.Round(4f * (p.H / p.W), MidpointRounding.AwayFromZero);
        for (int x = 0; x < xSize; x++)
        {
            float x0 = p.Div(p.W * x, xSize), x1 = p.Div(p.W * (x + 1), xSize);
            for (int y = 0; y < ySize; y++)
            {
                float y0 = p.Div(p.H * y, ySize), y1 = p.Div(p.H * (y + 1), ySize);
                if ((x + y) % 2 == parity) p.Box(x0, y0, x1, y1);
            }
        }
    }

    /// <summary>🮘 🮙: diagonal hatching, clipped to the cell.</summary>
    private static void Hatch<TSink>(ref SpritePainter<TSink> p, bool upperRightToLowerLeft) where TSink : struct, IPathSink
    {
        float t = p.Light, w = p.W, h = p.H;
        int lineCount = Math.Max(1, (int)(w / (2f * t)));
        float stride = p.Rnd(w / lineCount);
        for (int i = -lineCount; i <= lineCount; i++)
        {
            float a = i * stride, b = w + a;
            if (upperRightToLowerLeft) p.StrokeLine(b, 0, a, h, t, clipToCell: true);
            else p.StrokeLine(a, 0, b, h, t, clipToCell: true);
        }
    }

    // ------------------------------------------------------------------ diagonals

    private static float Pos(float size, int which) => which switch
    {
        0 => 0f,
        1 => size / 2f,
        _ => size,
    };

    /// <summary>A light line between two of the 3×3 anchor points of the cell (not clipped, like Ghostty).</summary>
    private static void CellDiagonal<TSink>(ref SpritePainter<TSink> p, int x0, int y0, int x1, int y1)
        where TSink : struct, IPathSink =>
        p.StrokeLine(Pos(p.W, x0), Pos(p.H, y0), Pos(p.W, x1), Pos(p.H, y1), p.Light);

    private static void CornerLine<TSink>(ref SpritePainter<TSink> p, int corner, out V2 a, out V2 b) where TSink : struct, IPathSink
    {
        float cx = p.Snap ? MathF.Ceiling(p.W / 2f) : p.W / 2f;
        float cy = p.Snap ? MathF.Ceiling(p.H / 2f) : p.H / 2f;
        switch (corner)
        {
            case 1:
                a = new V2(cx, 0);
                b = new V2(0, cy);
                break;
            case 2:
                a = new V2(cx, 0);
                b = new V2(p.W, cy);
                break;
            case 4:
                a = new V2(cx, p.H);
                b = new V2(0, cy);
                break;
            default:
                a = new V2(cx, p.H);
                b = new V2(p.W, cy);
                break;
        }
    }

    /// <summary>Lines joining the edge midpoints around the given corners (1 tl, 2 tr, 4 bl, 8 br).</summary>
    private static void CornerDiagonalLines<TSink>(ref SpritePainter<TSink> p, int corners) where TSink : struct, IPathSink
    {
        for (int c = 1; c <= 8; c <<= 1)
        {
            if ((corners & c) == 0) continue;
            CornerLine(ref p, c, out V2 a, out V2 b);
            p.StrokeLine(a.X, a.Y, b.X, b.Y, p.Light);
        }
    }

    /// <summary>
    /// Clips the current contour to the side of the line a→b at distance ≥ t/2 (sign +1: the side its
    /// normal points to; −1: the other side).
    /// </summary>
    private static void ClipOutside<TSink>(ref SpritePainter<TSink> p, V2 a, V2 b, float sign, float halfT)
        where TSink : struct, IPathSink
    {
        V2 n = V2.Normal(b - a) * sign;
        p.ClipHalfPlane(n.X, n.Y, -V2.Dot(n, a) - halfT);
    }

    private static void BeginCell<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        p.Begin(0, 0);
        p.L(p.W, 0);
        p.L(p.W, p.H);
        p.L(0, p.H);
    }

    /// <summary>🮽: the cell minus ╳ (the four wedges between the two strokes).</summary>
    private static void InvertedDiagonalCross<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float w = p.W, h = p.H, ht = p.Light / 2f;
        float sx = MathF.Min(1f, w / h), sy = MathF.Min(1f, h / w);
        V2 a1 = new(w + 0.5f * sx, -0.5f * sy), b1 = new(-0.5f * sx, h + 0.5f * sy);
        V2 a2 = new(-0.5f * sx, -0.5f * sy), b2 = new(w + 0.5f * sx, h + 0.5f * sy);
        for (int s = 0; s < 4; s++)
        {
            BeginCell(ref p);
            ClipOutside(ref p, a1, b1, (s & 1) == 0 ? 1f : -1f, ht);
            ClipOutside(ref p, a2, b2, (s & 2) == 0 ? 1f : -1f, ht);
            p.End();
        }
    }

    /// <summary>🮾: the cell minus the lower-right corner diagonal (both sides, and the bits past its butt caps).</summary>
    private static void InvertedCornerDiagonal<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float ht = p.Light / 2f;
        CornerLine(ref p, 8, out V2 a, out V2 b);
        V2 u = b - a;
        u = u * (1f / u.Length);

        BeginCell(ref p);
        ClipOutside(ref p, a, b, 1f, ht);
        p.End();

        BeginCell(ref p);
        ClipOutside(ref p, a, b, -1f, ht);
        p.End();

        // Inside the stroke's band but beyond its caps.
        for (int end = 0; end < 2; end++)
        {
            BeginCell(ref p);
            ClipOutside(ref p, a, b, 1f, -ht);
            ClipOutside(ref p, a, b, -1f, -ht);
            if (end == 0) p.ClipHalfPlane(-u.X, -u.Y, V2.Dot(u, a));
            else p.ClipHalfPlane(u.X, u.Y, -V2.Dot(u, b));
            p.End();
        }
    }

    /// <summary>🮿: the cell minus the diamond of corner diagonals (its inside and the four corners).</summary>
    private static void InvertedDiamond<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        float ht = p.Light / 2f;
        V2 center = new(p.W / 2f, p.H / 2f);

        BeginCell(ref p);
        for (int c = 1; c <= 8; c <<= 1)
        {
            CornerLine(ref p, c, out V2 a, out V2 b);
            float side = V2.Dot(V2.Normal(b - a), center - a) >= 0f ? 1f : -1f;
            ClipOutside(ref p, a, b, side, ht);
        }

        p.End();

        for (int c = 1; c <= 8; c <<= 1)
        {
            CornerLine(ref p, c, out V2 a, out V2 b);
            float side = V2.Dot(V2.Normal(b - a), center - a) >= 0f ? -1f : 1f;
            BeginCell(ref p);
            ClipOutside(ref p, a, b, side, ht);
            p.End();
        }
    }

    // ------------------------------------------------------------------ circles

    /// <summary>
    /// A circle of diameter min(w, h) centred on one of the 3×3 anchor points, filled or as a light
    /// ring (z2d strokes radius r − t/2 with width t), clipped to the cell.
    /// </summary>
    internal static void Circle<TSink>(ref SpritePainter<TSink> p, int px, int py, bool filled) where TSink : struct, IPathSink
    {
        float x = Pos(p.W, px), y = Pos(p.H, py);
        float r = 0.5f * MathF.Min(p.W, p.H);
        ClippedDisc(ref p, x, y, r, hole: false);
        if (!filled) ClippedDisc(ref p, x, y, r - p.Light, hole: true);
    }

    private static void ClippedDisc<TSink>(ref SpritePainter<TSink> p, float cx, float cy, float r, bool hole) where TSink : struct, IPathSink
    {
        if (r <= 0f) return;
        p.Begin(cx + r, cy);
        p.ArcTo(cx, cy, r, r, 0f, 2f * MathF.PI);
        p.EndClipped(hole);
    }
}
