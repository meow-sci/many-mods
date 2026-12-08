using TerminalKit.Model;

namespace TerminalKit.Text.Grid;

/// <summary>Per-frame appearance inputs of a grid that are not part of the terminal frame.</summary>
public readonly record struct GridStyle
{
    public GridStyle()
    {
    }

    /// <summary>Multiplies the alpha of text, decorations and the cursor.</summary>
    public float ForegroundOpacity { get; init; } = 1f;

    /// <summary>Multiplies the alpha of cell backgrounds (and of the default fill).</summary>
    public float BackgroundOpacity { get; init; } = 1f;

    /// <summary>Composited over selected cells (its own alpha decides how strongly).</summary>
    public RgbaColor SelectionColor { get; init; } = new(80, 120, 200, 110);

    /// <summary>The cursor's blink phase: false hides a blinking cursor this frame.</summary>
    public bool CursorBlinkOn { get; init; } = true;

    /// <summary>Unfocused grids show a steady hollow box cursor.</summary>
    public bool Focused { get; init; } = true;

    /// <summary>Mark text for linear-corrected blending (for linear / sRGB render targets).</summary>
    public bool LinearCorrect { get; init; }

    /// <summary>Draw the default background over the whole grid first (panels with no window behind).</summary>
    public bool FillBackground { get; init; }

    /// <summary>Alpha multiplier of the <see cref="FillBackground"/> fill (cell backgrounds use <see cref="BackgroundOpacity"/>).</summary>
    public float FillOpacity { get; init; } = 1f;

    /// <summary>
    /// Grid pixels the <see cref="FillBackground"/> fill extends past the left and right edges (it is
    /// then not clipped): a panel that letterboxes its grid fills the bars with the background.
    /// </summary>
    public float FillPaddingX { get; init; }

    /// <summary>Grid pixels the fill extends past the top and bottom edges (see <see cref="FillPaddingX"/>).</summary>
    public float FillPaddingY { get; init; }

    /// <summary>Draw programming ligatures when the font has them.</summary>
    public bool Ligatures { get; init; } = true;
}
