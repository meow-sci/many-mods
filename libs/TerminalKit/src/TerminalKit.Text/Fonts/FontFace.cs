using System.Text;
using TerminalKit.Text.Native;

namespace TerminalKit.Text.Fonts;

/// <summary>
/// One opened font face (a file, or one face of a collection), owned by the <see cref="FontLibrary"/>
/// that opened it and usable only on that library's thread. Codepoint lookups are cached, so the
/// steady-state cost of resolving a cell is a dictionary probe.
/// </summary>
public sealed unsafe class FontFace : IDisposable
{
    private readonly Dictionary<int, uint> _glyphs = new();
    private nint _handle;

    internal FontFace(int id, nint handle, string source, int index)
    {
        Id = id;
        _handle = handle;
        Source = source;
        Index = index;

        FsFaceInfo info;
        FontStack.fs_face_info_get(handle, &info);
        Info = info;
        Family = ReadName(handle, 0);
        Style = ReadName(handle, 1);
        HasLigatures = FontStack.fs_face_has_ligatures(handle) != 0;
    }

    /// <summary>Library-wide id (1-based, stable while the library lives): part of glyph cache keys.</summary>
    public int Id { get; }

    /// <summary>The file this face came from (or a bundle name), for diagnostics.</summary>
    public string Source { get; }

    /// <summary>Face index inside a collection file.</summary>
    public int Index { get; }

    public string Family { get; }

    public string Style { get; }

    internal FsFaceInfo Info { get; }

    internal nint Handle => _handle;

    public int UnitsPerEm => Info.UnitsPerEm;

    /// <summary>Whether the face has colour glyphs (COLR layers or paint, CBDT/sbix bitmaps).</summary>
    public bool HasColor => (Info.Flags & FsFaceFlags.AnyColor) != 0;

    public bool IsBold => (Info.Flags & FsFaceFlags.Bold) != 0;

    public bool IsItalic => (Info.Flags & FsFaceFlags.Italic) != 0;

    /// <summary>Whether the font defines ligature features, so shaping can change its glyphs.</summary>
    public bool HasLigatures { get; }

    /// <summary>The nominal glyph for <paramref name="codepoint"/>, 0 when the face lacks it.</summary>
    public uint GlyphFor(int codepoint)
    {
        if (_glyphs.TryGetValue(codepoint, out uint glyph))
        {
            return glyph;
        }

        glyph = _handle == 0 ? 0 : FontStack.fs_face_glyph(_handle, (uint)codepoint);
        _glyphs[codepoint] = glyph;
        return glyph;
    }

    public bool Has(int codepoint) => GlyphFor(codepoint) != 0;

    /// <summary>Whether this glyph paints in colour (and so goes to the colour atlas).</summary>
    public bool IsColorGlyph(uint glyph) => HasColor && _handle != 0 && FontStack.fs_face_glyph_is_color(_handle, glyph) != 0;

    internal bool TryGetSizeMetrics(float px, FsRenderFlags flags, out FsSizeMetrics metrics)
    {
        FsSizeMetrics m = default;
        bool ok = _handle != 0 && FontStack.fs_size_metrics_get(_handle, px, flags, &m) != 0;
        metrics = m;
        return ok;
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            FontStack.fs_face_close(_handle);
            _handle = 0;
        }
    }

    public override string ToString() => $"{Family} {Style} ({Path.GetFileName(Source)}#{Index})";

    private static string ReadName(nint handle, int which)
    {
        Span<byte> buffer = stackalloc byte[256];
        fixed (byte* p = buffer)
        {
            int n = FontStack.fs_face_name(handle, which, p, buffer.Length);
            return n <= 0 ? string.Empty : Encoding.UTF8.GetString(buffer[..Math.Min(n, buffer.Length)]);
        }
    }
}
