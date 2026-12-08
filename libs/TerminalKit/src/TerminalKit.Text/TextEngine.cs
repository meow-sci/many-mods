using TerminalKit.Text.Atlas;
using TerminalKit.Text.Fonts;
using TerminalKit.Text.Gpu;
using TerminalKit.Text.Shaping;

namespace TerminalKit.Text;

/// <summary>Sizes of the shared glyph stores. The defaults keep VRAM small (a few MB at most).</summary>
public sealed record TextEngineOptions
{
    /// <summary>R8 coverage atlas: fixed width, height doubling from initial to max.</summary>
    public int MaskAtlasWidth { get; init; } = 1024;

    public int MaskAtlasInitialHeight { get; init; } = 256;

    public int MaskAtlasMaxHeight { get; init; } = 4096;

    /// <summary>RGBA8 colour atlas (emoji).</summary>
    public int ColorAtlasWidth { get; init; } = 512;

    public int ColorAtlasInitialHeight { get; init; } = 256;

    public int ColorAtlasMaxHeight { get; init; } = 2048;

    /// <summary>hb-gpu store in 8-byte texels.</summary>
    public int GpuInitialTexels { get; init; } = 64 * 1024;

    public int GpuMaxTexels { get; init; } = 2 * 1024 * 1024;

    /// <summary>Look up installed system fonts for codepoints nothing bundled covers.</summary>
    public bool SystemFallback { get; init; } = true;
}

/// <summary>
/// Everything glyph-related that terminals share: the <see cref="FontLibrary"/>, the two atlases, the
/// hb-gpu store, the world glyph cache, the shaping cache and a pool of <see cref="FontSet"/>s (one
/// per family, size and options, each with its own screen glyph cache), so ten terminals at the same
/// size rasterize every glyph once. One per application; render thread only.
/// </summary>
public sealed class TextEngine : IDisposable
{
    private readonly Dictionary<FontSetOptions, FontSetEntry> _sets = new();

    public TextEngine(TextEngineOptions? options = null)
    {
        Options = options ?? new TextEngineOptions();
        Library = new FontLibrary();
        if (Options.SystemFallback)
        {
            Library.System = new SystemFontFallback();
        }

        MaskAtlas = new GlyphAtlas(Options.MaskAtlasWidth, Options.MaskAtlasInitialHeight, Options.MaskAtlasMaxHeight, 1);
        ColorAtlas = new GlyphAtlas(Options.ColorAtlasWidth, Options.ColorAtlasInitialHeight, Options.ColorAtlasMaxHeight, 4);
        GpuStore = new GpuGlyphStore(Options.GpuInitialTexels, Options.GpuMaxTexels);
        WorldGlyphs = new WorldGlyphCache(GpuStore);
        Shaper = new ShapeCache();
    }

    public TextEngineOptions Options { get; }

    public FontLibrary Library { get; }

    public GlyphAtlas MaskAtlas { get; }

    public GlyphAtlas ColorAtlas { get; }

    public GpuGlyphStore GpuStore { get; }

    public WorldGlyphCache WorldGlyphs { get; }

    public ShapeCache Shaper { get; }

    /// <summary>The shared font set for these options (created on first use).</summary>
    public FontSet GetFontSet(FontSetOptions options) => GetEntry(options).Set;

    internal FontSetEntry GetEntry(FontSetOptions options)
    {
        if (!_sets.TryGetValue(options, out var entry))
        {
            var set = new FontSet(Library, options);
            entry = new FontSetEntry(set, new ScreenGlyphCache(set, MaskAtlas, ColorAtlas));
            _sets[options] = entry;
        }

        entry.IdleFrames = 0;
        return entry;
    }

    /// <summary>Drops font sets no grid used since the last call (e.g. after a font size change).</summary>
    public void TrimFontSets(int unusedFrames = 600)
    {
        List<FontSetOptions>? stale = null;
        foreach (var pair in _sets)
        {
            if (++pair.Value.IdleFrames > unusedFrames)
            {
                (stale ??= new()).Add(pair.Key);
            }
        }

        if (stale != null)
        {
            foreach (var key in stale)
            {
                _sets.Remove(key);
            }
        }
    }

    public void Dispose()
    {
        WorldGlyphs.Dispose();
        Library.System?.Dispose();
        Library.Dispose();
        _sets.Clear();
    }

    internal sealed class FontSetEntry
    {
        public FontSetEntry(FontSet set, ScreenGlyphCache screen)
        {
            Set = set;
            Screen = screen;
        }

        public FontSet Set { get; }

        public ScreenGlyphCache Screen { get; }

        public int IdleFrames;
    }
}
