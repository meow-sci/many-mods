using TerminalKit.Text.Native;

namespace TerminalKit.Text.Fonts;

/// <summary>Where a cell's glyph comes from.</summary>
public enum GlyphSourceKind : byte
{
    /// <summary>Nothing to draw (blank, or no face has it and no lookup is pending).</summary>
    None = 0,

    /// <summary>A font face (<see cref="ResolvedFace.Face"/>).</summary>
    Face = 1,

    /// <summary>The procedural sprite font (box drawing, blocks, Braille, Powerline, legacy computing).</summary>
    Sprite = 2,

    /// <summary>No loaded face has it yet; a system font lookup is running. Drawn as blank for now.</summary>
    Pending = 3,
}

/// <summary>The outcome of resolving a codepoint or grapheme to a face.</summary>
public readonly struct ResolvedFace
{
    public ResolvedFace(GlyphSourceKind kind, FontFace? face, bool syntheticBold, bool syntheticItalic, bool color)
    {
        Kind = kind;
        Face = face;
        SyntheticBold = syntheticBold;
        SyntheticItalic = syntheticItalic;
        Color = color;
    }

    public GlyphSourceKind Kind { get; }

    public FontFace? Face { get; }

    /// <summary>Embolden the outline (the face has no real bold).</summary>
    public bool SyntheticBold { get; }

    /// <summary>Shear the outline (the face has no real italic).</summary>
    public bool SyntheticItalic { get; }

    /// <summary>Draw in colour (emoji presentation from a colour face).</summary>
    public bool Color { get; }

    /// <summary>Render flags for <see cref="FontStack.fs_render"/>.</summary>
    internal FsRenderFlags RenderFlags =>
        (SyntheticBold ? FsRenderFlags.Bold : 0) | (SyntheticItalic ? FsRenderFlags.Italic : 0) | (Color ? FsRenderFlags.Color : 0);

    /// <summary>Style bits for hb-gpu (bit0 bold, bit1 italic).</summary>
    internal int GpuStyle => (SyntheticBold ? 1 : 0) | (SyntheticItalic ? 2 : 0);
}

/// <summary>Options for a <see cref="FontSet"/>.</summary>
public sealed record FontSetOptions
{
    /// <summary>Family registered in the <see cref="FontLibrary"/>; null = the first registered.</summary>
    public string? Family { get; init; }

    /// <summary>The em size in physical pixels (point size x DPI scale for screens).</summary>
    public float PixelSize { get; init; } = 16f;

    public float CellWidthScale { get; init; } = 1f;

    public float CellHeightScale { get; init; } = 1f;

    /// <summary>Programming ligatures (liga / calt) when the font has them.</summary>
    public bool Ligatures { get; init; } = true;

    /// <summary>FreeType hinting for screen glyphs: light (the default, as Ghostty), none or normal.</summary>
    public HintingMode Hinting { get; init; } = HintingMode.Light;

    /// <summary>Use the procedural sprite font for box drawing, blocks, Braille, Powerline and legacy computing.</summary>
    public bool SpriteGlyphs { get; init; } = true;
}

public enum HintingMode
{
    Light = 0,
    None = 1,
    Normal = 2,
}

/// <summary>
/// One terminal's fonts at one size: the primary family's four style slots, then the library's
/// bundled fallbacks, then system fonts, resolved per codepoint (or grapheme) with Ghostty's rules:
/// sprite glyphs first, emoji presentation prefers colour faces, missing styles are synthesized.
/// Lookups are cached; the cache resets (and <see cref="Version"/> bumps) when the library gains a
/// fallback face or a pending system lookup answers, so renderers know to rebuild.
/// Render thread only.
/// </summary>
public sealed class FontSet
{
    private const int ZeroWidthJoiner = 0x200D;
    private const int VariationText = 0xFE0E;
    private const int VariationEmoji = 0xFE0F;
    private const int Keycap = 0x20E3;

    private readonly FontLibrary _library;
    private readonly FontFamily? _family;
    private readonly Dictionary<int, ResolvedFace> _byCodepoint = new();
    private readonly Dictionary<(string Grapheme, int Key), ResolvedFace> _byGrapheme = new();
    private int _libraryGeneration;
    private int _systemVersion;
    private bool _hasPending;

    public FontSet(FontLibrary library, FontSetOptions options)
    {
        _library = library;
        Options = options;
        _family = library.GetFamily(options.Family);
        Primary = _family != null ? library.FamilyFace(_family, FontStyle.Regular) : null;
        RenderHinting = options.Hinting switch
        {
            HintingMode.None => FsRenderFlags.NoHinting,
            HintingMode.Normal => FsRenderFlags.HintNormal,
            _ => FsRenderFlags.HintLight,
        };

        FsSizeMetrics m = default;
        if (Primary == null || !Primary.TryGetSizeMetrics(options.PixelSize, RenderHinting, out m))
        {
            // No usable primary face: a plausible monospace grid so the terminal still lays out.
            m = new FsSizeMetrics
            {
                Ascender = options.PixelSize * 0.8f,
                Descender = options.PixelSize * 0.2f,
                Height = options.PixelSize * 1.2f,
                CellAdvance = options.PixelSize * 0.6f,
                MaxAdvance = options.PixelSize * 0.6f,
            };
        }

        Metrics = CellMetrics.From(options.PixelSize, m, options.CellWidthScale, options.CellHeightScale);
        _libraryGeneration = library.Generation;
        _systemVersion = library.System?.ResultVersion ?? 0;
    }

    public FontLibrary Library => _library;

    public FontSetOptions Options { get; }

    /// <summary>The family's regular face (decides the cell grid), or null if it could not open.</summary>
    public FontFace? Primary { get; }

    public CellMetrics Metrics { get; }

    /// <summary>Bumped when cached resolutions were dropped; cells resolved before may now differ.</summary>
    public int Version { get; private set; }

    internal FsRenderFlags RenderHinting { get; }

    /// <summary>
    /// Checks whether the fallback chain changed (a new face, or system lookups answered) and if so
    /// drops the caches. Call once per frame before resolving. Allocation-free.
    /// </summary>
    public bool Poll()
    {
        int generation = _library.Generation;
        int system = _library.System?.ResultVersion ?? 0;
        bool changed = generation != _libraryGeneration || (_hasPending && system != _systemVersion);
        _libraryGeneration = generation;
        _systemVersion = system;
        if (!changed)
        {
            return false;
        }

        _byCodepoint.Clear();
        _byGrapheme.Clear();
        _hasPending = false;
        Version++;
        return true;
    }

    /// <summary>The face for one codepoint in a style, with text or emoji presentation.</summary>
    public ResolvedFace Resolve(int codepoint, FontStyle style, bool emoji)
    {
        int key = codepoint | ((int)style << 21) | (emoji ? 1 << 23 : 0);
        if (_byCodepoint.TryGetValue(key, out var hit))
        {
            return hit;
        }

        var resolved = ResolveUncached(codepoint, style, emoji, null);
        if (resolved.Kind == GlyphSourceKind.Pending)
        {
            _hasPending = true;
        }

        _byCodepoint[key] = resolved;
        return resolved;
    }

    /// <summary>
    /// The face for a whole grapheme cluster (base plus combining marks, ZWJ sequences, flags, keycaps):
    /// the first face that has every non-joiner codepoint, chosen with the cluster's presentation.
    /// </summary>
    public ResolvedFace ResolveGrapheme(string grapheme, FontStyle style, out bool emoji)
    {
        emoji = IsEmojiPresentation(grapheme);
        if (TryGetSingleCodepoint(grapheme, out int cp))
        {
            return Resolve(cp, style, emoji);
        }

        // Variation selectors decide presentation only; a base + VS is still a single glyph lookup.
        if (TryGetBaseWithSelector(grapheme, out cp))
        {
            return Resolve(cp, style, emoji);
        }

        var cacheKey = (grapheme, (int)style | (emoji ? 4 : 0));
        if (_byGrapheme.TryGetValue(cacheKey, out var hit))
        {
            return hit;
        }

        int first = char.ConvertToUtf32(grapheme, 0);
        var resolved = ResolveUncached(first, style, emoji, grapheme);
        if (resolved.Kind == GlyphSourceKind.Pending)
        {
            _hasPending = true;
        }

        _byGrapheme[cacheKey] = resolved;

        return resolved;
    }

    /// <summary>Unicode presentation of a grapheme: FE0F forces emoji, FE0E text, emoji sequences and
    /// default-emoji codepoints are emoji.</summary>
    public static bool IsEmojiPresentation(string grapheme)
    {
        if (string.IsNullOrEmpty(grapheme))
        {
            return false;
        }

        int first = char.ConvertToUtf32(grapheme, 0);
        bool defaultEmoji = EmojiPresentation.IsDefault(first);
        for (int i = 0; i < grapheme.Length; i++)
        {
            char c = grapheme[i];
            if (c == VariationEmoji)
            {
                return true;
            }

            if (c == VariationText)
            {
                return false;
            }

            if (c == ZeroWidthJoiner || c == Keycap)
            {
                return true;
            }

            if (char.IsHighSurrogate(c) && i + 1 < grapheme.Length)
            {
                int cp = char.ConvertToUtf32(c, grapheme[i + 1]);
                if (i > 0 && cp is >= 0x1F3FB and <= 0x1F3FF)
                {
                    return true; // skin tone modifier
                }

                if (cp is >= 0x1F1E6 and <= 0x1F1FF)
                {
                    return true; // regional indicator (flag)
                }

                i++;
            }
        }

        return defaultEmoji;
    }

    private ResolvedFace ResolveUncached(int codepoint, FontStyle style, bool emoji, string? cluster)
    {
        if (cluster == null && Options.SpriteGlyphs && Sprites.SpriteFont.Covers(codepoint))
        {
            return new ResolvedFace(GlyphSourceKind.Sprite, null, false, false, false);
        }

        if (emoji)
        {
            // Colour faces first: bundled (Noto Color Emoji), then a system colour font.
            foreach (var face in _library.Fallbacks)
            {
                if (face.HasColor && Covers(face, codepoint, cluster))
                {
                    return new ResolvedFace(GlyphSourceKind.Face, face, false, false, true);
                }
            }

            var sys = FindSystem(codepoint, preferColor: true, cluster, out bool pending);
            if (sys != null && sys.HasColor)
            {
                return new ResolvedFace(GlyphSourceKind.Face, sys, false, false, true);
            }

            if (pending)
            {
                return new ResolvedFace(GlyphSourceKind.Pending, null, false, false, false);
            }
        }

        bool wantBold = style is FontStyle.Bold or FontStyle.BoldItalic;
        bool wantItalic = style is FontStyle.Italic or FontStyle.BoldItalic;

        if (_family != null)
        {
            var styled = _library.FamilyFace(_family, style);
            if (styled != null && Covers(styled, codepoint, cluster))
            {
                return Styled(styled, wantBold, wantItalic);
            }

            var regular = _library.FamilyFace(_family, FontStyle.Regular);
            if (regular != null && regular != styled && Covers(regular, codepoint, cluster))
            {
                return Styled(regular, wantBold, wantItalic);
            }
        }

        // Text presentation: monochrome fallbacks before colour ones.
        foreach (var face in _library.Fallbacks)
        {
            if (!face.HasColor && Covers(face, codepoint, cluster))
            {
                return Styled(face, wantBold, wantItalic);
            }
        }

        foreach (var face in _library.Fallbacks)
        {
            if (face.HasColor && Covers(face, codepoint, cluster))
            {
                return new ResolvedFace(GlyphSourceKind.Face, face, false, false, face.IsColorGlyph(face.GlyphFor(codepoint)));
            }
        }

        var system = FindSystem(codepoint, preferColor: false, cluster, out bool waiting);
        if (system != null)
        {
            bool color = system.HasColor && system.IsColorGlyph(system.GlyphFor(codepoint));
            return color ? new ResolvedFace(GlyphSourceKind.Face, system, false, false, true) : Styled(system, wantBold, wantItalic);
        }

        if (waiting)
        {
            return new ResolvedFace(GlyphSourceKind.Pending, null, false, false, false);
        }

        // Nothing has it: the primary face's .notdef box, like every other terminal.
        return Primary != null
            ? new ResolvedFace(GlyphSourceKind.Face, Primary, false, false, false)
            : default;
    }

    private static ResolvedFace Styled(FontFace face, bool wantBold, bool wantItalic) =>
        new(GlyphSourceKind.Face, face, wantBold && !face.IsBold, wantItalic && !face.IsItalic, false);

    private FontFace? FindSystem(int codepoint, bool preferColor, string? cluster, out bool pending)
    {
        pending = false;
        var system = _library.System;
        if (system == null)
        {
            return null;
        }

        if (!system.TryGetResult(codepoint, preferColor, out string? path, out int index))
        {
            pending = true;
            return null;
        }

        if (path == null)
        {
            return null;
        }

        var face = _library.AddSystemFace(path, index);
        return face != null && Covers(face, codepoint, cluster) ? face : null;
    }

    /// <summary>Whether a face has the codepoint, or every codepoint of a cluster except joiners/selectors.</summary>
    private static bool Covers(FontFace face, int codepoint, string? cluster)
    {
        if (cluster == null)
        {
            return face.Has(codepoint);
        }

        for (int i = 0; i < cluster.Length; i++)
        {
            int cp = char.ConvertToUtf32(cluster, i);
            if (cp > 0xFFFF)
            {
                i++;
            }

            if (cp is ZeroWidthJoiner or VariationText or VariationEmoji || (cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0xE0020 && cp <= 0xE007F))
            {
                continue; // joiners, selectors and tag characters are consumed by shaping
            }

            if (!face.Has(cp))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool TryGetSingleCodepoint(string s, out int codepoint)
    {
        codepoint = 0;
        if (s.Length == 1 && !char.IsSurrogate(s[0]))
        {
            codepoint = s[0];
            return true;
        }

        if (s.Length == 2 && char.IsHighSurrogate(s[0]) && char.IsLowSurrogate(s[1]))
        {
            codepoint = char.ConvertToUtf32(s[0], s[1]);
            return true;
        }

        return false;
    }

    private static bool TryGetBaseWithSelector(string s, out int codepoint)
    {
        codepoint = 0;
        int len = s.Length;
        if (len < 2 || (s[len - 1] != VariationEmoji && s[len - 1] != VariationText))
        {
            return false;
        }

        if (len == 2 && !char.IsSurrogate(s[0]))
        {
            codepoint = s[0];
            return true;
        }

        if (len == 3 && char.IsHighSurrogate(s[0]) && char.IsLowSurrogate(s[1]))
        {
            codepoint = char.ConvertToUtf32(s[0], s[1]);
            return true;
        }

        return false;
    }
}
