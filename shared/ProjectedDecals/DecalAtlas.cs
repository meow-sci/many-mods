using System;

namespace MeowSci.ProjectedDecals;

/// <summary>
/// Where each frame of an animated decal image sits in its atlas, and when it shows. Game-free (no KSA or Brutal
/// types), so the layout, timing and cache-key rules are unit-tested off the game.
/// </summary>
/// <remarks>
/// <para><b>Why an atlas.</b> KSA's bindless texture table has 1024 slots shared by the whole game, so an animation
/// takes one slot: every frame in one image, and the decal draws one cell of it through its <c>UvRect</c>.</para>
/// <para><b>Layout.</b> Frames fill a grid as near square as the frame shape allows. Each cell is the frame plus a
/// <see cref="Gutter"/> of its own edge pixels repeated on every side, rounded up to a multiple of 4 (block
/// compression works in 4 x 4 blocks), so the first mip levels never blend one frame into the next. A single frame
/// (a PNG, or a GIF of one frame) is the image itself, no gutter.</para>
/// </remarks>
internal sealed class DecalAtlas
{
    /// <summary>Edge pixels repeated round each frame of an animation.</summary>
    public const int Gutter = 4;

    /// <summary>A GIF frame delay at or under this many milliseconds plays at <see cref="DefaultDelayMs"/>, as browsers do.</summary>
    public const int MinDelayMs = 10;

    /// <summary>The delay used for missing or too-short GIF delays.</summary>
    public const int DefaultDelayMs = 100;

    private DecalAtlas(int frameWidth, int frameHeight, int frames, int columns, int rows, int cellWidth, int cellHeight,
        int gutter, int[] endMs)
    {
        FrameWidth = frameWidth;
        FrameHeight = frameHeight;
        Frames = frames;
        Columns = columns;
        Rows = rows;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        FrameGutter = gutter;
        EndMs = endMs;
    }

    /// <summary>A frame's size in the atlas, pixels (smaller than the source when it had to shrink to fit).</summary>
    public int FrameWidth { get; }
    public int FrameHeight { get; }

    public int Frames { get; }
    public int Columns { get; }
    public int Rows { get; }
    public int CellWidth { get; }
    public int CellHeight { get; }

    /// <summary>The gutter round each frame: <see cref="Gutter"/>, or 0 for a single frame.</summary>
    public int FrameGutter { get; }

    public int Width => Columns * CellWidth;
    public int Height => Rows * CellHeight;

    /// <summary>When each frame stops showing, milliseconds from the start of a loop (ascending; the last is the loop's length).</summary>
    public int[] EndMs { get; }

    public int LoopMs => EndMs.Length == 0 ? 0 : EndMs[^1];

    public bool IsAnimated => Frames > 1;

    /// <summary>
    /// Lays out <paramref name="frames"/> frames of <paramref name="frameWidth"/> x <paramref name="frameHeight"/>,
    /// shrinking them (keeping their shape) until the atlas fits <paramref name="maxDimension"/> on its longer side.
    /// </summary>
    /// <param name="delaysMs">Each frame's delay as the file gives it (normalised here); null or short for none.</param>
    public static DecalAtlas Layout(int frameWidth, int frameHeight, int frames, int maxDimension, int[]? delaysMs = null)
    {
        if (frameWidth <= 0 || frameHeight <= 0 || frames <= 0)
            throw new ArgumentException($"no image: {frameWidth} x {frameHeight}, {frames} frame(s)");
        maxDimension = Math.Max(4, maxDimension);
        var endMs = new int[frames];
        var total = 0;
        for (var i = 0; i < frames; i++)
        {
            total += NormalizeDelayMs(delaysMs != null && i < delaysMs.Length ? delaysMs[i] : 0);
            endMs[i] = total;
        }

        if (frames == 1)
        {
            var single = Math.Min(1.0, (double)maxDimension / Math.Max(frameWidth, frameHeight));
            var w = Math.Max(1, (int)Math.Floor(frameWidth * single));
            var h = Math.Max(1, (int)Math.Floor(frameHeight * single));
            return new DecalAtlas(w, h, 1, 1, 1, w, h, 0, endMs);
        }

        // Columns that make the atlas closest to square, then shrink until it fits.
        var columns = 1;
        var best = double.MaxValue;
        for (var c = 1; c <= frames; c++)
        {
            var r = (frames + c - 1) / c;
            var ratio = (double)(c * (frameWidth + 2 * Gutter)) / (r * (frameHeight + 2 * Gutter));
            var score = Math.Abs(Math.Log(ratio));
            if (score < best - 1e-12)
            {
                best = score;
                columns = c;
            }
        }
        var rows = (frames + columns - 1) / columns;
        var scale = 1.0;
        for (var attempt = 0; attempt < 64; attempt++)
        {
            var w = Math.Max(1, (int)Math.Floor(frameWidth * scale));
            var h = Math.Max(1, (int)Math.Floor(frameHeight * scale));
            var cellWidth = AlignUp(w + 2 * Gutter, 4);
            var cellHeight = AlignUp(h + 2 * Gutter, 4);
            if (columns * cellWidth <= maxDimension && rows * cellHeight <= maxDimension || (w == 1 && h == 1))
                return new DecalAtlas(w, h, frames, columns, rows, cellWidth, cellHeight, Gutter, endMs);
            scale *= Math.Min(0.97, Math.Min((double)maxDimension / (columns * cellWidth),
                (double)maxDimension / (rows * cellHeight)));
        }
        throw new InvalidOperationException($"{frames} frames of {frameWidth} x {frameHeight} do not fit {maxDimension} px");
    }

    /// <summary>A GIF delay in milliseconds as it plays: at or under <see cref="MinDelayMs"/> (or missing) is <see cref="DefaultDelayMs"/>.</summary>
    public static int NormalizeDelayMs(int delayMs) => delayMs <= MinDelayMs ? DefaultDelayMs : delayMs;

    /// <summary>Top-left pixel of frame <paramref name="index"/>'s image (inside its gutter).</summary>
    public (int X, int Y) FramePixel(int index)
        => ((index % Columns) * CellWidth + FrameGutter, (index / Columns) * CellHeight + FrameGutter);

    /// <summary>Frame <paramref name="index"/> in texture coordinates (v down): left, top, width, height.</summary>
    public (float U, float V, float Width, float Height) FrameRect(int index)
    {
        if (!IsAnimated)
            return (0f, 0f, 1f, 1f);
        var (x, y) = FramePixel(index);
        return ((float)x / Width, (float)y / Height, (float)FrameWidth / Width, (float)FrameHeight / Height);
    }

    /// <summary>The frame showing <paramref name="timeMs"/> into the animation (looping; negative times count from 0).</summary>
    public int FrameAt(double timeMs) => FrameAt(EndMs, timeMs);

    /// <summary><see cref="FrameAt(double)"/> over a frame end-time table. Allocation-free.</summary>
    public static int FrameAt(int[] endMs, double timeMs)
    {
        if (endMs.Length <= 1)
            return 0;
        var loop = endMs[^1];
        if (loop <= 0 || !double.IsFinite(timeMs))
            return 0;
        var t = timeMs % loop;
        if (t < 0)
            t += loop;
        // The first frame whose end is past t.
        int low = 0, high = endMs.Length - 1;
        while (low < high)
        {
            var mid = (low + high) >> 1;
            if (endMs[mid] > t)
                high = mid;
            else
                low = mid + 1;
        }
        return low;
    }

    private static int AlignUp(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
}
