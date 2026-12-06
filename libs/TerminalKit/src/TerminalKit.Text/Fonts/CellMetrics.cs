namespace TerminalKit.Text.Fonts;

/// <summary>
/// The pixel grid of a font at one size, Ghostty-style: whole-pixel cells from the primary face's
/// hinted metrics, the baseline centred in any extra line gap, and decoration positions snapped to
/// whole pixels so lines stay sharp. Everything is measured from the cell's top edge, y down.
/// </summary>
public readonly record struct CellMetrics
{
    /// <summary>Requested font size in pixels (the em size).</summary>
    public float PixelSize { get; init; }

    public int CellWidth { get; init; }

    public int CellHeight { get; init; }

    /// <summary>Baseline, from the cell top.</summary>
    public int Baseline { get; init; }

    /// <summary>Ascender above the baseline and descender below it, in pixels (both positive).</summary>
    public float Ascender { get; init; }

    public float Descender { get; init; }

    /// <summary>Top of the underline stroke, from the cell top.</summary>
    public int UnderlineY { get; init; }

    public int UnderlineThickness { get; init; }

    /// <summary>Top of the strikethrough stroke, from the cell top.</summary>
    public int StrikethroughY { get; init; }

    public int StrikethroughThickness { get; init; }

    /// <summary>Top of the overline stroke (the cell top).</summary>
    public int OverlineY { get; init; }

    public int OverlineThickness { get; init; }

    /// <summary>Thickness of the bar cursor and hollow-cursor outline.</summary>
    public int CursorThickness { get; init; }

    /// <summary>Light box-drawing stroke (the sprite font's light line).</summary>
    public int BoxThickness { get; init; }

    public float CapHeight { get; init; }

    public float XHeight { get; init; }

    /// <summary>
    /// Derives the grid from a primary face's size metrics. <paramref name="cellWidthScale"/> and
    /// <paramref name="cellHeightScale"/> adjust spacing (1 = the font's own).
    /// </summary>
    internal static CellMetrics From(float px, in Native.FsSizeMetrics m, float cellWidthScale = 1f, float cellHeightScale = 1f)
    {
        float faceHeight = m.Ascender + m.Descender;
        float lineHeight = Math.Max(m.Height, faceHeight);
        int cellWidth = Math.Max(1, (int)MathF.Round(m.CellAdvance * cellWidthScale));
        int cellHeight = Math.Max(1, (int)MathF.Round(lineHeight * cellHeightScale));

        // Centre the face's ascender + descender in the cell: half the gap goes above.
        float halfGap = (cellHeight - faceHeight) / 2f;
        int baseline = (int)MathF.Round(halfGap + m.Ascender);
        baseline = Math.Clamp(baseline, 1, cellHeight);

        int underlineThickness = Math.Max(1, (int)MathF.Round(m.UnderlineThickness > 0 ? m.UnderlineThickness : px / 14f));
        // FreeType's underline position is the stroke's centre, negative below the baseline.
        float underlineCentre = m.UnderlinePosition != 0 ? -m.UnderlinePosition : px / 10f;
        int underlineY = (int)MathF.Round(baseline + underlineCentre - underlineThickness / 2f);
        underlineY = Math.Clamp(underlineY, 0, Math.Max(0, cellHeight - underlineThickness));

        int strikeThickness = Math.Max(1, (int)MathF.Round(m.StrikeoutThickness > 0 ? m.StrikeoutThickness : underlineThickness));
        float strikeCentre = m.StrikeoutPosition > 0
            ? m.StrikeoutPosition
            : (m.XHeight > 0 ? m.XHeight / 2f : m.Ascender * 0.3f);
        int strikeY = (int)MathF.Round(baseline - strikeCentre - strikeThickness / 2f);
        strikeY = Math.Clamp(strikeY, 0, Math.Max(0, cellHeight - strikeThickness));

        int box = Math.Max(1, (int)MathF.Round(underlineThickness * 1f));

        return new CellMetrics
        {
            PixelSize = px,
            CellWidth = cellWidth,
            CellHeight = cellHeight,
            Baseline = baseline,
            Ascender = m.Ascender,
            Descender = m.Descender,
            UnderlineY = underlineY,
            UnderlineThickness = underlineThickness,
            StrikethroughY = strikeY,
            StrikethroughThickness = strikeThickness,
            OverlineY = 0,
            OverlineThickness = underlineThickness,
            CursorThickness = Math.Max(1, underlineThickness),
            BoxThickness = box,
            CapHeight = m.CapHeight,
            XHeight = m.XHeight,
        };
    }
}
