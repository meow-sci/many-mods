// The codepoint table follows Ghostty (MIT), src/font/sprite/Face.zig: the same draw files, the
// same ranges (minus special.zig's cursor and decoration sprites, which the renderer draws itself).

namespace TerminalKit.Text.Sprites;

/// <summary>
/// The built-in "sprite font": codepoints the terminal draws itself instead of taking them from a
/// font, so lines join seamlessly across cells and blocks fill the cell exactly. A C# port of
/// Ghostty's sprite face, producing vector outlines instead of pixels.
/// </summary>
/// <remarks>
/// <para><b>Coverage</b> (what Ghostty draws): Box Drawing U+2500–U+257F; Block Elements U+2580–U+259F;
/// Geometric Shapes ◢◣◤◥ U+25E2–U+25E5 and ◸◹◺◿ U+25F8–U+25FA, U+25FF; Braille U+2800–U+28FF;
/// Powerline U+E0B0–U+E0BF, U+E0D2, U+E0D4; branch drawing (git graphs) U+F5D0–U+F60D; Symbols for
/// Legacy Computing U+1FB00–U+1FBAF (except the unassigned U+1FB93), U+1FBBD–U+1FBBF, U+1FBCE–U+1FBEF;
/// Symbols for Legacy Computing Supplement U+1CC1B–U+1CC1E, U+1CC21–U+1CC3F, octants U+1CD00–U+1CDE5,
/// U+1CE00, U+1CE01, U+1CE0B, U+1CE0C, U+1CE16–U+1CE19, U+1CE51–U+1CE8F, U+1CE90–U+1CEAF.</para>
/// <para><b>Geometry</b>: closed contours in cell coordinates for the non-zero rule (see
/// <see cref="IPathSink"/>). With <see cref="SpriteMetrics.PixelSnap"/> the edges sit on whole pixels
/// exactly where Ghostty puts them. A few glyphs overhang the cell slightly, as in Ghostty (whose
/// canvas has a quarter-cell margin): the diagonals ╱╲╳, the Powerline chevrons and diagonals
/// (U+E0B1, U+E0B3, U+E0B9, U+E0BB, U+E0BD, U+E0BF), and the legacy-computing diagonals
/// (U+1FBA0–U+1FBAE, U+1FBD0–U+1FBDF), by at most half a line width plus half a pixel, so that they join
/// their neighbours across cell corners. Everything stays within <see cref="MaxOverhang"/> of the cell.</para>
/// <para><b>Partial alpha</b>: Ghostty paints the shades ░▒▓ (and the legacy-computing medium shades
/// U+1FB8C–U+1FB92, U+1FB94, U+1FB9C–U+1FB9F) as solid geometry with alpha 0x40/0x80/0xC0 instead of a
/// dot pattern. Here a glyph is one or more <b>layers</b>, each a set of contours with an alpha
/// (<see cref="LayerCount"/>, <see cref="LayerAlpha"/>, <see cref="DrawLayer{TSink}"/>). Almost every
/// glyph is one layer of alpha 1; the shades are one layer with their shade alpha
/// (<see cref="CoverageAlpha"/>); U+1FB91, U+1FB92 and U+1FB94 (a medium shade with a solid half) are two
/// disjoint layers. <see cref="Rasterize"/> bakes the alphas into an A8 bitmap exactly like Ghostty's
/// atlas; an outline consumer draws each layer with its alpha (or multiplies the colour).</para>
/// <para><b>Approximations</b>: Ghostty's fading branch lines (U+F5D2–U+F5D5) are a per-pixel alpha
/// ramp; here they are lines tapering to a point (one wedge per pixel row when snapped, which gives the
/// same linear coverage ramp). Curved strokes are offset with the Tiller–Hanson construction.
/// Anti-aliased edges of curves and diagonals differ from Ghostty's z2d rasterizer by a few levels;
/// everything axis-aligned is pixel-identical to Ghostty's reference atlases.</para>
/// <para>Drawing is allocation-free: the geometry is built in stack buffers and handed to the sink.</para>
/// </remarks>
public static class SpriteFont
{
    /// <summary>
    /// The most any glyph's outline extends past the cell, as a fraction of the cell size on each
    /// axis (Ghostty's sprite canvas padding).
    /// </summary>
    public const float MaxOverhang = 0.25f;

    /// <summary>Whether the sprite font draws <paramref name="codepoint"/>.</summary>
    public static bool Covers(int codepoint) => Set(codepoint) != 0;

    /// <summary>
    /// Draws every layer of the glyph (the full silhouette, ignoring alpha) into <paramref name="sink"/>.
    /// Returns false, drawing nothing, when the codepoint is not covered. A covered glyph may still draw
    /// no contour (the blank Braille pattern U+2800).
    /// </summary>
    public static bool Draw<TSink>(int codepoint, in SpriteMetrics metrics, ref TSink sink) where TSink : struct, IPathSink =>
        DrawCore(codepoint, -1, metrics, ref sink);

    /// <summary>Interface overload of <see cref="Draw{TSink}"/> (virtual calls; for tests and tools).</summary>
    public static bool Draw(int codepoint, in SpriteMetrics metrics, IPathSink sink)
    {
        var adapter = new SinkAdapter(sink);
        return DrawCore(codepoint, -1, metrics, ref adapter);
    }

    /// <summary>Draws one layer of the glyph. Returns false when the codepoint or layer does not exist.</summary>
    public static bool DrawLayer<TSink>(int codepoint, int layer, in SpriteMetrics metrics, ref TSink sink)
        where TSink : struct, IPathSink
    {
        if (layer < 0 || layer >= LayerCount(codepoint)) return false;
        return DrawCore(codepoint, layer, metrics, ref sink);
    }

    /// <summary>Number of layers of the glyph: 0 when not covered, else 1, or 2 for U+1FB91, U+1FB92, U+1FB94.</summary>
    public static int LayerCount(int codepoint)
    {
        if (!Covers(codepoint)) return 0;
        return codepoint is 0x1FB91 or 0x1FB92 or 0x1FB94 ? 2 : 1;
    }

    /// <summary>Alpha (0..1) a layer is painted with: 1 except for Ghostty's shades (0x40, 0x80, 0xC0 / 255).</summary>
    public static float LayerAlpha(int codepoint, int layer)
    {
        switch (codepoint)
        {
            case 0x2591: return Light;
            case 0x2592: return Medium;
            case 0x2593: return Dark;
            case >= 0x1FB8C and <= 0x1FB90:
            case >= 0x1FB9C and <= 0x1FB9F:
                return Medium;
            case 0x1FB91:
            case 0x1FB92:
            case 0x1FB94:
                return layer == 0 ? Medium : 1f;
            default: return 1f;
        }
    }

    /// <summary>
    /// The uniform alpha of a single-layer glyph (1 for ordinary sprites, the shade alpha for shades),
    /// for renderers that multiply the colour by it. The three two-layer glyphs return 1: draw them by
    /// layer (or with <see cref="Rasterize"/>).
    /// </summary>
    public static float CoverageAlpha(int codepoint) => LayerCount(codepoint) == 1 ? LayerAlpha(codepoint, 0) : 1f;

    /// <summary>
    /// Rasterizes the glyph into an A8 coverage buffer with every layer's alpha baked in (Ghostty's
    /// atlas pixels). The cell's top-left lands at (<paramref name="originX"/>, <paramref name="originY"/>)
    /// of the buffer; leave a margin (<see cref="MaxOverhang"/>) there if overhanging ink should be kept.
    /// Overwrites the whole <paramref name="width"/>×<paramref name="height"/> area. Returns false (buffer
    /// untouched) when the codepoint is not covered. Do not also multiply by <see cref="CoverageAlpha"/>.
    /// </summary>
    public static bool Rasterize(
        int codepoint,
        in SpriteMetrics metrics,
        CoverageRasterizer rasterizer,
        Span<byte> destination,
        int width,
        int height,
        int stride,
        float originX = 0f,
        float originY = 0f)
    {
        ArgumentNullException.ThrowIfNull(rasterizer);
        int layers = LayerCount(codepoint);
        if (layers == 0) return false;
        var sink = rasterizer.AsSink();
        for (int layer = 0; layer < layers; layer++)
        {
            rasterizer.Reset(width, height, originX, originY);
            DrawCore(codepoint, layers == 1 ? -1 : layer, metrics, ref sink);
            rasterizer.Render(destination, stride, LayerAlpha(codepoint, layer),
                layer == 0 ? CoverageBlend.Replace : CoverageBlend.Max);
        }

        return true;
    }

    private const float Light = 0x40 / 255f, Medium = 0x80 / 255f, Dark = 0xC0 / 255f;

    private const int SetBox = 1, SetBlock = 2, SetGeometric = 3, SetBraille = 4, SetPowerline = 5, SetBranch = 6,
        SetLegacy = 7, SetLegacySupplement = 8;

    private static int Set(int cp) => cp switch
    {
        >= 0x2500 and <= 0x257F => SetBox,
        >= 0x2580 and <= 0x259F => SetBlock,
        >= 0x25E2 and <= 0x25E5 or >= 0x25F8 and <= 0x25FA or 0x25FF => SetGeometric,
        >= 0x2800 and <= 0x28FF => SetBraille,
        >= 0xE0B0 and <= 0xE0BF or 0xE0D2 or 0xE0D4 => SetPowerline,
        >= 0xF5D0 and <= 0xF60D => SetBranch,
        >= 0x1CC1B and <= 0x1CC1E
            or >= 0x1CC21 and <= 0x1CC3F
            or >= 0x1CD00 and <= 0x1CDE5
            or 0x1CE00 or 0x1CE01 or 0x1CE0B or 0x1CE0C
            or >= 0x1CE16 and <= 0x1CE19
            or >= 0x1CE51 and <= 0x1CEAF => SetLegacySupplement,
        >= 0x1FB00 and <= 0x1FB92
            or >= 0x1FB94 and <= 0x1FBAF
            or >= 0x1FBBD and <= 0x1FBBF
            or >= 0x1FBCE and <= 0x1FBEF => SetLegacy,
        _ => 0,
    };

    private static bool DrawCore<TSink>(int cp, int layer, in SpriteMetrics m, ref TSink sink) where TSink : struct, IPathSink
    {
        int set = Set(cp);
        if (set == 0) return false;
        if (m.CellWidth <= 0f || m.CellHeight <= 0f) return true;

        Span<float> scratch = stackalloc float[3 * SpritePainter<TSink>.BufferFloats];
        var p = new SpritePainter<TSink>(ref sink, m, layer, scratch);
        switch (set)
        {
            case SetBox: BoxDrawing.Draw(cp, ref p); break;
            case SetBlock: BlockElements.Draw(cp, ref p); break;
            case SetGeometric: GeometricShapes.Draw(cp, ref p); break;
            case SetBraille: Braille.Draw(cp, ref p); break;
            case SetPowerline: Powerline.Draw(cp, ref p); break;
            case SetBranch: Branch.Draw(cp, ref p); break;
            case SetLegacy: LegacyComputing.Draw(cp, ref p); break;
            default: LegacyComputingSupplement.Draw(cp, ref p); break;
        }

        return true;
    }

    /// <summary>Adapts an <see cref="IPathSink"/> reference for the generic drawing code.</summary>
    private readonly struct SinkAdapter : IPathSink
    {
        private readonly IPathSink _inner;

        public SinkAdapter(IPathSink inner)
        {
            ArgumentNullException.ThrowIfNull(inner);
            _inner = inner;
        }

        public void MoveTo(float x, float y) => _inner.MoveTo(x, y);

        public void LineTo(float x, float y) => _inner.LineTo(x, y);

        public void QuadTo(float cx, float cy, float x, float y) => _inner.QuadTo(cx, cy, x, y);

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => _inner.CubicTo(c1x, c1y, c2x, c2y, x, y);

        public void Close() => _inner.Close();
    }
}
