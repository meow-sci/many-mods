using System.Runtime.InteropServices;

namespace Ghostty.Vt.Types;

/// <summary>
/// Matches native GhosttyStyle (libghostty-vt 1.0 ABI, 16 bytes, align 2):
/// fg_color(4) + bg_color(4) + underline_color(4) + flags(u16) + reserved(u16).
/// The on/off attributes are bits 0..7 of <c>flags</c>; bits 8..10 hold the underline style
/// (a GhosttySgrUnderline value, 0 = none). There is no leading size field: the struct is
/// fixed by the stable ABI.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct Style
{
    private const ushort FlagBold = 1 << 0;
    private const ushort FlagItalic = 1 << 1;
    private const ushort FlagFaint = 1 << 2;
    private const ushort FlagBlink = 1 << 3;
    private const ushort FlagInverse = 1 << 4;
    private const ushort FlagInvisible = 1 << 5;
    private const ushort FlagStrikethrough = 1 << 6;
    private const ushort FlagOverline = 1 << 7;
    private const int UnderlineShift = 8;
    private const ushort UnderlineMask = 0x7 << UnderlineShift;

    public StyleColor FgColor;        // 4 bytes
    public StyleColor BgColor;        // 4 bytes
    public StyleColor UnderlineColor; // 4 bytes

    /// <summary>Raw GhosttyStyleFlags.</summary>
    public ushort Flags;
    private ushort _reserved;

    public bool Bold { readonly get => Has(FlagBold); set => Set(FlagBold, value); }
    public bool Italic { readonly get => Has(FlagItalic); set => Set(FlagItalic, value); }
    public bool Faint { readonly get => Has(FlagFaint); set => Set(FlagFaint, value); }
    public bool Blink { readonly get => Has(FlagBlink); set => Set(FlagBlink, value); }
    public bool Inverse { readonly get => Has(FlagInverse); set => Set(FlagInverse, value); }
    public bool Invisible { readonly get => Has(FlagInvisible); set => Set(FlagInvisible, value); }
    public bool Strikethrough { readonly get => Has(FlagStrikethrough); set => Set(FlagStrikethrough, value); }
    public bool Overline { readonly get => Has(FlagOverline); set => Set(FlagOverline, value); }

    /// <summary>Underline style (GhosttySgrUnderline: 0 none, 1 single, 2 double, 3 curly, 4 dotted, 5 dashed).</summary>
    public int Underline
    {
        readonly get => (Flags & UnderlineMask) >> UnderlineShift;
        set => Flags = (ushort)((Flags & ~UnderlineMask) | ((value << UnderlineShift) & UnderlineMask));
    }

    // Keep legacy property names working
    public bool Dim { readonly get => Faint; set => Faint = value; }

    private readonly bool Has(ushort flag) => (Flags & flag) != 0;

    private void Set(ushort flag, bool on) => Flags = on ? (ushort)(Flags | flag) : (ushort)(Flags & ~flag);
}
