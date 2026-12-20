namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The HUD's vertical set speed bar (docs/rovers/integration.md, "HUD") between screen rows <paramref name="Top"/> and
/// <paramref name="Bottom"/> (pixels, down positive): zero in the middle, +<paramref name="Range"/> m/s at the top,
/// -Range at the bottom. Game free.
/// </summary>
internal readonly record struct SpeedBar(float Top, float Bottom, float Range)
{
    /// <summary>A click this close to the middle, as a share of half the bar, sets zero.</summary>
    public const float ZeroSnap = 0.04f;

    public float Middle => 0.5f * (Top + Bottom);

    public float Half => 0.5f * (Bottom - Top);

    /// <summary>The row a speed is drawn at, clamped to the bar.</summary>
    public float RowOf(float speed)
    {
        if (!(Range > 0) || !float.IsFinite(speed)) return Middle;
        return Middle - Math.Clamp(speed / Range, -1, 1) * Half;
    }

    /// <summary>The speed a click or drag at row <paramref name="y"/> sets: clamped to the bar, zero near the notch.</summary>
    public float SpeedAt(float y)
    {
        if (!(Range > 0) || !(Half > 0) || !float.IsFinite(y)) return 0;
        float share = Math.Clamp((Middle - y) / Half, -1, 1);
        return MathF.Abs(share) <= ZeroSnap ? 0 : share * Range;
    }
}
