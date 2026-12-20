namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Shares the rover's electrical draw out to its motors' consumers (docs/rovers/integration.md, "Power"): what a
/// motor regenerates is taken off the draw of the others in the same frame, never below zero. Game free.
/// </summary>
internal static class PowerSplit
{
    /// <summary>
    /// <paramref name="watts"/> per motor as the solver reports them (negative while charging) become what each motor's
    /// consumer draws, W, in <paramref name="draw"/>; returns the total.
    /// </summary>
    public static float Share(ReadOnlySpan<float> watts, Span<float> draw)
    {
        float drawing = 0, net = 0;
        foreach (float w in watts)
        {
            if (!float.IsFinite(w)) continue;
            net += w;
            if (w > 0) drawing += w;
        }
        float total = MathF.Max(net, 0);
        float scale = drawing > 0 ? total / drawing : 0;
        for (int i = 0; i < watts.Length; i++)
            draw[i] = float.IsFinite(watts[i]) && watts[i] > 0 ? watts[i] * scale : 0;
        return total;
    }
}
