using System.Text;
using TerminalKit.Text.Native;

namespace TerminalKit.Text.Fonts;

/// <summary>Style slot of a family: matches the bold/italic bits of a cell.</summary>
public enum FontStyle
{
    Regular = 0,
    Bold = 1,
    Italic = 2,
    BoldItalic = 3,
}

/// <summary>A registered family: up to four real faces; missing ones are synthesized from Regular.</summary>
public sealed class FontFamily
{
    internal readonly string?[] Paths = new string?[4];
    internal readonly FontFace?[] Faces = new FontFace?[4];
    internal bool Loaded;

    internal FontFamily(string name) => Name = name;

    public string Name { get; }

    /// <summary>Whether the family ships a real face for <paramref name="style"/> (else it is synthesized).</summary>
    public bool HasRealStyle(FontStyle style) => Paths[(int)style] != null;
}

/// <summary>
/// Opens and owns font faces for one thread (the render thread): the bundled terminal families,
/// the bundled fallbacks (colour emoji, symbols) and system fonts found by
/// <see cref="SystemFontFallback"/>. Faces are opened lazily and never closed before the library
/// is disposed, so <see cref="FontFace.Id"/> stays a stable cache-key component.
/// </summary>
public sealed unsafe class FontLibrary : IDisposable
{
    private readonly Dictionary<string, FontFamily> _families = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FontFace?> _faces = new() { null }; // id 0 = none
    private readonly Dictionary<string, FontFace> _byPath = new(StringComparer.Ordinal);
    private readonly List<FontFace> _fallbacks = new();
    private readonly List<string> _familyOrder = new();
    private nint _ctx;

    public FontLibrary()
    {
        _ctx = FontStack.fs_ctx_create();
        if (_ctx == 0)
        {
            throw new InvalidOperationException("fontstack: could not create a FreeType context");
        }
    }

    /// <summary>Set by the host: finds fonts for codepoints nothing bundled covers (optional).</summary>
    public SystemFontFallback? System { get; set; }

    /// <summary>Bumped whenever a new fallback face joins, so renderers re-resolve cached cells.</summary>
    public int Generation { get; private set; }

    public IReadOnlyList<string> FamilyNames => _familyOrder;

    public IReadOnlyList<FontFace> Fallbacks => _fallbacks;

    internal nint Context => _ctx;

    public static string NativeVersion
    {
        get
        {
            int ft = FontStack.fs_freetype_version();
            return $"{FontStack.Utf8(FontStack.fs_version())}, FreeType {ft / 10000}.{ft / 100 % 100}.{ft % 100}, HarfBuzz {FontStack.Utf8(FontStack.fs_harfbuzz_version())}";
        }
    }

    public FontFace? FaceById(int id) => (uint)id < (uint)_faces.Count ? _faces[id] : null;

    /// <summary>Registers a family by file paths; faces open on first use. Missing styles are synthesized.</summary>
    public FontFamily RegisterFamily(string name, string regular, string? bold = null, string? italic = null, string? boldItalic = null)
    {
        var family = new FontFamily(name);
        family.Paths[(int)FontStyle.Regular] = regular;
        family.Paths[(int)FontStyle.Bold] = bold;
        family.Paths[(int)FontStyle.Italic] = italic;
        family.Paths[(int)FontStyle.BoldItalic] = boldItalic;
        if (!_families.ContainsKey(name))
        {
            _familyOrder.Add(name);
        }

        _families[name] = family;
        return family;
    }

    public FontFamily? GetFamily(string? name)
    {
        if (name != null && _families.TryGetValue(name, out var family))
        {
            return family;
        }

        return _familyOrder.Count > 0 ? _families[_familyOrder[0]] : null;
    }

    /// <summary>The face for a style slot, opening it on first use; null only if Regular cannot open.</summary>
    public FontFace? FamilyFace(FontFamily family, FontStyle style)
    {
        if (!family.Loaded)
        {
            for (int i = 0; i < 4; i++)
            {
                string? path = family.Paths[i];
                if (path != null)
                {
                    family.Faces[i] = Open(path, 0, copyIntoMemory: true);
                }
            }

            family.Loaded = true;
        }

        return family.Faces[(int)style] ?? family.Faces[(int)FontStyle.Regular];
    }

    /// <summary>Adds a bundled fallback face (searched in the order added, before system fonts).</summary>
    public FontFace? AddFallback(string path, int index = 0)
    {
        var face = Open(path, index, copyIntoMemory: false);
        if (face != null && !_fallbacks.Contains(face))
        {
            _fallbacks.Add(face);
            Generation++;
        }

        return face;
    }

    /// <summary>
    /// Opens (or returns the already opened) face. Bundled terminal fonts are copied into memory
    /// (a few hundred KB each); large fallback files are streamed from disk.
    /// </summary>
    public FontFace? Open(string path, int index, bool copyIntoMemory)
    {
        string key = index == 0 ? path : path + "#" + index;
        if (_byPath.TryGetValue(key, out var existing))
        {
            return existing;
        }

        nint handle;
        if (copyIntoMemory)
        {
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }

            fixed (byte* p = data)
            {
                handle = FontStack.fs_face_open(_ctx, p, data.Length, index);
            }
        }
        else
        {
            handle = OpenFileHandle(_ctx, path, index);
        }

        if (handle == 0)
        {
            return null;
        }

        var face = new FontFace(_faces.Count, handle, path, index);
        _faces.Add(face);
        _byPath[key] = face;
        return face;
    }

    /// <summary>
    /// Opens a system font that <see cref="SystemFontFallback"/> found and appends it to the fallback
    /// chain (bumping <see cref="Generation"/> the first time), so later lookups find it directly.
    /// </summary>
    public FontFace? AddSystemFace(string path, int index)
    {
        var face = Open(path, index, copyIntoMemory: false);
        if (face != null && !_fallbacks.Contains(face))
        {
            _fallbacks.Add(face);
            Generation++;
        }

        return face;
    }

    /// <summary>Lets a host bump <see cref="Generation"/> when discovery results arrive.</summary>
    public void NotifyFallbacksChanged() => Generation++;

    internal static nint OpenFileHandle(nint ctx, string path, int index)
    {
        int max = Encoding.UTF8.GetMaxByteCount(path.Length) + 1;
        byte[] utf8 = new byte[max];
        int n = Encoding.UTF8.GetBytes(path, 0, path.Length, utf8, 0);
        utf8[n] = 0;
        fixed (byte* p = utf8)
        {
            return FontStack.fs_face_open_file(ctx, p, index);
        }
    }

    public void Dispose()
    {
        foreach (var face in _faces)
        {
            face?.Dispose();
        }

        _faces.Clear();
        _byPath.Clear();
        _fallbacks.Clear();
        if (_ctx != 0)
        {
            FontStack.fs_ctx_destroy(_ctx);
            _ctx = 0;
        }
    }
}
