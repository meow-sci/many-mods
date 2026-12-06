namespace TerminalKit.Text.Sprites;

/// <summary>
/// Receives the vector outline of a sprite glyph.
/// </summary>
/// <remarks>
/// Coordinates are cell-local: origin at the top-left of the cell, y down, in the units of the
/// <see cref="SpriteMetrics"/> the glyph was drawn with (pixels for the screen). Every contour is
/// closed (<see cref="Close"/> always follows the last segment) and the outline is meant to be
/// filled with the <b>non-zero winding</b> rule: overlapping contours of the same glyph never cancel,
/// holes (the inside of a ring) are contours of the opposite direction.
/// <para>
/// Use a <c>struct</c> implementation with <see cref="SpriteFont.Draw{TSink}"/> so the calls are
/// devirtualized.
/// </para>
/// </remarks>
public interface IPathSink
{
    /// <summary>Starts a new contour at (x, y).</summary>
    void MoveTo(float x, float y);

    /// <summary>Straight segment to (x, y).</summary>
    void LineTo(float x, float y);

    /// <summary>Quadratic Bézier segment with control point (cx, cy) to (x, y).</summary>
    void QuadTo(float cx, float cy, float x, float y);

    /// <summary>Cubic Bézier segment with control points (c1x, c1y), (c2x, c2y) to (x, y).</summary>
    void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y);

    /// <summary>Closes the current contour back to its start point.</summary>
    void Close();
}
