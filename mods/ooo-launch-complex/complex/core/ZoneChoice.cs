using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>
/// Which launch pads get one of the game's few ground clutter exclusion zones (docs/complex/integration.md, "Where it
/// stands"): the ones nearest a point. Allocates nothing, so it can run while the game draws.
/// </summary>
public static class ZoneChoice
{
    /// <summary>
    /// Writes into <paramref name="chosen"/> the indices of the <c>chosen.Length</c> smallest distances, or of all of them
    /// when there are fewer, in list order. Equal distances keep the list order; NaN counts as farthest. Returns the count.
    /// </summary>
    public static int Nearest(ReadOnlySpan<double> distances, Span<int> chosen)
    {
        int count = Math.Min(distances.Length, chosen.Length);
        // Selection by rank: an entry is in when fewer than `count` entries come before it (nearer, or as near and earlier).
        int written = 0;
        for (int i = 0; i < distances.Length && written < count; i++)
        {
            int ahead = 0;
            for (int j = 0; j < distances.Length && ahead < count; j++)
                if (j != i && Before(distances[j], j, distances[i], i)) ahead++;
            if (ahead < count) chosen[written++] = i;
        }
        return written;
    }

    /// <summary>Whether two choices name the same entries in the same order.</summary>
    public static bool Same(ReadOnlySpan<int> a, ReadOnlySpan<int> b) => a.SequenceEqual(b);

    private static bool Before(double a, int ia, double b, int ib)
    {
        bool aNaN = double.IsNaN(a), bNaN = double.IsNaN(b);
        if (aNaN || bNaN) return !aNaN && bNaN || aNaN && bNaN && ia < ib;
        return a < b || a == b && ia < ib;
    }
}
