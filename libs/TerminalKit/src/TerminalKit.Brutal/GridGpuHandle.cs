using System.Runtime.InteropServices;
using Brutal.VulkanApi;
using TerminalKit.Text.Grid;

namespace TerminalKit.Brutal;

/// <summary>
/// The GPU side of one terminal grid: a host-visible instance buffer and its descriptor set (set 1)
/// per frame slot (<see cref="TerminalGridRenderer.SlotCount"/>). A slot is reused only after the
/// frame that last used it has completed, so the copy never waits for the GPU. Instances are copied
/// at most once per frame, and only when <see cref="GridGeometry.Version"/> differs from what that slot
/// holds; buffers grow by doubling. Create with <see cref="TerminalGridRenderer.CreateGrid"/>;
/// dispose when the terminal goes away (release is deferred until no frame in flight uses it).
/// </summary>
public sealed class GridGpuHandle : IDisposable
{
    private const int MinCapacity = 256;

    private readonly TerminalGridRenderer _renderer;
    private readonly Slot[] _slots;

    internal GridGpuHandle(TerminalGridRenderer renderer, int slotCount)
    {
        _renderer = renderer;
        _slots = new Slot[slotCount];
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i].Version = long.MinValue;
            _slots[i].Frame = ulong.MaxValue;
        }
    }

    public bool IsDisposed { get; private set; }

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
    internal unsafe int Prepare(int slot, ulong frame, GridGeometry geometry, out VkDescriptorSet set)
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
            }
        }

        set = s.Set;
        return s.Buffer.IsNull ? 0 : s.Count;
    }

    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }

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
    }
}
