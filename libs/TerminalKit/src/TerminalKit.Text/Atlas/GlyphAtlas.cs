namespace TerminalKit.Text.Atlas;

/// <summary>
/// A CPU-side glyph atlas with a fixed width and a height that grows by doubling: R8 coverage
/// (<see cref="BytesPerPixel"/> 1) or premultiplied RGBA8 colour (4). Rectangles are packed with a
/// skyline (bottom-left) packer and never move, so growing keeps every handed-out position valid.
/// <para>
/// The GPU side mirrors <see cref="Data"/> into a host-visible storage buffer: it copies the
/// <see cref="DirtyMinY"/>..<see cref="DirtyMaxY"/> rows after each change, and makes a new buffer when
/// <see cref="Height"/> or <see cref="Generation"/> changes. New glyphs only ever land in space no
/// earlier frame reads, so writes never wait for the GPU. When the atlas is full at
/// <see cref="MaxHeight"/>, <see cref="Clear"/> empties it and bumps <see cref="Generation"/>, and every
/// cache keyed on the old generation rebuilds.
/// </para>
/// Single-threaded (the render thread). Allocates only when it grows.
/// </summary>
public sealed class GlyphAtlas
{
    private readonly int _padding;
    private Skyline[] _skyline;
    private int _skylineCount;

    public GlyphAtlas(int width, int initialHeight, int maxHeight, int bytesPerPixel, int padding = 1)
    {
        if (bytesPerPixel is not (1 or 4))
        {
            throw new ArgumentOutOfRangeException(nameof(bytesPerPixel), "R8 (1) or RGBA8 (4)");
        }

        if (width <= 0 || width * bytesPerPixel % 4 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "a row must be a whole number of 32-bit words");
        }

        Width = width;
        Height = Math.Max(16, initialHeight);
        MaxHeight = Math.Max(Height, maxHeight);
        BytesPerPixel = bytesPerPixel;
        _padding = Math.Max(0, padding);
        Data = new byte[Width * Height * BytesPerPixel];
        _skyline = new Skyline[Width + 1];
        ResetSkyline();
    }

    public int Width { get; }

    public int Height { get; private set; }

    public int MaxHeight { get; }

    public int BytesPerPixel { get; }

    /// <summary>Row stride of <see cref="Data"/> in bytes.</summary>
    public int Pitch => Width * BytesPerPixel;

    /// <summary>The pixels, row-major, top row first; replaced (not resized in place) when the atlas grows.</summary>
    public byte[] Data { get; private set; }

    /// <summary>Bumped by <see cref="Clear"/>: every position handed out before is invalid.</summary>
    public int Generation { get; private set; }

    /// <summary>Bumped on every change (write, growth, clear), for cheap "anything to upload?" checks.</summary>
    public int Version { get; private set; }

    /// <summary>First row written since <see cref="ClearDirty"/> (inclusive).</summary>
    public int DirtyMinY { get; private set; } = int.MaxValue;

    /// <summary>Last row written since <see cref="ClearDirty"/> (exclusive).</summary>
    public int DirtyMaxY { get; private set; }

    public bool IsDirty => DirtyMaxY > DirtyMinY;

    /// <summary>Rows of the atlas actually in use (the skyline's highest point), for diagnostics.</summary>
    public int UsedHeight
    {
        get
        {
            int max = 0;
            for (int i = 0; i < _skylineCount; i++)
            {
                max = Math.Max(max, _skyline[i].Y);
            }

            return max;
        }
    }

    public void ClearDirty()
    {
        DirtyMinY = int.MaxValue;
        DirtyMaxY = 0;
    }

    /// <summary>
    /// Reserves a <paramref name="width"/> x <paramref name="height"/> rectangle (plus padding), growing
    /// the atlas if needed. False when it does not fit even at <see cref="MaxHeight"/>: the caller then
    /// <see cref="Clear"/>s and retries (and, if it still fails, the glyph is simply too big).
    /// </summary>
    public bool TryAllocate(int width, int height, out int x, out int y)
    {
        x = y = 0;
        if (width <= 0 || height <= 0)
        {
            return true; // empty glyphs need no space
        }

        int w = width + _padding;
        int h = height + _padding;
        if (w > Width || h > MaxHeight)
        {
            return false;
        }

        int bestIndex = -1;
        int bestY = int.MaxValue;
        int bestWidth = int.MaxValue;
        for (int i = 0; i < _skylineCount; i++)
        {
            int fitY = Fit(i, w);
            if (fitY < 0)
            {
                continue;
            }

            // Bottom-left: the lowest top edge wins; ties go to the narrower segment (less waste).
            if (fitY < bestY || (fitY == bestY && _skyline[i].Width < bestWidth))
            {
                bestIndex = i;
                bestY = fitY;
                bestWidth = _skyline[i].Width;
            }
        }

        if (bestIndex < 0)
        {
            return false;
        }

        while (bestY + h > Height)
        {
            if (Height >= MaxHeight)
            {
                return false;
            }

            Grow(Math.Min(MaxHeight, Height * 2));
        }

        x = _skyline[bestIndex].X + _padding;
        y = bestY + _padding;
        AddLevel(bestIndex, _skyline[bestIndex].X, bestY + h, w);
        return true;
    }

    /// <summary>Copies a glyph bitmap (same pixel format) into a rectangle from <see cref="TryAllocate"/>.</summary>
    public void Write(int x, int y, int width, int height, ReadOnlySpan<byte> source, int sourcePitch)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        int rowBytes = width * BytesPerPixel;
        for (int row = 0; row < height; row++)
        {
            source.Slice(row * sourcePitch, rowBytes).CopyTo(Data.AsSpan((y + row) * Pitch + x * BytesPerPixel, rowBytes));
        }

        MarkDirty(y, y + height);
    }

    /// <summary>A writable row span (for rasterizing straight into the atlas); call <see cref="MarkDirty"/> after.</summary>
    public Span<byte> Row(int x, int y, int width) => Data.AsSpan(y * Pitch + x * BytesPerPixel, width * BytesPerPixel);

    public void MarkDirty(int y0, int y1)
    {
        DirtyMinY = Math.Min(DirtyMinY, y0);
        DirtyMaxY = Math.Max(DirtyMaxY, y1);
        Version++;
    }

    /// <summary>Empties the atlas (keeping its size) and starts a new <see cref="Generation"/>.</summary>
    public void Clear()
    {
        Array.Clear(Data);
        ResetSkyline();
        Generation++;
        MarkDirty(0, Height);
    }

    private void Grow(int newHeight)
    {
        var data = new byte[Width * newHeight * BytesPerPixel];
        Data.AsSpan().CopyTo(data);
        Data = data;
        int old = Height;
        Height = newHeight;
        MarkDirty(old, newHeight);
    }

    private void ResetSkyline()
    {
        _skyline[0] = new Skyline(0, 0, Width);
        _skylineCount = 1;
    }

    /// <summary>The y at which a <paramref name="w"/>-wide box fits starting at segment <paramref name="index"/>, or -1.</summary>
    private int Fit(int index, int w)
    {
        int x = _skyline[index].X;
        if (x + w > Width)
        {
            return -1;
        }

        int remaining = w;
        int y = 0;
        int i = index;
        while (remaining > 0)
        {
            if (i >= _skylineCount)
            {
                return -1;
            }

            y = Math.Max(y, _skyline[i].Y);
            remaining -= _skyline[i].Width;
            i++;
        }

        return y;
    }

    private void AddLevel(int index, int x, int y, int w)
    {
        // Insert the new segment, then trim or remove the segments it covers.
        Array.Copy(_skyline, index, _skyline, index + 1, _skylineCount - index);
        _skyline[index] = new Skyline(x, y, w);
        _skylineCount++;

        for (int i = index + 1; i < _skylineCount; i++)
        {
            ref var prev = ref _skyline[i - 1];
            ref var cur = ref _skyline[i];
            int prevEnd = prev.X + prev.Width;
            if (cur.X >= prevEnd)
            {
                break;
            }

            int shrink = prevEnd - cur.X;
            cur = new Skyline(cur.X + shrink, cur.Y, cur.Width - shrink);
            if (cur.Width > 0)
            {
                break;
            }

            Array.Copy(_skyline, i + 1, _skyline, i, _skylineCount - i - 1);
            _skylineCount--;
            i--;
        }

        // Merge neighbours at the same height.
        for (int i = 0; i < _skylineCount - 1; i++)
        {
            if (_skyline[i].Y == _skyline[i + 1].Y)
            {
                _skyline[i] = new Skyline(_skyline[i].X, _skyline[i].Y, _skyline[i].Width + _skyline[i + 1].Width);
                Array.Copy(_skyline, i + 2, _skyline, i + 1, _skylineCount - i - 2);
                _skylineCount--;
                i--;
            }
        }
    }

    private readonly record struct Skyline(int X, int Y, int Width);
}
