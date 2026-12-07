using Brutal.ImGuiApi;
using purrTTY.Display.Rendering;
using TerminalKit.Text.Fonts;

namespace purrTTY.Display.Ghostty;

// Font options and cell metrics. The grid is built in framebuffer pixels (the font size times the
// framebuffer scale of the window's viewport) so text is rasterized for the real pixels; ImGui
// layout, input and the grid snap work in ImGui's logical units, so the cell size here is the pixel
// cell divided by the scale. The metrics are needed before ImGui.Begin (size constraints), so the
// viewport's scale is the one seen after the previous frame's Begin: a window moved to a monitor
// with another scale is re-rasterized one frame later.
public sealed partial class TerminalWindow
{
    private FontSetOptions? _fontOptions;
    private string? _fontFamilyKey;
    private float _fontSizeKey;
    private float _fontScaleKey;
    private float _viewportScale;

    // The cell in framebuffer (physical) pixels: what the terminal reports to programs (PTY winsize,
    // CSI 14t/16t) and what mouse pixel reports use, so an image a program sizes in pixels matches
    // the grid 1:1 on a Retina display instead of at half resolution.
    private int _cellPxW = 8;
    private int _cellPxH = 16;

    /// <summary>Call right after ImGui.Begin: remembers the framebuffer scale of the window's viewport.</summary>
    private void TrackViewportScale()
    {
        float scale = ImGui.GetWindowViewport().FramebufferScale.X;
        if (scale > 0f)
        {
            _viewportScale = scale;
        }
    }

    private FontSetOptions UpdateFontMetrics(float fontSize)
    {
        float scale = _viewportScale > 0f ? _viewportScale : ImGui.GetIO().DisplayFramebufferScale.X;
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
        _cellPxW = Math.Max(1, width);
        _cellPxH = Math.Max(1, height);
        _fontOptions = options;
        _fontFamilyKey = Settings.FontFamily;
        _fontSizeKey = fontSize;
        _fontScaleKey = scale;
        return options;
    }
}
