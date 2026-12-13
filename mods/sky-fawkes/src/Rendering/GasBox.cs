using System.Numerics;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using SkyFawkes.Physics;

namespace SkyFawkes.Rendering;

/// <summary>The GPU memory of one box of gas: the solver's state, which cells are solid, the field the drawing samples,
/// the surface points, the streamers' paths, and the descriptor sets of both sides.</summary>
internal sealed class GasBox : IDisposable
{
    /// <summary>Bytes a cell: two halves of 16 of state, 4 of solid flags, 8 of field, and the bricks.</summary>
    private const float BytesPerCell = 2 * 16 + 4 + 8 + 4f / 64f + 8f / 8f + 8f / 64f;

    private const int StatisticsWords = 8;

    private readonly RenderImage _field, _bricks, _half, _quarter;
    private readonly BufferEx _state, _solid, _picks, _emitters, _streams, _statistics;
    private readonly MappedMemory _statisticsMemory;
    private readonly DescriptorPoolEx _computePool, _drawPool;

    internal GasBox(Renderer renderer, int cells, DescriptorSetLayoutEx computeLayout, DescriptorSetLayoutEx drawLayout)
    {
        Cells = cells;
        int count = 2 * cells * cells * cells;
        Megabytes = count * BytesPerCell / (1024f * 1024f);
        _field = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes gas field",
            new VkExtent3D { Width = cells, Height = cells, Depth = 2 * cells }, VkFormat.R16G16B16A16SFloat);
        _bricks = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes gas bricks",
            new VkExtent3D { Width = cells / 4, Height = cells / 4, Depth = cells / 2 }, VkFormat.R32SFloat);
        _half = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes gas field, half",
            new VkExtent3D { Width = cells / 2, Height = cells / 2, Depth = cells }, VkFormat.R16G16B16A16SFloat);
        _quarter = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes gas field, quarter",
            new VkExtent3D { Width = cells / 4, Height = cells / 4, Depth = cells / 2 }, VkFormat.R16G16B16A16SFloat);
        _state = Storage(renderer, "Sky Fawkes gas state", ByteSize.Of<Vector4>(2 * count));
        _solid = Storage(renderer, "Sky Fawkes gas walls", ByteSize.Of<uint>(count));
        _picks = Storage(renderer, "Sky Fawkes surface picks", ByteSize.Of<uint>(LookTuning.SurfacePoints), VkBufferUsageFlags.TransferDstBit);
        _emitters = Storage(renderer, "Sky Fawkes surface points", ByteSize.Of<Vector4>(2 * LookTuning.SurfacePoints));
        _streams = Storage(renderer, "Sky Fawkes streamer paths", ByteSize.Of<Vector4>(LookTuning.StreamPoints * LookTuning.SurfacePoints));
        _statistics = renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
        {
            Name = "Sky Fawkes gas statistics",
            BufferUsage = VkBufferUsageFlags.StorageBufferBit,
            BufferSize = ByteSize.Of<uint>(StatisticsWords),
            AllocRequiredProperties = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit,
        });
        _statisticsMemory = _statistics.Map();

        var counts = ComputeBindings;
        _computePool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        ComputeSet = renderer.Device.AllocateDescriptorSet(_computePool, computeLayout);
        Span<VkDescriptorImageInfo> images = stackalloc VkDescriptorImageInfo[4];
        images[0] = new VkDescriptorImageInfo { ImageView = _field.ImageView, ImageLayout = VkImageLayout.General };
        images[1] = new VkDescriptorImageInfo { ImageView = _bricks.ImageView, ImageLayout = VkImageLayout.General };
        images[2] = new VkDescriptorImageInfo { ImageView = _half.ImageView, ImageLayout = VkImageLayout.General };
        images[3] = new VkDescriptorImageInfo { ImageView = _quarter.ImageView, ImageLayout = VkImageLayout.General };
        Span<VkDescriptorBufferInfo> buffers = stackalloc VkDescriptorBufferInfo[6];
        buffers[0] = Whole(_state);
        buffers[1] = Whole(_solid);
        buffers[2] = Whole(_picks);
        buffers[3] = Whole(_emitters);
        buffers[4] = Whole(_statistics);
        buffers[5] = Whole(_streams);
        Utils.WriteDescriptorSets(ComputeSet, images, default, default, default, buffers, renderer);

        counts = DrawBindings;
        _drawPool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        DrawSet = renderer.Device.AllocateDescriptorSet(_drawPool, drawLayout);
        (buffers[0], buffers[1]) = (Whole(_emitters), Whole(_streams));
        images[0] = new VkDescriptorImageInfo
        {
            ImageView = _field.ImageView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal, Sampler = Program.LinearClampedSampler,
        };
        images[1] = new VkDescriptorImageInfo
        {
            ImageView = _bricks.ImageView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal, Sampler = Program.PointClampedSampler,
        };
        images[2] = Sampled(_half);
        images[3] = Sampled(_quarter);
        Utils.WriteDescriptorSets(DrawSet, default, images, default, default, buffers[..2], renderer);

        static VkDescriptorImageInfo Sampled(RenderImage image) => new()
        {
            ImageView = image.ImageView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal, Sampler = Program.LinearClampedSampler,
        };
    }

    /// <summary>Set 0 of the compute passes (Gas.glsl) and set 1 of the draws (GlowBox.glsl).</summary>
    internal static Utils.BindingCounts ComputeBindings => new() { StorageImages = 4, StorageBuffers = 6 };

    internal static Utils.BindingCounts DrawBindings => new() { ImageSamplers = 4, StorageBuffers = 2 };

    /// <summary>Images a box has, each with a layout to change before and after a solve.</summary>
    internal const int Images = 4;

    internal int Cells { get; }

    internal float Megabytes { get; }

    internal VkDescriptorSet ComputeSet { get; }

    internal VkDescriptorSet DrawSet { get; }

    internal VkBuffer Picks => _picks.VkBuffer;

    /// <summary>The half of the state that is current.</summary>
    internal uint Half;

    /// <summary>False until the field was written once: the box cannot be drawn before.</summary>
    internal bool HasField;

    internal Span<uint> Statistics => _statisticsMemory.AsSpan<uint>();

    /// <summary>Adds the barriers that open the field for writing, or for the draws.</summary>
    internal void Transition(ref BarrierBatch batch, bool write)
    {
        ImageBarrierInfo state = write ? ImageBarrierInfo.Presets.StorageReadWriteC : ImageBarrierInfo.Presets.SampledReadVfc;
        batch.Add(_field, state, inForceBarrier: true);
        batch.Add(_bricks, state, inForceBarrier: true);
        batch.Add(_half, state, inForceBarrier: true);
        batch.Add(_quarter, state, inForceBarrier: true);
    }

    private static BufferEx Storage(Renderer renderer, string name, ByteSize size, VkBufferUsageFlags more = VkBufferUsageFlags.None) =>
        renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
        {
            Name = name,
            BufferUsage = VkBufferUsageFlags.StorageBufferBit | more,
            BufferSize = size,
            AllocRequiredProperties = VkMemoryPropertyFlags.DeviceLocalBit,
        });

    private static VkDescriptorBufferInfo Whole(BufferEx buffer) =>
        new() { Buffer = buffer.VkBuffer, Offset = ByteSize.Zero, Range = VK.WHOLE_SIZE };

    /// <summary>Once no frame in flight uses it: through the game's <c>RetiredResourceQueue</c>, or with the device idle.</summary>
    public void Dispose()
    {
        _statisticsMemory.Unmap();
        _field.Dispose();
        _bricks.Dispose();
        _half.Dispose();
        _quarter.Dispose();
        _state.Dispose();
        _solid.Dispose();
        _picks.Dispose();
        _emitters.Dispose();
        _streams.Dispose();
        _statistics.Dispose();
        _computePool.Dispose();
        _drawPool.Dispose();
    }
}
