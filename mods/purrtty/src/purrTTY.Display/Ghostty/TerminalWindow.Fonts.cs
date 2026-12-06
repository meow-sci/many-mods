using Brutal.ImGuiApi;
using purrTTY.Display.Rendering;
using TerminalKit.Text.Fonts;

namespace purrTTY.Display.Ghostty;

// Font options and cell metrics. The grid is built in framebuffer pixels (the font size times
// ImGui's framebuffer scale) so text is rasterized for the real pixels; ImGui layout, input and the
// grid snap work in ImGui's logical units, so the cell size here is the pixel cell divided by
// the scale.
public sealed partial class TerminalWindow
{
    private FontSetOptions? _fontOptions;
    private string? _fontFamilyKey;
    private float _fontSizeKey;
    private float _fontScaleKey;

    private FontSetOptions UpdateFontMetrics(float fontSize)
    {
        float scale = ImGui.GetIO().DisplayFramebufferScale.X;
        if (!(scale > 0f))
        {
            scale = 1f;
        }

        if (_fontOptions != null && _fontFamilyKey == Settings.FontFamily && _fontSizeKey == fontSize && _fontScaleKey == scale)
        {
            return _fontOptions;
        }

        var options = TerminalText.Options(Settings.FontFamily, fontSize * scale);
        var (width, height) = TerminalGridView.CellSize(options);
        _cellWidth = width / scale;
        _cellHeight = height / scale;
        _fontOptions = options;
        _fontFamilyKey = Settings.FontFamily;
        _fontSizeKey = fontSize;
        _fontScaleKey = scale;
        return options;
    }
}
