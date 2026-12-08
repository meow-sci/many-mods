using System.Runtime.InteropServices;

namespace TerminalKit.Text.Grid;

/// <summary>What a <see cref="GridInstance"/> draws (the low 4 bits of <see cref="GridInstance.Flags"/>).</summary>
public enum GridInstanceKind : uint
{
    /// <summary>A filled rectangle in <see cref="GridInstance.Color"/> (backgrounds, cursor, lines).</summary>
    Solid = 0,

    /// <summary>A coverage glyph from the R8 atlas, tinted with <see cref="GridInstance.Color"/>.</summary>
    Mask = 1,

    /// <summary>A premultiplied colour glyph from the RGBA8 atlas (emoji), modulated by Color's alpha.</summary>
    Color = 2,

    /// <summary>An hb-gpu outline at <see cref="GridInstance.Data"/>, tinted with Color (world text).</summary>
    Outline = 3,

    /// <summary>An hb-gpu colour paint at <see cref="GridInstance.Data"/>, Color is the foreground (world emoji).</summary>
    Paint = 4,

    /// <summary>A curly underline: a sine stroke across the quad, U0 = stroke thickness in pixels.</summary>
    Curly = 5,

    /// <summary>
    /// A kitty graphics image: <see cref="GridInstance.Data"/> is the image id, U0/V0..U1/V1 the
    /// normalised source rectangle, Color white times the opacity. Drawn with the image's own texture,
    /// so image instances always sit in their own <see cref="GridRun"/>.
    /// </summary>
    Image = 6,
}

/// <summary>Bit flags above the kind in <see cref="GridInstance.Flags"/>.</summary>
[Flags]
public enum GridInstanceFlags : uint
{
    None = 0,

    /// <summary>Colours are blended linear-corrected against <see cref="GridInstance.Bg"/> (Ghostty's
    /// <c>linear-corrected</c>): text keeps the weight it has on a gamma-blended canvas.</summary>
    LinearCorrect = 1u << 4,

    // 1u << 5 is free (it was a shader-side synthetic bold; hb-gpu outlines are now encoded bold).

    /// <summary>Do not clip to the grid's clip rect (cursor overhang).</summary>
    NoClip = 1u << 6,
}

/// <summary>
/// One quad of a terminal grid, 48 bytes, read per instance by the TerminalKit vertex shader (six
/// vertices, no vertex buffer for corners). Positions are grid pixels with the origin at the grid's
/// top-left and y down; the host's transform puts the grid on the screen or into the world.
/// </summary>
/// <remarks>
/// UV meaning depends on the kind: atlas texel coordinates (x0, y0, x1, y1) for <see cref="GridInstanceKind.Mask"/>
/// and <see cref="GridInstanceKind.Color"/>; the glyph's em-space coordinates of the quad corners (font
/// units, y up: U0/V0 at the top-left corner, U1/V1 at the bottom-right) for <see cref="GridInstanceKind.Outline"/>
/// and <see cref="GridInstanceKind.Paint"/>; the normalised source rectangle (0..1) for
/// <see cref="GridInstanceKind.Image"/>; free parameters for the rest.
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GridInstance
{
    public const int SizeInBytes = 48;

    public float X0;
    public float Y0;
    public float X1;
    public float Y1;
    public float U0;
    public float V0;
    public float U1;
    public float V1;

    /// <summary>Foreground (or fill) colour, sRGB RGBA8 packed as R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    public uint Color;

    /// <summary>The cell background under this quad (same packing), for linear-corrected blending.</summary>
    public uint Bg;

    /// <summary>hb-gpu: the glyph's texel offset in the <see cref="Gpu.GpuGlyphStore"/>; images: the image id; otherwise 0.</summary>
    public uint Data;

    /// <summary><see cref="GridInstanceKind"/> in bits 0-3, <see cref="GridInstanceFlags"/> above.</summary>
    public uint Flags;

    public static uint Pack(GridInstanceKind kind, GridInstanceFlags flags) => (uint)kind | (uint)flags;

    public static GridInstance Solid(float x0, float y0, float x1, float y1, uint color) => new()
    {
        X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Color = color, Bg = color, Flags = (uint)GridInstanceKind.Solid,
    };
}
