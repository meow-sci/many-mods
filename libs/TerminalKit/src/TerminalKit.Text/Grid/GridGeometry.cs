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
/// The built quads of one terminal grid, ready to draw: every background quad first
/// (<see cref="BackgroundCount"/>), then every foreground quad (glyphs, decorations, cursor). Owned and
/// reused by its builder, so it never allocates in steady state; <see cref="Version"/> changes only when
/// the instances do, so the GPU side can skip the copy.
/// </summary>
public sealed class GridGeometry
{
    private GridInstance[] _instances = new GridInstance[1024];

    public GridSurface Surface { get; internal set; }

    /// <summary>Instance storage; only the first <see cref="Count"/> are valid.</summary>
    public GridInstance[] Instances => _instances;

    public int Count { get; internal set; }

    /// <summary>The first <see cref="BackgroundCount"/> instances are backgrounds (drawn before any text).</summary>
    public int BackgroundCount { get; internal set; }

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
}
