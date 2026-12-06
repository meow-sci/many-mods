namespace TerminalKit.Text.Sprites;

/// <summary>
/// The cell geometry sprite glyphs are drawn for (Ghostty's <c>font.Metrics</c> subset the sprite
/// face uses).
/// </summary>
/// <param name="CellWidth">Cell width in pixels (or pixel-like units when not snapping).</param>
/// <param name="CellHeight">Cell height.</param>
/// <param name="Baseline">Distance from the top of the cell to the baseline. Kept for consumers; the
/// sprite glyphs themselves are cell-relative and do not use it.</param>
/// <param name="LightThickness">Thickness of a light line (Ghostty's <c>box_thickness</c>).</param>
/// <param name="HeavyThickness">Thickness of a heavy line (twice the light thickness in Ghostty).</param>
/// <param name="PixelSnap">
/// When true, every edge and line position is computed with Ghostty's integer arithmetic so it lands
/// on whole pixels (a light horizontal line is exactly <see cref="LightThickness"/> whole pixels tall
/// and lines of adjacent cells meet exactly). The cell size and thicknesses must then be whole
/// numbers (<see cref="ForCell(float, float, float, bool)"/> rounds them). When false the same
/// proportions are used in continuous coordinates, for consumers that scale the outline (in-world
/// text). Use pixel-like units even then (the metrics of a nominal on-screen size): a few Ghostty
/// constants are in pixels (the preferred dash gap of 4, the minimum separated-block gap of 1).
/// </param>
public readonly record struct SpriteMetrics(
    float CellWidth,
    float CellHeight,
    float Baseline,
    float LightThickness,
    float HeavyThickness,
    bool PixelSnap)
{
    /// <summary>
    /// The fraction of the cell height used as an estimate of the font's underline thickness when the
    /// real one is not known (a typical monospace underline is ~0.05 em and a cell ~1.25 em tall).
    /// </summary>
    public const float EstimatedUnderlineFraction = 0.04f;

    /// <summary>
    /// Metrics for a cell, with the line thickness estimated from the cell height
    /// (<see cref="EstimatedUnderlineFraction"/>). Prefer the overload taking the font's underline
    /// thickness when it is known.
    /// </summary>
    public static SpriteMetrics ForCell(float cellWidth, float cellHeight, float baseline, bool pixelSnap) =>
        ForCell(cellWidth, cellHeight, baseline, cellHeight * EstimatedUnderlineFraction, pixelSnap);

    /// <summary>
    /// Metrics for a cell, deriving the thicknesses the way Ghostty does: the light (box) thickness is
    /// the font's underline thickness, rounded up to whole pixels with a minimum of one when snapping
    /// (<c>@max(1, @ceil(underline_thickness))</c>), and heavy is twice light.
    /// </summary>
    public static SpriteMetrics ForCell(float cellWidth, float cellHeight, float baseline, float underlineThickness, bool pixelSnap)
    {
        if (pixelSnap)
        {
            float w = MathF.Max(1f, MathF.Round(cellWidth, MidpointRounding.AwayFromZero));
            float h = MathF.Max(1f, MathF.Round(cellHeight, MidpointRounding.AwayFromZero));
            // The small bias keeps a value like 1.0000001 (float noise) from rounding up to 2.
            float light = MathF.Max(1f, MathF.Ceiling(underlineThickness - 1e-3f));
            return new SpriteMetrics(w, h, MathF.Round(baseline, MidpointRounding.AwayFromZero), light, light * 2f, true);
        }

        float t = MathF.Max(underlineThickness, 1e-3f);
        return new SpriteMetrics(cellWidth, cellHeight, baseline, t, t * 2f, false);
    }
}
