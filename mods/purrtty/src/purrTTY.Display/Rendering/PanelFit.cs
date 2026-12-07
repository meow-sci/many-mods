namespace purrTTY.Display.Rendering;

/// <summary>
/// How a terminal grid sits on an in-world panel: as large as fits with the font's proportions kept,
/// centred, the rest of the panel (bars on two sides) filled with the background. The grid's columns
/// and rows never depend on the panel or the camera, so the shell is never resized by this.
/// </summary>
public readonly record struct PanelFit
{
    /// <summary>The whole panel (a grid with the panel's own proportions, or no grid yet).</summary>
    public static readonly PanelFit Full = new() { ScaleX = 1f, ScaleY = 1f };

    /// <summary>Fraction of the panel's width the grid covers (1 when the grid is the wider shape).</summary>
    public float ScaleX { get; init; }

    /// <summary>Fraction of the panel's height the grid covers.</summary>
    public float ScaleY { get; init; }

    /// <summary>Grid pixels from each side edge of the grid to the panel's edge.</summary>
    public float PaddingX { get; init; }

    /// <summary>Grid pixels from the top and bottom edges of the grid to the panel's edge.</summary>
    public float PaddingY { get; init; }

    /// <summary>
    /// The number of rows that gives a <paramref name="cols"/>-column grid of
    /// <paramref name="cellWidth"/> x <paramref name="cellHeight"/> cells the panel's proportions, so it
    /// fills the panel with no bars (rounded, at least 1). 1 when any size is not positive.
    /// </summary>
    public static int RowsToFill(int cols, float cellWidth, float cellHeight, float panelWidth, float panelHeight)
    {
        if (cols <= 0 || !(cellWidth > 0f) || !(cellHeight > 0f) || !(panelWidth > 0f) || !(panelHeight > 0f))
        {
            return 1;
        }

        return Math.Max(1, (int)MathF.Round(cols * cellWidth * panelHeight / (panelWidth * cellHeight)));
    }

    /// <summary>
    /// The fit of a <paramref name="gridWidth"/> x <paramref name="gridHeight"/> (grid pixels) grid on a
    /// <paramref name="panelWidth"/> x <paramref name="panelHeight"/> panel (any one unit, e.g. metres).
    /// </summary>
    public static PanelFit Compute(float gridWidth, float gridHeight, float panelWidth, float panelHeight)
    {
        if (!(gridWidth > 0f) || !(gridHeight > 0f) || !(panelWidth > 0f) || !(panelHeight > 0f))
        {
            return Full;
        }

        float gridAspect = gridWidth / gridHeight;
        float panelAspect = panelWidth / panelHeight;
        float sx = 1f;
        float sy = 1f;
        if (gridAspect >= panelAspect)
        {
            sy = panelAspect / gridAspect;
        }
        else
        {
            sx = gridAspect / panelAspect;
        }

        return new PanelFit
        {
            ScaleX = sx,
            ScaleY = sy,
            PaddingX = 0.5f * (gridWidth / sx - gridWidth),
            PaddingY = 0.5f * (gridHeight / sy - gridHeight),
        };
    }

    /// <summary>
    /// Maps a point of the panel (UV 0..1, origin top-left, v down) to the grid's own UV; false when it
    /// falls on a bar beside the grid.
    /// </summary>
    public bool TryPanelToGrid(float panelU, float panelV, out float gridU, out float gridV)
    {
        float sx = ScaleX > 0f ? ScaleX : 1f;
        float sy = ScaleY > 0f ? ScaleY : 1f;
        gridU = (panelU - 0.5f * (1f - sx)) / sx;
        gridV = (panelV - 0.5f * (1f - sy)) / sy;
        return gridU >= 0f && gridU <= 1f && gridV >= 0f && gridV <= 1f;
    }
}
