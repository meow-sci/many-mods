using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Vma;

namespace TerminalKit.Brutal;

/// <summary>
/// A host-visible, persistently mapped storage buffer allocated straight through VMA:
/// <c>HOST_ACCESS_SEQUENTIAL_WRITE | MAPPED</c> with <c>AUTO_PREFER_DEVICE</c>, so VMA picks
/// device-local host-visible memory (resizable BAR / unified memory) where it exists and plain
/// host memory otherwise, and never a host-cached (read-back) type. Writes are flushed explicitly
/// (a no-op on coherent memory). The CPU only ever writes; nothing here waits for the GPU.
/// </summary>
/// <remarks>
/// VMA directly, not BRUTAL's <c>IBufferAllocator</c>: the allocator abstraction maps
/// "host visible" to <c>HOST_ACCESS_RANDOM</c>, which VMA serves from host-cached system memory,
/// i.e. every fragment would read the glyph atlases over PCIe on discrete GPUs.
/// </remarks>
internal unsafe struct GpuBuffer
{
    public VkBuffer Buffer;
    public VmaAllocation Allocation;
    public byte* Mapped;
    public long Size;

    public readonly bool IsNull => Allocation.IsNull();

    /// <param name="allocator">The VMA allocator.</param>
    /// <param name="size">Bytes (rounded up to 16).</param>
    /// <param name="usage">Buffer usage.</param>
    /// <param name="preferHost">Staging: prefer system memory (<c>AUTO_PREFER_HOST</c>), keeping device-local host-visible memory for buffers the GPU reads every frame.</param>
    public static GpuBuffer Create(IVmaAllocator allocator, long size, VkBufferUsageFlags usage, bool preferHost = false)
    {
        size = Math.Max(16, (size + 15) & ~15L);
        var bufferInfo = new VkBufferCreateInfo
        {
            Size = (ByteSize64)(ulong)size,
            Usage = usage,
            SharingMode = VkSharingMode.Exclusive,
        };
        var allocInfo = new VmaAllocationCreateInfo
        {
            Usage = preferHost ? VmaMemoryUsage.AutoPreferHost : VmaMemoryUsage.AutoPreferDevice,
            Flags = VmaAllocationCreateFlags.HostAccessSequentialWriteBit | VmaAllocationCreateFlags.MappedBit,
            RequiredFlags = VkMemoryPropertyFlags.HostVisibleBit,
            Priority = 0.5f,
        };

        var result = allocator.CreateBuffer(bufferInfo, allocInfo, out var buffer, out var allocation, out var info);
        if (result != VkResult.Success)
        {
            throw new InvalidOperationException($"TerminalKit: vmaCreateBuffer({size} bytes) failed: {result}");
        }

        return new GpuBuffer
        {
            Buffer = buffer,
            Allocation = allocation,
            Mapped = (byte*)(void*)info.PMappedData,
            Size = size,
        };
    }

    /// <summary>Copies <paramref name="source"/> to <paramref name="offset"/> and flushes that range.</summary>
    public readonly void Write(IVmaAllocator allocator, long offset, ReadOnlySpan<byte> source)
    {
        if (source.IsEmpty)
        {
            return;
        }

        if (offset < 0 || offset + source.Length > Size)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        source.CopyTo(new Span<byte>(Mapped + offset, source.Length));
        allocator.FlushAllocation(Allocation, (ByteSize)(ulong)offset, (ByteSize)(ulong)source.Length);
    }

    public void Destroy(IVmaAllocator allocator)
    {
        if (!Allocation.IsNull())
        {
            // A MAPPED allocation is unmapped by vmaDestroyBuffer itself.
            allocator.DestroyBuffer(Buffer, Allocation);
        }

        this = default;
    }
}
