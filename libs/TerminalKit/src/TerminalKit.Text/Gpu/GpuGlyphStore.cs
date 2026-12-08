namespace TerminalKit.Text.Gpu;

/// <summary>
/// The CPU side of the hb-gpu glyph buffer: encoded glyph blobs (outlines, and paint programs for colour
/// glyphs) appended into one array of 8-byte texels (RGBA16I, as hb-gpu writes them), addressed by texel
/// offset. Shared by every terminal and every size, since hb-gpu blobs are resolution-independent.
/// <para>
/// Like <see cref="Atlas.GlyphAtlas"/>: data only grows (capacity doubles, so earlier offsets stay
/// valid and earlier frames keep reading untouched texels); the GPU copies <see cref="DirtyStart"/>..
/// <see cref="DirtyEnd"/> into a host-visible storage buffer and makes a new buffer when
/// <see cref="CapacityTexels"/> or <see cref="Generation"/> changes. Full at <see cref="MaxTexels"/>:
/// <see cref="Clear"/> starts a new generation.
/// </para>
/// </summary>
public sealed class GpuGlyphStore
{
    /// <summary>hb-gpu texels are four 16-bit integers.</summary>
    public const int TexelBytes = 8;

    public GpuGlyphStore(int initialTexels = 64 * 1024, int maxTexels = 4 * 1024 * 1024)
    {
        CapacityTexels = Math.Max(1024, initialTexels);
        MaxTexels = Math.Max(CapacityTexels, maxTexels);
        Data = new byte[CapacityTexels * TexelBytes];
    }

    /// <summary>The texels; replaced when the store grows.</summary>
    public byte[] Data { get; private set; }

    public int CapacityTexels { get; private set; }

    public int MaxTexels { get; }

    /// <summary>Texels in use.</summary>
    public int CountTexels { get; private set; }

    public int Generation { get; private set; }

    public int Version { get; private set; }

    /// <summary>First texel written since <see cref="ClearDirty"/> (inclusive).</summary>
    public int DirtyStart { get; private set; } = int.MaxValue;

    /// <summary>End of the texels written since <see cref="ClearDirty"/> (exclusive).</summary>
    public int DirtyEnd { get; private set; }

    public bool IsDirty => DirtyEnd > DirtyStart;

    public void ClearDirty()
    {
        DirtyStart = int.MaxValue;
        DirtyEnd = 0;
    }

    /// <summary>Appends a blob (whole texels); false when the store is full at <see cref="MaxTexels"/>.</summary>
    public bool TryAppend(ReadOnlySpan<byte> blob, out uint texelOffset)
    {
        texelOffset = 0;
        int texels = (blob.Length + TexelBytes - 1) / TexelBytes;
        if (CountTexels + texels > MaxTexels)
        {
            return false;
        }

        while (CountTexels + texels > CapacityTexels)
        {
            int capacity = Math.Min(MaxTexels, CapacityTexels * 2);
            var data = new byte[capacity * TexelBytes];
            Data.AsSpan(0, CountTexels * TexelBytes).CopyTo(data);
            Data = data;
            CapacityTexels = capacity;
        }

        int start = CountTexels;
        blob.CopyTo(Data.AsSpan(start * TexelBytes));
        CountTexels += texels;
        DirtyStart = Math.Min(DirtyStart, start);
        DirtyEnd = Math.Max(DirtyEnd, CountTexels);
        Version++;
        texelOffset = (uint)start;
        return true;
    }

    public void Clear()
    {
        CountTexels = 0;
        Generation++;
        Version++;
        ClearDirty();
    }
}
