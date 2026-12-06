// Ported from Ghostty (MIT), src/font/sprite/draw/symbols_for_legacy_computing_supplement.zig
// (octant table from src/font/sprite/draw/octants.txt).
// Symbols for Legacy Computing Supplement | U+1CC00...U+1CEBF (the subset Ghostty draws)

namespace TerminalKit.Text.Sprites;

/// <summary>Symbols for Legacy Computing Supplement: octants, separated blocks, circle pieces, sixteenths.</summary>
internal static class LegacyComputingSupplement
{
    private const float Kappa = (1.41421356f - 1f) * 4f / 3f;

    /// <summary>Cells filled by each octant U+1CD00..U+1CDE5: bit k is cell k+1 (1 2 / 3 4 / 5 6 / 7 8).</summary>
    private static readonly byte[] s_octants =
    [
        0x04, 0x06, 0x07, 0x08, 0x09, 0x0B, 0x0C, 0x0D, 0x0E, 0x10, 0x11, 0x12, 0x13, 0x15, 0x16, 0x17,
        0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x1D, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27,
        0x29, 0x2A, 0x2B, 0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38,
        0x39, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E, 0x41, 0x42, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49, 0x4A,
        0x4B, 0x4C, 0x4D, 0x4E, 0x4F, 0x51, 0x52, 0x53, 0x54, 0x56, 0x57, 0x58, 0x59, 0x5B, 0x5C, 0x5D,
        0x5E, 0x60, 0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6B, 0x6C, 0x6D, 0x6E,
        0x6F, 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B, 0x7C, 0x7D, 0x7E,
        0x7F, 0x81, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89, 0x8A, 0x8B, 0x8C, 0x8D, 0x8E, 0x8F,
        0x90, 0x91, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0x9B, 0x9C, 0x9D, 0x9E, 0x9F,
        0xA1, 0xA2, 0xA3, 0xA4, 0xA6, 0xA7, 0xA8, 0xA9, 0xAB, 0xAC, 0xAD, 0xAE, 0xB0, 0xB1, 0xB2, 0xB3,
        0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xC1, 0xC2, 0xC3, 0xC4,
        0xC5, 0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xCB, 0xCC, 0xCD, 0xCE, 0xCF, 0xD0, 0xD1, 0xD2, 0xD3, 0xD4,
        0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0xDB, 0xDC, 0xDD, 0xDE, 0xDF, 0xE0, 0xE1, 0xE2, 0xE3, 0xE4,
        0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xEB, 0xEC, 0xED, 0xEE, 0xEF, 0xF1, 0xF2, 0xF3, 0xF4, 0xF6,
        0xF7, 0xF8, 0xF9, 0xFB, 0xFD, 0xFE,
    ];

    /// <summary>Sixteenth blocks U+1CE90..U+1CEAF as quarter indices 0xX0X1Y0Y1.</summary>
    private static readonly ushort[] s_sixteenths =
    [
        0x0101, 0x1201, 0x2301, 0x3401, 0x0112, 0x1212, 0x2312, 0x3412,
        0x0123, 0x1223, 0x2323, 0x3423, 0x0134, 0x1234, 0x2334, 0x3434,
        0x2434, 0x1434, 0x0334, 0x0234, 0x0124, 0x0114, 0x0103, 0x0102,
        0x0201, 0x0301, 0x1401, 0x2401, 0x3402, 0x3403, 0x3414, 0x3424,
    ];

    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        if (cp >= 0x1CD00 && cp <= 0x1CDE5)
        {
            Octant(ref p, s_octants[cp - 0x1CD00]);
            return;
        }

        if (cp >= 0x1CE90 && cp <= 0x1CEAF)
        {
            int q = s_sixteenths[cp - 0x1CE90];
            BlockElements.Fill(ref p, ((q >> 12) & 0xF) / 4.0, ((q >> 8) & 0xF) / 4.0, ((q >> 4) & 0xF) / 4.0, (q & 0xF) / 4.0);
            return;
        }

        if (cp >= 0x1CC21 && cp <= 0x1CC2F)
        {
            SeparatedQuadrants(ref p, cp - 0x1CC20);
            return;
        }

        if (cp >= 0x1CE51 && cp <= 0x1CE8F)
        {
            SeparatedSextants(ref p, cp - 0x1CE50);
            return;
        }

        float w = p.W, h = p.H, t = p.Light;
        const BoxDrawing.Corner TL = BoxDrawing.Corner.TL, TR = BoxDrawing.Corner.TR,
            BL = BoxDrawing.Corner.BL, BR = BoxDrawing.Corner.BR;
        switch (cp)
        {
            // Twelfth and quarter circle pieces: ellipse arcs spanning 2×2 (or 1×1) cells.
            case 0x1CC30: CirclePiece(ref p, 0, 0, 2, 2, TL); return;
            case 0x1CC31: CirclePiece(ref p, 1, 0, 2, 2, TL); return;
            case 0x1CC32: CirclePiece(ref p, 2, 0, 2, 2, TR); return;
            case 0x1CC33: CirclePiece(ref p, 3, 0, 2, 2, TR); return;
            case 0x1CC34: CirclePiece(ref p, 0, 1, 2, 2, TL); return;
            case 0x1CC35: CirclePiece(ref p, 0, 0, 1, 1, TL); return;
            case 0x1CC36: CirclePiece(ref p, 1, 0, 1, 1, TR); return;
            case 0x1CC37: CirclePiece(ref p, 3, 1, 2, 2, TR); return;
            case 0x1CC38: CirclePiece(ref p, 0, 2, 2, 2, BL); return;
            case 0x1CC39: CirclePiece(ref p, 0, 1, 1, 1, BL); return;
            case 0x1CC3A: CirclePiece(ref p, 1, 1, 1, 1, BR); return;
            case 0x1CC3B: CirclePiece(ref p, 3, 2, 2, 2, BR); return;
            case 0x1CC3C: CirclePiece(ref p, 0, 3, 2, 2, BL); return;
            case 0x1CC3D: CirclePiece(ref p, 1, 3, 2, 2, BL); return;
            case 0x1CC3E: CirclePiece(ref p, 2, 3, 2, 2, BR); return;
            case 0x1CC3F: CirclePiece(ref p, 3, 3, 2, 2, BR); return;

            case 0x1CC1B:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(left: BoxDrawing.Light, right: BoxDrawing.Light));
                p.Box(w - t, 0, w, p.Div(h, 2));
                return;
            case 0x1CC1C:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(left: BoxDrawing.Light, right: BoxDrawing.Light));
                p.Box(w - t, p.Div(h, 2), w, h);
                return;
            case 0x1CC1D:
                p.Box(0, 0, w, t);
                p.Box(0, 0, t, p.Div(h, 2));
                return;
            case 0x1CC1E:
                p.Box(0, h - t, w, h);
                p.Box(0, p.Div(h, 2), t, h);
                return;

            case 0x1CE00:
                LegacyComputing.Circle(ref p, 0, 1, false);
                LegacyComputing.Circle(ref p, 2, 1, false);
                return;
            case 0x1CE01:
                LegacyComputing.Circle(ref p, 1, 0, false);
                LegacyComputing.Circle(ref p, 1, 2, false);
                return;
            case 0x1CE0B:
                CirclePiece(ref p, 0, 0, 1, 0.5f, TL);
                CirclePiece(ref p, 0, 0, 1, 0.5f, BL);
                return;
            case 0x1CE0C:
                CirclePiece(ref p, 1, 0, 1, 0.5f, TR);
                CirclePiece(ref p, 1, 0, 1, 0.5f, BR);
                return;

            case 0x1CE16:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(up: BoxDrawing.Light, down: BoxDrawing.Light));
                p.Box(p.Div(w, 2), 0, w, t);
                return;
            case 0x1CE17:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(up: BoxDrawing.Light, down: BoxDrawing.Light));
                p.Box(p.Div(w, 2), h - t, w, h);
                return;
            case 0x1CE18:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(up: BoxDrawing.Light, down: BoxDrawing.Light));
                p.Box(0, 0, p.Div(w, 2), t);
                return;
            case 0x1CE19:
                BoxDrawing.LinesChar(ref p, BoxDrawing.Lines(up: BoxDrawing.Light, down: BoxDrawing.Light));
                p.Box(0, h - t, p.Div(w, 2), h);
                return;
        }
    }

    private static void Octant<TSink>(ref SpritePainter<TSink> p, int bits) where TSink : struct, IPathSink
    {
        for (int k = 0; k < 8; k++)
        {
            if ((bits & (1 << k)) == 0) continue;
            int col = k & 1, row = k >> 1;
            BlockElements.Fill(ref p, col * 0.5, (col + 1) * 0.5, row * 0.25, (row + 1) * 0.25);
        }
    }

    private static float Gap<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink =>
        MathF.Max(1f, p.Div(p.W, 12));

    private static float Odd<TSink>(ref SpritePainter<TSink> p, float size, int n) where TSink : struct, IPathSink =>
        p.Snap ? size % n : 0f;

    /// <summary>Quadrants with gaps around them (bits: 1 tl, 2 tr, 4 bl, 8 br).</summary>
    private static void SeparatedQuadrants<TSink>(ref SpritePainter<TSink> p, int bits) where TSink : struct, IPathSink
    {
        float gap = Gap(ref p);
        float midX = gap * 2 + Odd(ref p, p.W, 2), midY = gap * 2 + Odd(ref p, p.H, 2);
        float w = (p.W - gap * 2 - midX) / 2f, h = (p.H - gap * 2 - midY) / 2f;
        float x1 = gap + w + midX, y1 = gap + h + midY;
        if ((bits & 1) != 0) p.Box(gap, gap, gap + w, gap + h);
        if ((bits & 2) != 0) p.Box(x1, gap, x1 + w, gap + h);
        if ((bits & 4) != 0) p.Box(gap, y1, gap + w, y1 + h);
        if ((bits & 8) != 0) p.Box(x1, y1, x1 + w, y1 + h);
    }

    /// <summary>Sextants with gaps around them (bits: 1 tl, 2 tr, 4 ml, 8 mr, 16 bl, 32 br).</summary>
    private static void SeparatedSextants<TSink>(ref SpritePainter<TSink> p, int bits) where TSink : struct, IPathSink
    {
        float gap = Gap(ref p);
        float midX = gap * 2 + Odd(ref p, p.W, 2);
        float midY = gap * 2 + p.Div(Odd(ref p, p.H, 3), 2);
        float w = (p.W - gap * 2 - midX) / 2f;
        float h = p.Div(p.H - gap * 2 - midY * 2, 3);
        // Leftover height goes into the middle row.
        float hm = p.H - gap * 2 - midY * 2 - h * 2;
        float x1 = gap + w + midX;
        float yMid = gap + h + midY, yBottom = yMid + hm + midY;
        if ((bits & 1) != 0) p.Box(gap, gap, gap + w, gap + h);
        if ((bits & 2) != 0) p.Box(x1, gap, x1 + w, gap + h);
        if ((bits & 4) != 0) p.Box(gap, yMid, gap + w, yMid + hm);
        if ((bits & 8) != 0) p.Box(x1, yMid, x1 + w, yMid + hm);
        if ((bits & 16) != 0) p.Box(gap, yBottom, gap + w, yBottom + h);
        if ((bits & 32) != 0) p.Box(x1, yBottom, x1 + w, yBottom + h);
    }

    /// <summary>
    /// One cell's share of an elliptical arc spanning <paramref name="cw"/>×<paramref name="ch"/> cells,
    /// this cell being at (<paramref name="cx"/>, <paramref name="cy"/>) of that block. A light stroke
    /// inset by half its width from the block edges, clipped to the cell.
    /// </summary>
    private static void CirclePiece<TSink>(ref SpritePainter<TSink> p, float cx, float cy, float cw, float ch, BoxDrawing.Corner corner)
        where TSink : struct, IPathSink
    {
        float wd = p.W * cw, hg = p.H * ch;
        float xp = p.W * cx, yp = p.H * cy;
        float kw = Kappa * wd, kh = Kappa * hg;
        float ht = p.Light * 0.5f;
        switch (corner)
        {
            case BoxDrawing.Corner.TL:
                p.PathBegin(wd - xp, ht - yp);
                p.PathC(wd - kw - xp, ht - yp, ht - xp, hg - kh - yp, ht - xp, hg - yp);
                break;
            case BoxDrawing.Corner.TR:
                p.PathBegin(wd - xp, ht - yp);
                p.PathC(wd + kw - xp, ht - yp, wd * 2 - ht - xp, hg - kh - yp, wd * 2 - ht - xp, hg - yp);
                break;
            case BoxDrawing.Corner.BL:
                p.PathBegin(ht - xp, hg - yp);
                p.PathC(ht - xp, hg + kh - yp, wd - kw - xp, hg * 2 - ht - yp, wd - xp, hg * 2 - ht - yp);
                break;
            default:
                p.PathBegin(wd * 2 - ht - xp, hg - yp);
                p.PathC(wd * 2 - ht - xp, hg + kh - yp, wd + kw - xp, hg * 2 - ht - yp, wd - xp, hg * 2 - ht - yp);
                break;
        }

        p.Stroke(p.Light, clipToCell: true);
    }
}
