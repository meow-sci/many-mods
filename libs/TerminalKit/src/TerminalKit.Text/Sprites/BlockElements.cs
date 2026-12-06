// Ported from Ghostty (MIT), src/font/sprite/draw/block.zig.
// Block Elements | U+2580...U+259F

namespace TerminalKit.Text.Sprites;

/// <summary>Block Elements (U+2580–U+259F) and the block/fill helpers other sets reuse.</summary>
internal static class BlockElements
{
    internal const double OneEighth = 0.125, OneQuarter = 0.25, OneThird = 1.0 / 3.0, ThreeEighths = 0.375,
        Half = 0.5, FiveEighths = 0.625, TwoThirds = 2.0 / 3.0, ThreeQuarters = 0.75, SevenEighths = 0.875;

    internal enum HAlign
    {
        Left,
        Right,
        Center,
    }

    internal enum VAlign
    {
        Top,
        Bottom,
        Middle,
    }

    public static void Draw<TSink>(int cp, ref SpritePainter<TSink> p) where TSink : struct, IPathSink
    {
        switch (cp)
        {
            case 0x2580: Block(ref p, HAlign.Center, VAlign.Top, 1, Half); break;
            case 0x2581: Block(ref p, HAlign.Center, VAlign.Bottom, 1, OneEighth); break;
            case 0x2582: Block(ref p, HAlign.Center, VAlign.Bottom, 1, OneQuarter); break;
            case 0x2583: Block(ref p, HAlign.Center, VAlign.Bottom, 1, ThreeEighths); break;
            case 0x2584: Block(ref p, HAlign.Center, VAlign.Bottom, 1, Half); break;
            case 0x2585: Block(ref p, HAlign.Center, VAlign.Bottom, 1, FiveEighths); break;
            case 0x2586: Block(ref p, HAlign.Center, VAlign.Bottom, 1, ThreeQuarters); break;
            case 0x2587: Block(ref p, HAlign.Center, VAlign.Bottom, 1, SevenEighths); break;
            case 0x2588: FullBlock(ref p); break;
            case 0x2589: Block(ref p, HAlign.Left, VAlign.Middle, SevenEighths, 1); break;
            case 0x258A: Block(ref p, HAlign.Left, VAlign.Middle, ThreeQuarters, 1); break;
            case 0x258B: Block(ref p, HAlign.Left, VAlign.Middle, FiveEighths, 1); break;
            case 0x258C: Block(ref p, HAlign.Left, VAlign.Middle, Half, 1); break;
            case 0x258D: Block(ref p, HAlign.Left, VAlign.Middle, ThreeEighths, 1); break;
            case 0x258E: Block(ref p, HAlign.Left, VAlign.Middle, OneQuarter, 1); break;
            case 0x258F: Block(ref p, HAlign.Left, VAlign.Middle, OneEighth, 1); break;
            case 0x2590: Block(ref p, HAlign.Right, VAlign.Middle, Half, 1); break;
            // ░ ▒ ▓: Ghostty fills the whole cell with alpha 0x40 / 0x80 / 0xC0; the alpha is the
            // glyph's layer alpha here (SpriteFont.LayerAlpha), the geometry is the full cell.
            case 0x2591:
            case 0x2592:
            case 0x2593: FullBlock(ref p); break;
            case 0x2594: Block(ref p, HAlign.Center, VAlign.Top, 1, OneEighth); break;
            case 0x2595: Block(ref p, HAlign.Right, VAlign.Middle, OneEighth, 1); break;
            case 0x2596: Quadrant(ref p, bl: true); break;
            case 0x2597: Quadrant(ref p, br: true); break;
            case 0x2598: Quadrant(ref p, tl: true); break;
            case 0x2599: Quadrant(ref p, tl: true, bl: true, br: true); break;
            case 0x259A: Quadrant(ref p, tl: true, br: true); break;
            case 0x259B: Quadrant(ref p, tl: true, tr: true, bl: true); break;
            case 0x259C: Quadrant(ref p, tl: true, tr: true, br: true); break;
            case 0x259D: Quadrant(ref p, tr: true); break;
            case 0x259E: Quadrant(ref p, tr: true, bl: true); break;
            case 0x259F: Quadrant(ref p, tr: true, bl: true, br: true); break;
        }
    }

    /// <summary>Ghostty's <c>blockShade</c> geometry: a block of a fraction of the cell, aligned.</summary>
    public static void Block<TSink>(ref SpritePainter<TSink> p, HAlign ha, VAlign va, double width, double height)
        where TSink : struct, IPathSink
    {
        float w = p.FracMax(width, p.W);
        float h = p.FracMax(height, p.H);
        float x = ha switch
        {
            HAlign.Left => 0f,
            HAlign.Right => p.W - w,
            _ => p.HalfSat(p.W, w),
        };
        float y = va switch
        {
            VAlign.Top => 0f,
            VAlign.Bottom => p.H - h,
            _ => p.HalfSat(p.H, h),
        };
        p.Box(x, y, x + w, y + h);
    }

    /// <summary>The whole cell.</summary>
    public static void FullBlock<TSink>(ref SpritePainter<TSink> p) where TSink : struct, IPathSink => p.Box(0, 0, p.W, p.H);

    /// <summary>common.zig <c>fill</c>: a block between two fraction lines on each axis.</summary>
    public static void Fill<TSink>(ref SpritePainter<TSink> p, double x0, double x1, double y0, double y1)
        where TSink : struct, IPathSink =>
        p.Box(p.FracMin(x0, p.W), p.FracMin(y0, p.H), p.FracMax(x1, p.W), p.FracMax(y1, p.H));

    private static void Quadrant<TSink>(ref SpritePainter<TSink> p, bool tl = false, bool tr = false, bool bl = false, bool br = false)
        where TSink : struct, IPathSink
    {
        if (tl) Fill(ref p, 0, Half, 0, Half);
        if (tr) Fill(ref p, Half, 1, 0, Half);
        if (bl) Fill(ref p, 0, Half, Half, 1);
        if (br) Fill(ref p, Half, 1, Half, 1);
    }
}
