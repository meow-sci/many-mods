using System.Runtime.InteropServices;
using Ghostty.Vt.Enums;

namespace Ghostty.Vt.Types;

/// <summary>
/// Matches native GhosttyStyleColor (libghostty-vt 1.0 ABI): a one-byte tag followed by the
/// three-byte value union (palette index, or r/g/b) = 4 bytes, align 1.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct StyleColor
{
    private byte _tag;
    private byte _v0; // palette index, or r
    private byte _v1; // g
    private byte _v2; // b

    public StyleColorTag Tag
    {
        readonly get => (StyleColorTag)_tag;
        set => _tag = (byte)value;
    }

    /// <summary>Palette index (valid when Tag == Palette).</summary>
    public readonly byte PaletteIndex => _v0;

    /// <summary>RGB color (valid when Tag == Rgb).</summary>
    public readonly ColorRgb Rgb => new() { R = _v0, G = _v1, B = _v2 };

    public static StyleColor None => default;

    public static StyleColor FromPalette(byte index) => new()
    {
        _tag = (byte)StyleColorTag.Palette,
        _v0 = index,
    };

    public static StyleColor FromRgb(byte r, byte g, byte b) => new()
    {
        _tag = (byte)StyleColorTag.Rgb,
        _v0 = r,
        _v1 = g,
        _v2 = b,
    };

    /// <summary>
    /// Resolves this StyleColor to a concrete RGB value using the given palette.
    /// Returns null when Tag is None (no color set).
    /// </summary>
    public readonly ColorRgb? Resolve(ColorRgb[] palette)
    {
        return Tag switch
        {
            StyleColorTag.Rgb => Rgb,
            StyleColorTag.Palette when PaletteIndex < palette.Length
                => palette[PaletteIndex],
            _ => null,
        };
    }

    /// <summary>
    /// Resolves this StyleColor to a concrete RGB value, falling back to
    /// <paramref name="defaultColor"/> when Tag is None or the palette index
    /// is out of range.
    /// </summary>
    public readonly ColorRgb Resolve(ColorRgb[] palette, ColorRgb defaultColor)
    {
        return Tag switch
        {
            StyleColorTag.Rgb => Rgb,
            StyleColorTag.Palette when PaletteIndex < palette.Length
                => palette[PaletteIndex],
            _ => defaultColor,
        };
    }
}
