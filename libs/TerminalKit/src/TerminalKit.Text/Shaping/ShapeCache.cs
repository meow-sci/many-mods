using TerminalKit.Text.Fonts;
using TerminalKit.Text.Native;

namespace TerminalKit.Text.Shaping;

/// <summary>One shaped glyph: which glyph, which input codepoint it belongs to, and its offsets.</summary>
public struct ShapedGlyph
{
    public uint Glyph;

    /// <summary>Index of the first input codepoint this glyph belongs to (its cell, for words).</summary>
    public int Cluster;

    /// <summary>Horizontal advance in pixels (at the shaping size).</summary>
    public float XAdvance;

    /// <summary>Offset from the pen in pixels; y is up, as HarfBuzz reports it.</summary>
    public float XOffset;

    public float YOffset;
}

/// <summary>
/// HarfBuzz shaping with a cache, for the two cases a terminal needs it: words that may form
/// ligatures (<c>-&gt;</c>, <c>!=</c>, <c>===</c> in programming fonts) and multi-codepoint grapheme
/// clusters (combining marks, ZWJ emoji, flags, keycaps). Ordinary single codepoints never come here.
/// <para>
/// Entries are keyed by face, size, flags and the codepoints themselves (hashed, then compared), and
/// live in flat arenas, so a hit allocates nothing and a miss allocates only when an arena grows.
/// When the arenas reach their cap the whole cache resets (shaping is cheap; rows cache their output).
/// </para>
/// Render thread only.
/// </summary>
public sealed unsafe class ShapeCache
{
    private const int MaxGlyphs = 1 << 18;
    private const int MaxCodepoints = 1 << 18;

    private readonly Dictionary<ulong, Entry> _entries = new();
    private ShapedGlyph[] _glyphs = new ShapedGlyph[4096];
    private int[] _codepoints = new int[4096];
    private FsGlyphPos[] _scratch = new FsGlyphPos[256];
    private uint[] _text = new uint[256];
    private int _glyphCount;
    private int _codepointCount;

    /// <summary>Glyphs of a cached entry; valid until the next <see cref="Shape"/> call.</summary>
    public ReadOnlySpan<ShapedGlyph> Glyphs(in ShapeResult result) => _glyphs.AsSpan(result.Start, result.Count);

    /// <summary>Number of cached entries (diagnostics).</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Shapes <paramref name="codepoints"/> as one left-to-right run in <paramref name="face"/> at
    /// <paramref name="pixelSize"/>. With <paramref name="ligatures"/> false, liga/clig/calt are off.
    /// </summary>
    public ShapeResult Shape(FontFace face, float pixelSize, ReadOnlySpan<int> codepoints, bool ligatures)
    {
        if (codepoints.IsEmpty)
        {
            return default;
        }

        ulong key = Hash(face.Id, pixelSize, ligatures, codepoints);
        if (_entries.TryGetValue(key, out var entry)
            && entry.FaceId == face.Id
            && entry.PixelSize == pixelSize
            && entry.Ligatures == ligatures
            && _codepoints.AsSpan(entry.CodepointStart, entry.CodepointCount).SequenceEqual(codepoints))
        {
            return new ShapeResult(entry.GlyphStart, entry.GlyphCount);
        }

        if (_text.Length < codepoints.Length)
        {
            _text = new uint[Math.Max(codepoints.Length, _text.Length * 2)];
        }

        for (int i = 0; i < codepoints.Length; i++)
        {
            _text[i] = (uint)codepoints[i];
        }

        int flags = ligatures ? 0 : FontStack.ShapeNoLigatures;
        int n;
        while (true)
        {
            fixed (uint* text = _text)
            fixed (FsGlyphPos* output = _scratch)
            {
                n = FontStack.fs_shape(face.Handle, pixelSize, text, codepoints.Length, flags, output, _scratch.Length);
            }

            if (n >= 0)
            {
                break;
            }

            _scratch = new FsGlyphPos[Math.Max(-n, _scratch.Length * 2)];
        }

        if (_glyphCount + n > MaxGlyphs || _codepointCount + codepoints.Length > MaxCodepoints)
        {
            Clear();
        }

        EnsureCapacity(ref _glyphs, _glyphCount + n);
        EnsureCapacity(ref _codepoints, _codepointCount + codepoints.Length);

        int glyphStart = _glyphCount;
        for (int i = 0; i < n; i++)
        {
            ref readonly var g = ref _scratch[i];
            _glyphs[glyphStart + i] = new ShapedGlyph
            {
                Glyph = g.Glyph,
                Cluster = (int)g.Cluster,
                XAdvance = g.XAdvance,
                XOffset = g.XOffset,
                YOffset = g.YOffset,
            };
        }

        _glyphCount += n;
        int cpStart = _codepointCount;
        codepoints.CopyTo(_codepoints.AsSpan(cpStart));
        _codepointCount += codepoints.Length;

        _entries[key] = new Entry(face.Id, pixelSize, ligatures, cpStart, codepoints.Length, glyphStart, n);
        return new ShapeResult(glyphStart, n);
    }

    public void Clear()
    {
        _entries.Clear();
        _glyphCount = 0;
        _codepointCount = 0;
    }

    private static void EnsureCapacity<T>(ref T[] array, int needed)
    {
        if (array.Length < needed)
        {
            Array.Resize(ref array, Math.Max(needed, array.Length * 2));
        }
    }

    private static ulong Hash(int faceId, float pixelSize, bool ligatures, ReadOnlySpan<int> codepoints)
    {
        // FNV-1a over the key parts; collisions are caught by the full comparison on lookup.
        ulong h = 14695981039346656037UL;
        h = (h ^ (uint)faceId) * 1099511628211UL;
        h = (h ^ BitConverter.SingleToUInt32Bits(pixelSize)) * 1099511628211UL;
        h = (h ^ (ligatures ? 1UL : 2UL)) * 1099511628211UL;
        foreach (int cp in codepoints)
        {
            h = (h ^ (uint)cp) * 1099511628211UL;
        }

        return h;
    }

    private readonly record struct Entry(int FaceId, float PixelSize, bool Ligatures, int CodepointStart, int CodepointCount, int GlyphStart, int GlyphCount);
}

/// <summary>A range of glyphs in a <see cref="ShapeCache"/>.</summary>
public readonly record struct ShapeResult(int Start, int Count);
