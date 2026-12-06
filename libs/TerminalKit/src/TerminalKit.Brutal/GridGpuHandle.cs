using System.Runtime.InteropServices;
using Brutal.VulkanApi;
using TerminalKit.Model;
using TerminalKit.Text.Grid;

namespace TerminalKit.Brutal;

/// <summary>
/// The GPU side of one terminal grid: a host-visible instance buffer and its descriptor set (set 1)
/// per frame slot (<see cref="TerminalGridRenderer.SlotCount"/>). A slot is reused only after the
/// frame that last used it has completed, so the copy never waits for the GPU. Instances are copied
/// at most once per frame, and only when <see cref="GridGeometry.Version"/> differs from what that slot
/// holds; buffers grow by doubling. Create with <see cref="TerminalGridRenderer.CreateGrid"/>;
/// dispose when the terminal goes away (release is deferred until no frame in flight uses it).
/// <para>
/// The grid also owns its terminal's kitty graphics textures (image ids are per terminal): feed it
/// every frame's images with <see cref="UpdateImages"/>; disposing it frees them.
/// </para>
/// </summary>
public sealed class GridGpuHandle : IDisposable
{
    private const int MinCapacity = 256;

    private readonly TerminalGridRenderer _renderer;
    private readonly Slot[] _slots;

    private TerminalFrame? _imageSource;

    internal GridGpuHandle(TerminalGridRenderer renderer, int slotCount, int imageOwner)
    {
        _renderer = renderer;
        ImageOwner = imageOwner;
        _slots = new Slot[slotCount];
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i].Version = long.MinValue;
            _slots[i].Frame = ulong.MaxValue;
        }
    }

    public bool IsDisposed { get; private set; }

    /// <summary>This grid's key in the renderer's image residency.</summary>
    internal int ImageOwner { get; }

    /// <summary>Kitty graphics textures this grid holds, and their GPU memory (walks the store: diagnostics).</summary>
    public (int Count, long Bytes) ImageStats => IsDisposed ? default : _renderer.ImageResidency.OwnerStats(ImageOwner);

    /// <summary>
    /// Takes a frame's kitty graphics images: frees <see cref="TerminalFrame.DroppedImageIds"/>, uploads
    /// <see cref="TerminalFrame.NewImages"/> (dropping their pixel buffers) and marks the placed images
    /// as in use. Call it once per built frame, before
    /// the frame is drawn. Returns true when a placed image has no texture (it was evicted while the
    /// grid was hidden, or this grid switched terminals) and the terminal should send its pixels again;
    /// rate limited by <see cref="TerminalKit.Text.Images.ImageResidencyOptions.ResendIntervalFrames"/>.
    /// A frame from a different terminal than the last one frees the previous terminal's textures first.
    /// </summary>
    public bool UpdateImages(TerminalFrame frame)
    {
        if (IsDisposed)
        {
            return false;
        }

        var residency = _renderer.ImageResidency;
        if (!ReferenceEquals(frame, _imageSource))
        {
            if (_imageSource != null)
            {
                residency.ReleaseOwner(ImageOwner);
            }

            _imageSource = frame;
        }

        var dropped = frame.DroppedImageIds;
        for (int i = 0; i < dropped.Length; i++)
        {
            residency.Remove(ImageOwner, dropped[i]);
        }

        var images = frame.NewImages;
        for (int i = 0; i < images.Length; i++)
        {
            residency.Accept(ImageOwner, images[i]);
        }

        return frame.ImagePlacements.Length > 0 && residency.Touch(ImageOwner, frame.ImagePlacements);
    }

    /// <summary>Frees this grid's image textures (the terminal was reset or its images cleared).</summary>
    public void ResetImages()
    {
        if (!IsDisposed)
        {
            _renderer.ImageResidency.ReleaseOwner(ImageOwner);
        }

        _imageSource = null;
    }

    /// <summary>Bytes of GPU memory held by this grid's instance buffers.</summary>
    public long GpuBytes
    {
        get
        {
            long total = 0;
            foreach (ref readonly var s in _slots.AsSpan())
            {
                total += s.Buffer.Size;
            }

            return total;
        }
    }

    /// <summary>
    /// Makes slot <paramref name="slot"/> hold <paramref name="geometry"/> for frame
    /// <paramref name="frame"/> and returns its set and instance count. Only the first call per frame
    /// copies: a later call in the same frame must not overwrite instances that draws recorded earlier
    /// in the frame read, so a geometry rebuilt mid-frame shows from the next frame.
    /// </summary>
    internal unsafe int Prepare(int slot, ulong frame, GridGeometry geometry, out VkDescriptorSet set, out ReadOnlySpan<GridRun> runs)
    {
        ref var s = ref _slots[slot];
        if (s.Frame != frame)
        {
            s.Frame = frame;
            int count = geometry.Count;
            if (s.Version != geometry.Version || s.Count != count)
            {
                if (count > 0)
                {
                    long bytes = (long)count * GridInstance.SizeInBytes;
                    if (s.Buffer.IsNull || s.Buffer.Size < bytes)
                    {
                        // The slot's previous frame has completed, but retire anyway: the set update
                        // below is legal (the set is not bound by any pending command buffer) and
                        // the buffer is freed once that is certain.
                        if (!s.Buffer.IsNull)
                        {
                            _renderer.RetireBuffer(s.Buffer);
                        }

                        int capacity = (int)Math.Min(int.MaxValue, System.Numerics.BitOperations.RoundUpToPowerOf2((uint)Math.Max(MinCapacity, count)));
                        s.Buffer = _renderer.CreateStorageBuffer((long)capacity * GridInstance.SizeInBytes);
                        if (s.Set.IsNull())
                        {
                            s.Set = _renderer.AllocateGridSet();
                        }

                        _renderer.WriteGridSet(s.Set, s.Buffer);
                    }

                    s.Buffer.Write(_renderer.Allocator, 0, MemoryMarshal.AsBytes(geometry.AsSpan()));
                }

                s.Version = geometry.Version;
                s.Count = count;

                // The draw calls must match the instances this slot holds, not a geometry rebuilt later in the frame.
                var source = geometry.Runs;
                if (s.Runs == null || s.Runs.Length < source.Length)
                {
                    s.Runs = new GridRun[Math.Max(4, source.Length * 2)];
                }

                source.CopyTo(s.Runs);
                s.RunCount = source.Length;
            }
        }

        set = s.Set;
        runs = s.Runs == null ? default : s.Runs.AsSpan(0, s.RunCount);
        return s.Buffer.IsNull ? 0 : s.Count;
    }

    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

        _renderer.ImageResidency.ReleaseOwner(ImageOwner);
        _imageSource = null;
        IsDisposed = true;
        for (int i = 0; i < _slots.Length; i++)
        {
            ref var s = ref _slots[i];
            if (!s.Buffer.IsNull)
            {
                _renderer.RetireBuffer(s.Buffer);
            }

            if (!s.Set.IsNull())
            {
                _renderer.RetireGridSet(s.Set);
            }

            s = default;
        }
    }

    private struct Slot
    {
        public GpuBuffer Buffer;
        public VkDescriptorSet Set;
        public long Version;
        public int Count;
        public ulong Frame;
        public GridRun[]? Runs;
        public int RunCount;
    }
}
