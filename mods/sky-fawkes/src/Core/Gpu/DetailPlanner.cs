using SkyFawkes.Settings;

namespace SkyFawkes.Gpu;

/// <summary>What the planner knows about one craft, and the box it answers with.</summary>
public struct DetailRequest
{
    /// <summary>The body's radius on the screen, in pixels of the view that shows it largest.</summary>
    public float Pixels;

    /// <summary>Cells across the craft's box now; 0 when it has none.</summary>
    public int Current;

    /// <summary>Cells across the box it gets; 0 for none.</summary>
    public int Cells;
}

/// <summary>
/// Chooses the size of every craft's box. The gas a box holds decides the shape of the glow and where the streamers
/// run, and a coarser box gives another shape. So a craft has the same box from as near as the camera gets to as far as
/// it can still be made out, the largest the quality allows: what gets cheaper with the distance is the drawing, never
/// the gas. Only a craft that is no more than a streak has the smallest box. All boxes together must fit a budget, which
/// the largest craft on the screen draw on first. Solving costs the fourth power of the cells across (their number,
/// times the steps the gas needs to cross them), so the smallest box is nearly free: every craft keeps one, however
/// many there are, up to <see cref="MaxCraft"/>.
/// </summary>
public static class DetailPlanner
{
    /// <summary>Cells across the boxes to choose from; each is twice as long as it is wide.</summary>
    public static ReadOnlySpan<int> Tiers => [32, 48, 64, 96, 128];

    public const int MaxCraft = 64;

    /// <summary>The size whose cost counts as 1.</summary>
    public const int UnitCells = 96;

    /// <summary>Below this many pixels of body radius a craft is a streak a few pixels wide, in which no shape can be
    /// told: it has the smallest box.</summary>
    public const float StreakPixels = 3f;

    /// <summary>A streak gets the full box again only once it is this much larger than <see cref="StreakPixels"/>, so
    /// that a craft at that size does not switch back and forth.</summary>
    public const float Reluctance = 1.4f;

    /// <summary>A craft smaller than this on the screen gets nothing.</summary>
    public const float LeastPixels = 0.2f;

    /// <summary>The longest a step of the march through the box gets, in steps of the quality.</summary>
    public const float MostStride = 8f;

    /// <summary>How much longer a step of the march through the box is for a craft whose cells are finer than the
    /// pixels it is marched into, which are two of the view's across: a step a pixel, as a near craft has a step a
    /// cell. What a far craft saves is steps, not cells. 1 while a cell covers such a pixel or more.</summary>
    /// <param name="radius">The body's radius in cells.</param>
    /// <param name="pixels">The body's radius in pixels of the view.</param>
    public static float Stride(float radius, float pixels) => Math.Clamp(2f * radius / MathF.Max(pixels, 1e-3f), 1f, MostStride);

    /// <summary>The cost of solving a box, in those of a <see cref="UnitCells"/> box.</summary>
    public static float Cost(int cells)
    {
        float x = cells / (float)UnitCells;
        return x * x * x * x;
    }

    /// <summary>Steps a frame (at 60 a second) that carry the gas across a box in the same time whatever its size.</summary>
    public static float StepsPerFrame(int cells) => 6f * cells / UnitCells;

    /// <summary>The size a craft would get on its own: the same at every distance from which it can be made out.</summary>
    /// <param name="detail">Scales the cells of the full box; it never gets above <paramref name="most"/>.</param>
    public static int Wanted(float pixels, int current, int most, float detail)
    {
        if (!(pixels >= LeastPixels)) return 0;
        int full = Fit(most * detail, most), least = Tiers[0];
        float edge = current == least && full > least ? StreakPixels * Reluctance : StreakPixels;
        return pixels >= edge ? full : least;
    }

    /// <summary>Fills in <see cref="DetailRequest.Cells"/> of every request.</summary>
    /// <param name="order">Scratch of the requests' length: their indices, largest on the screen first, when done.</param>
    public static void Plan(Span<DetailRequest> requests, Span<int> order, in QualityProfile quality, float detail)
    {
        int count = requests.Length;
        for (int i = 0; i < count; i++)
        {
            // Insertion sort: a few dozen craft at most, and nearly in order from one frame to the next.
            int at = i;
            for (; at > 0 && requests[order[at - 1]].Pixels < requests[i].Pixels; at--) order[at] = order[at - 1];
            order[at] = i;
        }

        float left = quality.Budget;
        for (int k = 0; k < count; k++)
        {
            ref DetailRequest r = ref requests[order[k]];
            int cells = k < MaxCraft ? Wanted(r.Pixels, r.Current, quality.MaxCells, detail) : 0;
            // The first always gets its box, the smallest size always fits.
            while (k > 0 && cells > Tiers[0] && Cost(cells) > left) cells = Below(cells);
            left -= Cost(cells);
            r.Cells = cells;
        }
    }

    private static int Fit(float needed, int most)
    {
        int best = Tiers[0];
        foreach (int tier in Tiers)
        {
            if (tier > most) break;
            best = tier;
            if (tier >= needed) break;
        }

        return best;
    }

    /// <summary>The next smaller size, or the smallest.</summary>
    public static int Below(int cells)
    {
        int below = Tiers[0];
        foreach (int tier in Tiers)
        {
            if (tier >= cells) break;
            below = tier;
        }

        return below;
    }
}
