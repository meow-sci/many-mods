namespace TerminalKit.Text.Grid;

/// <summary>Which glyph sources a grid is built for.</summary>
public enum GridSurface
{
    /// <summary>Flat on the screen at a known pixel size: hinted FreeType bitmaps in the atlases.</summary>
    Screen,

    /// <summary>In the 3D world at any distance and angle: hb-gpu outlines (and paint) for text.</summary>
    World,
}

/// <summary>
/// A contiguous range of a grid's instances drawn with one draw call: plain quads (glyphs, backgrounds,
/// decorations) or the instances of one image (<see cref="IsImage"/>, all with <see cref="ImageId"/>).
/// </summary>
public readonly record struct GridRun(int First, int Count, bool IsImage, int ImageId);

/// <summary>
/// The built quads of one terminal grid, ready to draw, in draw order:
/// <list type="number">
/// <item>the default-background fill (<see cref="GridStyle.FillBackground"/>);</item>
/// <item>images under the cell backgrounds (kitty z &lt; -1073741824);</item>
/// <item>cell backgrounds and selection;</item>
/// <item>images under the text (z &lt; 0);</item>
/// <item>glyphs, decorations and the cursor;</item>
/// <item>images over the text (z &gt;= 0).</item>
/// </list>
/// <see cref="Runs"/> splits that order into draw calls (an image needs its own texture bound). Owned
/// and reused by its builder, so it never allocates in steady state; <see cref="Version"/> changes only
/// when the instances do, so the GPU side can skip the copy.
/// </summary>
public sealed class GridGeometry
{
    private GridInstance[] _instances = new GridInstance[1024];
    private GridRun[] _runs = new GridRun[8];

    public GridSurface Surface { get; internal set; }

    /// <summary>Instance storage; only the first <see cref="Count"/> are valid.</summary>
    public GridInstance[] Instances => _instances;

    public int Count { get; internal set; }

    /// <summary>
    /// Instances before the first glyph: the fill, images under the backgrounds and the backgrounds
    /// (images under the text come after it).
    /// </summary>
    public int BackgroundCount { get; internal set; }

    /// <summary>Image instances among <see cref="Count"/>.</summary>
    public int ImageCount { get; internal set; }

    /// <summary>The draw calls, in order; one run covering everything when there are no images.</summary>
    public ReadOnlySpan<GridRun> Runs => _runs.AsSpan(0, RunCount);

    public int RunCount { get; private set; }

    /// <summary>Bumped whenever <see cref="Instances"/> changes.</summary>
    public long Version { get; internal set; }

    /// <summary>Grid size in pixels (columns x cell width, rows x cell height).</summary>
    public float Width { get; internal set; }

    public float Height { get; internal set; }

    public float CellWidth { get; internal set; }

    public float CellHeight { get; internal set; }

    /// <summary>Default background (packed sRGB RGBA8), for clearing the area outside the grid.</summary>
    public uint DefaultBackground { get; internal set; }

    public ReadOnlySpan<GridInstance> AsSpan() => _instances.AsSpan(0, Count);

    internal Span<GridInstance> Reserve(int count)
    {
        if (_instances.Length < count)
        {
            Array.Resize(ref _instances, Math.Max(count, _instances.Length * 2));
        }

        return _instances.AsSpan(0, count);
    }

    /// <summary>Rebuilds <see cref="Runs"/> from the instance kinds: plain stretches, and one run per image id stretch.</summary>
    internal void BuildRuns()
    {
        RunCount = 0;
        int i = 0;
        var items = _instances;
        while (i < Count)
        {
            int start = i;
            bool image = (items[i].Flags & 0xFu) == (uint)GridInstanceKind.Image;
            uint id = items[i].Data;
            i++;
            while (i < Count)
            {
                bool nextImage = (items[i].Flags & 0xFu) == (uint)GridInstanceKind.Image;
                if (nextImage != image || (image && items[i].Data != id))
                {
                    break;
                }

                i++;
            }

            if (RunCount == _runs.Length)
            {
                Array.Resize(ref _runs, _runs.Length * 2);
            }

            _runs[RunCount++] = new GridRun(start, i - start, image, image ? (int)id : 0);
        }
    }
}
