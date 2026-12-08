using TerminalKit.Model;

namespace purrTTY.Display.Rendering;

/// <summary>Packs theme colours into ImGui's ABGR <c>uint</c> (window chrome, overlays).</summary>
internal static class ImColors
{
    public static uint ToU32(RgbaColor c)
        => c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | ((uint)c.A << 24);
}
