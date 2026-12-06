using TerminalKit.Text.Fonts;
using TerminalKit.Text.Native;
using TerminalKit.Text.Sprites;

namespace TerminalKit.Text.Atlas;

/// <summary>Which atlas a glyph lives in.</summary>
public enum AtlasKind : byte
{
    Mask = 0,
    Color = 1,
}

/// <summary>A rasterized glyph's place in an atlas and where it sits relative to its cell.</summary>
public readonly struct AtlasGlyph
{
    public AtlasGlyph(AtlasKind atlas, int x, int y, int width, int height, int offsetX, int offsetY)
    {
        Atlas = atlas;
        X = (ushort)x;
        Y = (ushort)y;
        Width = (ushort)width;
        Height = (ushort)height;
        OffsetX = (short)offsetX;
        OffsetY = (short)offsetY;
    }

    public AtlasKind Atlas { get; }

    public ushort X { get; }

    public ushort Y { get; }

    public ushort Width { get; }

    public ushort Height { get; }

    /// <summary>Left edge relative to the pen (the cell's left edge), in pixels.</summary>
    public short OffsetX { get; }

    /// <summary>Top edge relative to the cell's top edge, in pixels (y down).</summary>
    public short OffsetY { get; }

    public bool IsEmpty => Width == 0 || Height == 0;
}

/// <summary>
/// Screen glyphs for one <see cref="FontSet"/>: FreeType bitmaps at the exact pixel size (light hinting,
/// grayscale AA) and pixel-snapped sprite glyphs in the R8 atlas, colour glyphs (COLR / CBDT / sbix
/// emoji, painted by hb-raster) in the RGBA8 atlas, scaled to fit the cell span the way Ghostty fits
/// emoji. Glyphs are rasterized once, on first use; a hit is one dictionary probe.
/// <para>
/// The cache follows the atlases' generations: when an atlas is cleared (full at its maximum size),
/// the entries pointing into it are dropped and re-rasterized on demand.
/// </para>
/// Render thread only.
/// </summary>
public sealed unsafe class ScreenGlyphCache
{
    private const ulong FlagBold = 1;
    private const ulong FlagItalic = 2;
    private const ulong FlagColor = 4;
    private const ulong FlagSprite = 8;

    private readonly FontSet _fonts;
    private readonly GlyphAtlas _mask;
    private readonly GlyphAtlas _color;
    private readonly Dictionary<ulong, AtlasGlyph> _glyphs = new();
    private readonly CoverageRasterizer _rasterizer = new();
    private byte[] _scratch = new byte[64 * 64];
    private int _maskGeneration;
    private int _colorGeneration;

    internal ScreenGlyphCache(FontSet fonts, GlyphAtlas mask, GlyphAtlas color)
    {
        _fonts = fonts;
        _mask = mask;
        _color = color;
        _maskGeneration = mask.Generation;
        _colorGeneration = color.Generation;
    }

    public int Count => _glyphs.Count;

    /// <summary>Drops entries whose atlas was cleared. Call before using entries each frame.</summary>
    public void Sync()
    {
        if (_mask.Generation != _maskGeneration || _color.Generation != _colorGeneration)
        {
            _glyphs.Clear();
            _maskGeneration = _mask.Generation;
            _colorGeneration = _color.Generation;
        }
    }

    /// <summary>A font glyph. <paramref name="spanCells"/> matters only for colour glyphs (fitting).</summary>
    public AtlasGlyph Get(in ResolvedFace resolved, uint glyph, int spanCells)
    {
        var face = resolved.Face!;
        ulong flags = (resolved.SyntheticBold ? FlagBold : 0) | (resolved.SyntheticItalic ? FlagItalic : 0) | (resolved.Color ? FlagColor : 0);
        ulong key = ((ulong)(uint)face.Id << 48) | (flags << 40) | ((ulong)(spanCells & 0xFF) << 32) | glyph;
        if (_glyphs.TryGetValue(key, out var hit))
        {
            return hit;
        }

        var entry = resolved.Color ? RasterizeColor(face, glyph, spanCells, resolved) : RasterizeMask(face, glyph, resolved);
        _glyphs[key] = entry;
        return entry;
    }

    /// <summary>A sprite glyph (box drawing etc.) covering <paramref name="spanCells"/> cells.</summary>
    public AtlasGlyph GetSprite(int codepoint, int spanCells)
    {
        ulong key = (FlagSprite << 40) | ((ulong)(spanCells & 0xFF) << 32) | (uint)codepoint;
        if (_glyphs.TryGetValue(key, out var hit))
        {
            return hit;
        }

        var m = _fonts.Metrics;
        int w = m.CellWidth * Math.Max(1, spanCells);
        int h = m.CellHeight;
        var metrics = SpriteMetrics.ForCell(w, h, m.Baseline, m.UnderlineThickness, pixelSnap: true);

        // Some sprites draw slightly past the cell (diagonals, rounded corners, Powerline separators),
        // as in Ghostty: rasterize with a margin, then keep only the inked rows and columns.
        int padX = (int)MathF.Ceiling(w * SpriteFont.MaxOverhang);
        int padY = (int)MathF.Ceiling(h * SpriteFont.MaxOverhang);
        int bw = w + 2 * padX;
        int bh = h + 2 * padY;
        EnsureScratch(bw * bh);
        var buffer = _scratch.AsSpan(0, bw * bh);
        if (!SpriteFont.Rasterize(codepoint, in metrics, _rasterizer, buffer, bw, bh, bw, padX, padY))
        {
            _glyphs[key] = default;
            return default;
        }

        if (!InkBounds(buffer, bw, bh, out int x0, out int y0, out int x1, out int y1))
        {
            _glyphs[key] = default;
            return default;
        }

        var ink = buffer.Slice(y0 * bw + x0);
        var entry = Place(_mask, x1 - x0, y1 - y0, x0 - padX, y0 - padY, ink, bw, AtlasKind.Mask);
        _glyphs[key] = entry;
        return entry;
    }

    /// <summary>The smallest rectangle holding every non-zero pixel (exclusive max); false when blank.</summary>
    private static bool InkBounds(ReadOnlySpan<byte> buffer, int width, int height, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = width;
        y0 = height;
        x1 = 0;
        y1 = 0;
        for (int y = 0; y < height; y++)
        {
            var row = buffer.Slice(y * width, width);
            int first = row.IndexOfAnyExcept((byte)0);
            if (first < 0)
            {
                continue;
            }

            int last = row.LastIndexOfAnyExcept((byte)0);
            x0 = Math.Min(x0, first);
            x1 = Math.Max(x1, last + 1);
            y0 = Math.Min(y0, y);
            y1 = y + 1;
        }

        return x1 > x0 && y1 > y0;
    }

    private AtlasGlyph RasterizeMask(FontFace face, uint glyph, in ResolvedFace resolved)
    {
        FsBitmap bitmap;
        var flags = _fonts.RenderHinting | (resolved.RenderFlags & ~FsRenderFlags.Color);
        if (FontStack.fs_render(face.Handle, _fonts.Metrics.PixelSize, glyph, flags, &bitmap) == 0 || bitmap.Width == 0 || bitmap.Height == 0)
        {
            return default;
        }

        var source = new ReadOnlySpan<byte>(bitmap.Buffer, bitmap.Pitch * bitmap.Height);
        if (bitmap.Format == FsFormat.BgraPremul)
        {
            // A bitmap-only font (sbix/CBDT) answered a text request: keep its colour.
            return PlaceColor(bitmap.Width, bitmap.Height, bitmap.Left, _fonts.Metrics.Baseline - bitmap.Top, source, bitmap.Pitch);
        }

        return Place(_mask, bitmap.Width, bitmap.Height, bitmap.Left, _fonts.Metrics.Baseline - bitmap.Top, source, bitmap.Pitch, AtlasKind.Mask);
    }

    /// <summary>
    /// Colour glyphs are painted at the font size, then (if they overflow the span) painted again at the
    /// size that fits, and centred in the span: emoji never spill into neighbouring cells.
    /// </summary>
    private AtlasGlyph RasterizeColor(FontFace face, uint glyph, int spanCells, in ResolvedFace resolved)
    {
        var m = _fonts.Metrics;
        int spanWidth = m.CellWidth * Math.Max(1, spanCells);
        float px = m.PixelSize;
        FsBitmap bitmap;
        var flags = _fonts.RenderHinting | FsRenderFlags.Color;
        if (FontStack.fs_render(face.Handle, px, glyph, flags, &bitmap) == 0 || bitmap.Width == 0 || bitmap.Height == 0)
        {
            return default;
        }

        float fit = MathF.Min((float)spanWidth / bitmap.Width, (float)m.CellHeight / bitmap.Height);
        if (fit < 0.999f)
        {
            float fitted = MathF.Floor(px * fit * 4f) / 4f;
            if (fitted <= 1f || FontStack.fs_render(face.Handle, fitted, glyph, flags, &bitmap) == 0)
            {
                return default; // cannot be fitted to the span: draw nothing rather than spill
            }
        }

        var source = new ReadOnlySpan<byte>(bitmap.Buffer, bitmap.Pitch * bitmap.Height);
        if (bitmap.Format != FsFormat.BgraPremul)
        {
            return Place(_mask, bitmap.Width, bitmap.Height, bitmap.Left, m.Baseline - bitmap.Top, source, bitmap.Pitch, AtlasKind.Mask);
        }

        int offsetX = (spanWidth - bitmap.Width) / 2;
        int offsetY = (m.CellHeight - bitmap.Height) / 2;
        return PlaceColor(bitmap.Width, bitmap.Height, offsetX, offsetY, source, bitmap.Pitch);
    }

    private AtlasGlyph PlaceColor(int w, int h, int offsetX, int offsetY, ReadOnlySpan<byte> bgra, int pitch)
    {
        // The atlas is RGBA: swap BGRA rows into the scratch buffer first.
        int rowBytes = w * 4;
        EnsureScratch(rowBytes * h);
        for (int y = 0; y < h; y++)
        {
            var src = bgra.Slice(y * pitch, rowBytes);
            var dst = _scratch.AsSpan(y * rowBytes, rowBytes);
            for (int x = 0; x < rowBytes; x += 4)
            {
                dst[x] = src[x + 2];
                dst[x + 1] = src[x + 1];
                dst[x + 2] = src[x];
                dst[x + 3] = src[x + 3];
            }
        }

        return Place(_color, w, h, offsetX, offsetY, _scratch.AsSpan(0, rowBytes * h), rowBytes, AtlasKind.Color);
    }

    private AtlasGlyph Place(GlyphAtlas atlas, int w, int h, int offsetX, int offsetY, ReadOnlySpan<byte> source, int pitch, AtlasKind kind)
    {
        if (!atlas.TryAllocate(w, h, out int x, out int y))
        {
            // Full at its maximum size: start over. Every cache sees the new generation and
            // re-rasterizes what it still needs; this glyph goes into the fresh atlas.
            atlas.Clear();
            _glyphs.Clear();
            _maskGeneration = _mask.Generation;
            _colorGeneration = _color.Generation;
            if (!atlas.TryAllocate(w, h, out x, out y))
            {
                return default; // larger than the whole atlas
            }
        }

        atlas.Write(x, y, w, h, source, pitch);
        return new AtlasGlyph(kind, x, y, w, h, offsetX, offsetY);
    }

    private void EnsureScratch(int bytes)
    {
        if (_scratch.Length < bytes)
        {
            _scratch = new byte[Math.Max(bytes, _scratch.Length * 2)];
        }
    }
}
