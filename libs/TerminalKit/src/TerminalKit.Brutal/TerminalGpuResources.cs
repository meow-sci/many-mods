using Brutal.VulkanApi;
using TerminalKit.Text.Atlas;
using TerminalKit.Text.Gpu;

namespace TerminalKit.Brutal;

/// <summary>
/// The app-wide glyph stores on the GPU: host-visible storage-buffer mirrors of the R8 coverage
/// <see cref="GlyphAtlas"/>, the RGBA8 colour <see cref="GlyphAtlas"/> and the hb-gpu
/// <see cref="GpuGlyphStore"/>, the optional scene output LUT (<see cref="SetSceneOutputLut"/>), plus
/// the descriptor set (set 0) that binds all four.
/// <para>
/// <see cref="Sync"/> copies only the dirty ranges into the current buffers. That needs no GPU sync:
/// the CPU stores only ever append (new glyphs land in space no recorded or in-flight draw reads).
/// When a store grows or is cleared (its height / capacity or <c>Generation</c> changed) the mirror is
/// a fresh buffer with everything copied, and the old buffer and old descriptor set are retired
/// through the renderer's deferred-release queue. A new set is allocated rather than the bound one
/// updated, because draws recorded earlier in the same frame still reference it. Steady state:
/// three integer compares per call, no writes, no allocation.
/// </para>
/// This object owns the stores' dirty state (<c>ClearDirty</c> is called after each copy), so mirror
/// a given store from one <see cref="TerminalGpuResources"/> only. Render thread only.
/// </summary>
public sealed class TerminalGpuResources : IDisposable
{
    private readonly TerminalGridRenderer _renderer;
    private Mirror _mask;
    private Mirror _color;
    private Mirror _store;
    private Mirror _lut;
    private float[]? _lutData;
    private int _lutVersion;
    private VkDescriptorSet _set;
    private bool _disposed;

    internal TerminalGpuResources(TerminalGridRenderer renderer, GlyphAtlas? maskAtlas, GlyphAtlas? colorAtlas, GpuGlyphStore? glyphStore)
    {
        if (maskAtlas != null && maskAtlas.BytesPerPixel != 1)
        {
            throw new ArgumentException("the mask atlas must be R8 (1 byte per pixel)", nameof(maskAtlas));
        }

        if (colorAtlas != null && colorAtlas.BytesPerPixel != 4)
        {
            throw new ArgumentException("the colour atlas must be RGBA8 (4 bytes per pixel)", nameof(colorAtlas));
        }

        _renderer = renderer;
        MaskAtlas = maskAtlas;
        ColorAtlas = colorAtlas;
        GlyphStore = glyphStore;
        _mask.Version = _color.Version = _store.Version = _lut.Version = int.MinValue;
    }

    public GlyphAtlas? MaskAtlas { get; }

    public GlyphAtlas? ColorAtlas { get; }

    public GpuGlyphStore? GlyphStore { get; }

    /// <summary>Bytes of GPU memory held by the current mirrors (excluding retired ones).</summary>
    public long GpuBytes => _mask.Buffer.Size + _color.Buffer.Size + _store.Buffer.Size + _lut.Buffer.Size;

    /// <summary>Entries of the scene output LUT; 0 when none is set (world draws then scale linear colour by the brightness).</summary>
    public int OutputLutSize => _lutData?.Length ?? 0;

    /// <summary>
    /// Sets the scene output LUT that world draws (every non-<see cref="GridTargetKind.Screen"/> target)
    /// map their colours through, so that what reaches the display after the host's post-processing
    /// (exposure, tone mapping) is the authored colour. Entry <c>i</c> of <c>n</c> is the scene-linear
    /// value to write for the display-linear value <c>(i / (n - 1))^2</c> (1 = display white); the
    /// shader interpolates between entries per channel. The square-root spacing gives dark colours the
    /// resolution they need. At least 2 entries; an unchanged table is free. Render thread only.
    /// </summary>
    public void SetSceneOutputLut(ReadOnlySpan<float> lut)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (lut.IsEmpty)
        {
            ClearSceneOutputLut();
            return;
        }

        if (lut.Length < 2)
        {
            throw new ArgumentException("the scene output LUT needs at least 2 entries", nameof(lut));
        }

        if (_lutData != null && lut.SequenceEqual(_lutData))
        {
            return;
        }

        _lutData = lut.ToArray();
        _lutVersion++;
    }

    /// <summary>Removes the scene output LUT: world draws go back to a linear brightness multiply.</summary>
    public void ClearSceneOutputLut()
    {
        if (_lutData == null)
        {
            return;
        }

        _lutData = null;
        _lutVersion++;
    }

    internal uint MaskWidth => (uint)(MaskAtlas?.Width ?? 4);

    internal uint ColorWidth => (uint)(ColorAtlas?.Width ?? 1);

    /// <summary>The set-0 descriptor set for the current buffers (valid after <see cref="Sync"/>).</summary>
    internal VkDescriptorSet DescriptorSet => _set;

    /// <summary>
    /// Brings the GPU mirrors up to date with the CPU stores. Cheap when nothing changed; the
    /// renderer calls it before every draw, so a host only needs it to upload ahead of time.
    /// </summary>
    public void Sync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        bool replaced = SyncAtlas(ref _mask, MaskAtlas);
        replaced |= SyncAtlas(ref _color, ColorAtlas);
        replaced |= SyncStore(ref _store, GlyphStore);
        replaced |= SyncLut(ref _lut);
        if (replaced || _set.IsNull())
        {
            if (!_set.IsNull())
            {
                _renderer.RetireSharedSet(_set);
            }

            _set = _renderer.AllocateSharedSet(_mask.Buffer, _color.Buffer, _store.Buffer, _lut.Buffer);
        }
    }

    /// <summary>
    /// The LUT is tiny and changes only with the host's settings, so every change is a fresh buffer
    /// (draws recorded earlier, and frames in flight, keep reading the old one until it is retired).
    /// </summary>
    private bool SyncLut(ref Mirror m)
    {
        if (m.Version == _lutVersion && !m.Buffer.IsNull)
        {
            return false;
        }

        m.Version = _lutVersion;
        float[]? data = _lutData;
        Replace(ref m, Math.Max(16, (data?.Length ?? 0) * sizeof(float)));
        if (data != null)
        {
            m.Buffer.Write(_renderer.Allocator, 0, System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
        }

        return true;
    }

    private bool SyncAtlas(ref Mirror m, GlyphAtlas? atlas)
    {
        if (atlas == null)
        {
            if (!m.Buffer.IsNull)
            {
                return false;
            }

            m.Buffer = _renderer.CreateStorageBuffer(16);
            return true;
        }

        if (m.Version == atlas.Version && !m.Buffer.IsNull)
        {
            return false;
        }

        m.Version = atlas.Version;
        byte[] data = atlas.Data;
        if (m.Buffer.IsNull || m.Extent != atlas.Height || m.Generation != atlas.Generation)
        {
            Replace(ref m, data.Length);
            m.Buffer.Write(_renderer.Allocator, 0, data);
            m.Extent = atlas.Height;
            m.Generation = atlas.Generation;
            atlas.ClearDirty();
            return true;
        }

        if (atlas.IsDirty)
        {
            int y0 = Math.Max(0, atlas.DirtyMinY);
            int y1 = Math.Min(atlas.Height, atlas.DirtyMaxY);
            if (y1 > y0)
            {
                int pitch = atlas.Pitch;
                m.Buffer.Write(_renderer.Allocator, (long)y0 * pitch, data.AsSpan(y0 * pitch, (y1 - y0) * pitch));
            }

            atlas.ClearDirty();
        }

        return false;
    }

    private bool SyncStore(ref Mirror m, GpuGlyphStore? store)
    {
        if (store == null)
        {
            if (!m.Buffer.IsNull)
            {
                return false;
            }

            m.Buffer = _renderer.CreateStorageBuffer(16);
            return true;
        }

        if (m.Version == store.Version && !m.Buffer.IsNull)
        {
            return false;
        }

        m.Version = store.Version;
        byte[] data = store.Data;
        if (m.Buffer.IsNull || m.Extent != store.CapacityTexels || m.Generation != store.Generation)
        {
            Replace(ref m, (long)store.CapacityTexels * GpuGlyphStore.TexelBytes);
            m.Buffer.Write(_renderer.Allocator, 0, data.AsSpan(0, store.CountTexels * GpuGlyphStore.TexelBytes));
            m.Extent = store.CapacityTexels;
            m.Generation = store.Generation;
            store.ClearDirty();
            return true;
        }

        if (store.IsDirty)
        {
            int t0 = Math.Max(0, store.DirtyStart);
            int t1 = Math.Min(store.CountTexels, store.DirtyEnd);
            if (t1 > t0)
            {
                const int B = GpuGlyphStore.TexelBytes;
                m.Buffer.Write(_renderer.Allocator, (long)t0 * B, data.AsSpan(t0 * B, (t1 - t0) * B));
            }

            store.ClearDirty();
        }

        return false;
    }

    private void Replace(ref Mirror m, long bytes)
    {
        if (!m.Buffer.IsNull)
        {
            _renderer.RetireBuffer(m.Buffer);
        }

        m.Buffer = _renderer.CreateStorageBuffer(bytes);
    }

    /// <summary>Destroys the mirrors at once; the GPU must be idle (see <see cref="TerminalGridRenderer.Dispose"/>).</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _mask.Buffer.Destroy(_renderer.Allocator);
        _color.Buffer.Destroy(_renderer.Allocator);
        _store.Buffer.Destroy(_renderer.Allocator);
        _lut.Buffer.Destroy(_renderer.Allocator);
        _set = default;
    }

    private struct Mirror
    {
        public GpuBuffer Buffer;
        public int Version;
        public int Extent;
        public int Generation;
    }
}
