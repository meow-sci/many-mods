using System.Runtime.InteropServices;
using Brutal.Numerics;
using Brutal.VulkanApi;

namespace TerminalKit.Brutal;

/// <summary>Where a grid draw lands, which decides its fixed-function state and output colour space.</summary>
public enum GridTargetKind
{
    /// <summary>
    /// A UI target (ImGui's scope): no depth test, colours in gamma space (unless the attachment is an
    /// <c>_SRGB</c> format, which encodes in hardware), blended like ImGui's straight alpha.
    /// </summary>
    Screen,

    /// <summary>A scene target: reverse-Z depth test (GreaterOrEqual) without depth write; linear colours.</summary>
    WorldDepthTested,

    /// <summary>A scene target, always on top (no depth test); linear colours.</summary>
    WorldOnTop,
}

/// <summary>Per-draw options.</summary>
[Flags]
public enum GridDrawFlags
{
    None = 0,

    /// <summary>
    /// Sample the bitmap atlases bilinearly. Implied for world targets; set it on screen when the grid
    /// is scaled (one grid pixel is not one framebuffer pixel), otherwise nearest is exact.
    /// </summary>
    BilinearAtlas = 1 << 0,
}

/// <summary>
/// The attachment formats and kind of the dynamic-rendering scope a draw is recorded into; the
/// pipeline cache is keyed on it. <see cref="DepthFormat"/> is <see cref="VkFormat.Undefined"/> when the
/// scope has no depth attachment.
/// </summary>
public readonly record struct GridDrawTarget(VkFormat ColorFormat, VkFormat DepthFormat, VkSampleCountFlags Samples, GridTargetKind Kind)
{
    /// <summary>
    /// True when the shader outputs linear colour: every world target, and screen targets whose colour
    /// attachment is an <c>_SRGB</c> format.
    /// </summary>
    public bool LinearOutput => Kind != GridTargetKind.Screen || IsSrgb(ColorFormat);

    public static GridDrawTarget Screen(VkFormat colorFormat, VkSampleCountFlags samples = VkSampleCountFlags._1Bit)
        => new(colorFormat, VkFormat.Undefined, samples, GridTargetKind.Screen);

    public static bool IsSrgb(VkFormat format) => format switch
    {
        VkFormat.R8G8B8A8SRGB or VkFormat.B8G8R8A8SRGB or VkFormat.A8B8G8R8SRGBPack32 or VkFormat.R8G8B8SRGB
            or VkFormat.B8G8R8SRGB => true,
        _ => false,
    };
}

/// <summary>Push constants of the grid pipeline (112 bytes; Vulkan guarantees 128), both stages.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct GridPushConstants
{
    /// <summary>Grid pixels to clip space, row-vector convention (v * M) like every BRUTAL matrix.</summary>
    public float4x4 Transform;

    /// <summary>Clip rect in grid pixels (x0, y0, x1, y1).</summary>
    public float4 Clip;

    /// <summary>
    /// x: brightness multiplier (linear output only; display-linear, before the output LUT, when
    /// <see cref="ModeOutputLut"/> is set); yzw reserved.
    /// </summary>
    public float4 Params;

    /// <summary>Bit 0 linear output, bit 1 bilinear atlas sampling, bit 2 scene output LUT.</summary>
    public uint Mode;

    public uint MaskAtlasWidth;
    public uint ColorAtlasWidth;

    /// <summary>Entries of the scene output LUT (set 0, binding 3); 0 when there is none.</summary>
    public uint OutputLutSize;

    public const uint ModeLinearOutput = 1u;
    public const uint ModeBilinear = 2u;
    public const uint ModeOutputLut = 4u;
}
