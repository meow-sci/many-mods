using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace MeowSci.MagicLegs;

internal static class HudStyle
{
    internal static readonly ImColor8 Ink = new(250,252,255,255), Muted = new(203,215,225,255),
        Teal = new(99,233,209,255), Gold = new(255,210,90,255), Dim = new(162,172,181,165),
        Tile = new(255,255,255,24), Track = new(228,236,244,62);
    internal static void Text(ImDrawListPtr d, float2 center, float size, ImColor8 color, ImString text, float width)
    {
        var font = ImGui.GetFont();
        var extent = font.CalcTextSizeA(size, float.MaxValue, 0, text);
        if (extent.X > width)
        {
            size *= width/extent.X;
            extent = font.CalcTextSizeA(size, float.MaxValue, 0, text);
        }
        d.AddText(font, size, center - extent*.5f, color, text);
    }
}
