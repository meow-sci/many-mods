using System.Numerics;
using SkyFawkes.Settings;

namespace SkyFawkes.Gpu;

/// <summary>What the planner knows about one craft, and the box it answers with.</summary>
public struct DetailRequest
{
    /// <summary>The body's radius on the screen, in pixels of the view that shows it largest.</summary>
    public float Pixels;

    /// <summary>Cells across the craft's box now; 0 when it has none.</summary>
    public int Current;

    /// <summary>How much faster than usual its gas is to be solved (<see cref="Haste.Pace"/>). Less than 1 counts as 1.</summary>
    public float Pace;

    /// <summary>Cells across the box it gets; 0 for none.</summary>
    public int Cells;

    /// <summary>The pace it gets: the one asked for unless too many craft turn at once.</summary>
    public float PaceGiven;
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

    /// <summary>The smallest boxes are outside the budget at the usual pace. What they cost beyond that when their craft
    /// tumble comes out of an allowance of its own, this share of the budget on top of it: for Medium enough for twenty
    /// of them at 5 times the usual pace, for Low for four.</summary>
    public const float SmallestShare = 0.5f;

    /// <summary>How far over the cost of its full box a craft that turns may go before it gets a smaller one, and how
    /// far under that limit it has to be again to get the larger one back.</summary>
    public const float MostOver = 1.5f, BackAt = 1.2f;

    /// <summary>A craft that has one of the larger boxes keeps it until another is this much larger on the screen: a
    /// tumbling craft shows its side and its end by turns, and several alike would pass the boxes round.</summary>
    public const float HoldsBox = 1.6f;

    /// <summary>The longest a step of the march through the box gets, in steps of the quality.</summary>
    public const float MostStride = 8f;

    /// <summary>How much longer a step of the march through the box is for a craft whose cells are finer than the
    /// pixels it is marched into, which are two of the view's across: a step a pixel, as a near craft has a step a
    /// cell. What a far craft saves is steps, not cells. 1 while a cell covers such a pixel or more.</summary>
    /// <param name="radius">The body's radius in cells.</param>
    /// <param name="pixels">The body's radius in pixels of the view.</param>
    public static float Stride(float radius, float pixels) => Math.Clamp(2f * radius / MathF.Max(pixels, 1e-3f), 1f, MostStride);

    /// <summary>Pixels of the march that a cell of a copy of the field may cover (<see cref="Copies"/>). At 1 the
    /// drawing loses nothing a pixel could show. At 1.45 the capsule at 12 radii would be drawn from the half-size
    /// copy already, for 0.1 ms less from the side, with the streaks on its hull a little softer.</summary>
    public const float CopyPixels = 1f;

    /// <summary>How much of a craft's glow is read from the copies of its field at half (X) and at a quarter (Y) of
    /// the cells across, 0 to 1. A copy is used alone once its cells are no larger than the pixels the glow is marched
    /// into, and comes in over the tenth of the way before that, so that nothing changes at one distance. A step
    /// through the full field would then pass over two cells and more and read one place in them, which shows as
    /// grain and costs a read of a texture too large for the card's cache; the copy holds their mean.</summary>
    /// <param name="stride">What <see cref="Stride"/> gave: cells of the field a pixel of the march.</param>
    public static Vector2 Copies(float stride) => new(Ramp(stride * CopyPixels / 2f), Ramp(stride * CopyPixels / 4f));

    /// <summary>Cells a step of the march is long: the quality's step times the cells a pixel of the march, but no
    /// longer than a cell of the quarter-size copy once that is read. The hot layer on a heat shield is a cell or two
    /// thick; steps longer than the cells they read hit or miss it from one pixel to the next, which showed as a
    /// checked pattern on the shield of a craft far away. From 5 cells a pixel on, a body radius under 10 pixels
    /// for the capsule, the step grows back to the full one at <see cref="MostStride"/>: a shield of a few pixels
    /// shows no pattern, and the steps of a craft that small are all its cost.</summary>
    /// <param name="step">The quality's step in cells.</param>
    public static float Step(float step, float stride, Vector2 copies)
    {
        float cells = step * MathF.Max(stride, MathF.Max(2f * copies.X, 4f * copies.Y));
        float most = 4f + (step * MostStride - 4f) * Math.Clamp((stride - 5f) / (MostStride - 5f), 0f, 1f);
        return cells + (MathF.Min(cells, MathF.Max(most, 4f)) - cells) * copies.Y;
    }

    private static float Ramp(float x)
    {
        float t = Math.Clamp((x - 0.9f) / 0.1f, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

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

    /// <summary>The size of the box of a craft whose gas is solved faster than usual: the largest that costs little more
    /// than the full one does at the usual pace. The gas crosses a box of 64 cells five times as fast as one of 96 for
    /// the same cost.</summary>
    /// <param name="current">Cells across its box now.</param>
    public static int Hurried(int full, int current, float pace)
    {
        int cells = full;
        while (cells > Tiers[0] && Cost(cells) * pace > Cost(full) * (cells <= current || pace <= 1f ? MostOver : BackAt)) cells = Below(cells);
        return cells;
    }

    /// <summary>What a box takes of the budget. For a craft that turns it is the most the box may come to cost, not what
    /// it costs at the pace of the moment: that goes up and down with every turn, and what it left over would give the
    /// next craft another box several times a second.</summary>
    private static float Share(int cells, int full, bool hurried) => hurried ? MathF.Min(Cost(cells) * Haste.Most, Cost(full)) : Cost(cells);

    private static float Standing(in DetailRequest r) => r.Current > Tiers[0] ? r.Pixels * HoldsBox : r.Pixels;

    /// <summary>Fills in <see cref="DetailRequest.Cells"/> and <see cref="DetailRequest.PaceGiven"/> of every request.</summary>
    /// <param name="order">Scratch of the requests' length: their indices, largest on the screen first
    /// (<see cref="HoldsBox"/>), when done.</param>
    public static void Plan(Span<DetailRequest> requests, Span<int> order, in QualityProfile quality, float detail)
    {
        int count = requests.Length;
        for (int i = 0; i < count; i++)
        {
            // Insertion sort: a few dozen craft at most, and nearly in order from one frame to the next.
            int at = i;
            for (; at > 0 && Standing(in requests[order[at - 1]]) < Standing(in requests[i]); at--) order[at] = order[at - 1];
            order[at] = i;
        }

        float left = quality.Budget, smallest = SmallestShare * quality.Budget;
        for (int k = 0; k < count; k++)
        {
            ref DetailRequest r = ref requests[order[k]];
            int cells = k < MaxCraft ? Wanted(r.Pixels, r.Current, quality.MaxCells, detail) : 0;
            float pace = MathF.Max(r.Pace, 1f);
            int full = cells;
            if (cells > Tiers[0]) cells = Hurried(full, r.Current, pace);
            bool hurried = cells < full;
            // The first always gets its box, the smallest size always fits.
            while (k > 0 && cells > Tiers[0] && Share(cells, full, hurried) > left) cells = Below(cells);
            if (cells > Tiers[0]) left -= Share(cells, full, hurried);
            else if (cells > 0)
            {
                left -= Cost(cells);
                pace = MathF.Min(pace, 1f + MathF.Max(smallest, 0f) / Cost(cells));
                smallest -= Cost(cells) * (pace - 1f);
            }

            (r.Cells, r.PaceGiven) = (cells, pace);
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
