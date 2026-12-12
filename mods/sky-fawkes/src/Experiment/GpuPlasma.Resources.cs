using System.Numerics;
using System.Text.Json.Nodes;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using SkyFawkes.Rendering;

namespace SkyFawkes.Experiment;

/// <summary>The experiment's GPU objects, its statistics and its state for <c>skyfawkes.gpu</c>.</summary>
internal sealed unsafe partial class GpuPlasma
{
    private const int StatsHeaderWords = 4;
    private const VkShaderStageFlags DrawStages = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit;

    private AeroVoxelizer? _voxelizer;
    private AeroVoxelDebugView? _voxelView;
    private RenderTarget? _voxelViewTarget;

    private VkPipelineLayout _computeLayout, _drawLayout;
    private DescriptorSetLayoutEx _flowSetLayout = null!, _drawSetLayout = null!;
    private VkPipeline _maskPipeline, _stepPipeline, _fieldPipeline, _drawPipeline;
    private (VkFormat Format, VkSampleCountFlags Samples) _drawKey;
    private bool _hasLayouts, _hasCompute, _hasDraw;

    private RenderImage? _field, _mask;
    private BufferEx _state, _stats;
    private MappedMemory _statsMemory;
    private DescriptorPoolEx _flowPool = null!;
    private VkDescriptorSet _flowSet;
    private int _builtCells;
    private bool _hasGrid;

    private DescriptorPoolEx _drawPool = null!;
    private VkDescriptorSet _drawSet;
    private VkImageView _boundDepth, _boundField;
    private bool _hasDrawSet;

    private ProfilerTag? _voxelTag, _maskTag, _solveTag, _fieldTag, _drawTag;

    private string? _error;
    private int _voxelizations, _statsCountdown = -1;
    private bool _statsWanted;
    private long _steps;
    private double _gatherMs, _recordMs, _drawRecordMs;
    private JsonObject? _statistics;

    private void EnsureVoxelizer()
    {
        if (_voxelizer is not null) return;
        Renderer renderer = Program.GetRenderer();
        _voxelizer = new AeroVoxelizer(renderer, renderer.MaxFramesInFlight, VoxelCells);
        _voxelTag = Profiler.GetOrRegisterTag("SF GPU Voxelize");
        _maskTag = Profiler.GetOrRegisterTag("SF GPU Mask");
        _solveTag = Profiler.GetOrRegisterTag("SF GPU Solve");
        _fieldTag = Profiler.GetOrRegisterTag("SF GPU Field");
        _drawTag = Profiler.GetOrRegisterTag("SF GPU Raymarch");
    }

    private void EnsureLayouts()
    {
        if (_hasLayouts) return;
        Renderer renderer = Program.GetRenderer();
        _flowSetLayout = Utils.BuildDescriptorSetLayout(renderer, "Sky Fawkes GPU flow set layout",
            new Utils.BindingCounts { StorageImages = 2, StorageBuffers = 2 });
        _drawSetLayout = Utils.BuildDescriptorSetLayout(renderer, "Sky Fawkes GPU plasma set layout",
            new Utils.BindingCounts { ImageSamplers = 2 }, DrawStages);

        Span<VkDescriptorSetLayout> layouts = stackalloc VkDescriptorSetLayout[2];
        layouts[0] = _flowSetLayout;
        layouts[1] = _voxelizer!.DescriptorSetLayout;
        Span<VkPushConstantRange> range = stackalloc VkPushConstantRange[1];
        range[0] = new VkPushConstantRange
        {
            StageFlags = VkShaderStageFlags.ComputeBit, Offset = ByteSize.Zero, Size = ByteSize.Of<ComputePush>(),
        };
        _computeLayout = renderer.Device.CreatePipelineLayout(layouts, range, null);

        layouts[0] = _drawSetLayout;
        range[0] = new VkPushConstantRange { StageFlags = DrawStages, Offset = ByteSize.Zero, Size = ByteSize.Of<DrawPush>() };
        _drawLayout = renderer.Device.CreatePipelineLayout(layouts[..1], range, null);
        _hasLayouts = true;
    }

    private void EnsureCompute()
    {
        if (_hasCompute) return;
        EnsureLayouts();
        Renderer renderer = Program.GetRenderer();
        VkPipeline Build(string id) =>
            ComputePipelineWrapper.BuildPipeline(_computeLayout, ModLibrary.Get<ShaderReference>(id), renderer);
        _maskPipeline = Build("SkyFawkes_GpuFlowMask_Comp");
        _stepPipeline = Build("SkyFawkes_GpuFlowStep_Comp");
        _fieldPipeline = Build("SkyFawkes_GpuFlowField_Comp");
        _hasCompute = true;
    }

    private void EnsureGrid()
    {
        if (_hasGrid && _builtCells == FlowCells) return;
        RetireGrid();
        Renderer renderer = Program.GetRenderer();
        int n = FlowCells;
        var extent = new VkExtent3D { Width = n, Height = n, Depth = 2 * n };
        _field = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes GPU field", extent, VkFormat.R16G16B16A16SFloat);
        _mask = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes GPU mask", extent, VkFormat.R32SFloat);
        // Two halves, two vec4 a cell, n * n * 2n cells.
        _state = renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
        {
            Name = "Sky Fawkes GPU flow state",
            BufferUsage = VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.TransferDstBit,
            BufferSize = ByteSize.Of<Vector4>(2 * 2 * 2 * n * n * n),
            AllocRequiredProperties = VkMemoryPropertyFlags.DeviceLocalBit,
        });
        _stats = renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
        {
            Name = "Sky Fawkes GPU flow statistics",
            BufferUsage = VkBufferUsageFlags.StorageBufferBit,
            BufferSize = ByteSize.Of<uint>(StatsHeaderWords + (n * n + 31) / 32),
            AllocRequiredProperties = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit,
        });
        _statsMemory = _stats.Map();

        var counts = new Utils.BindingCounts { StorageImages = 2, StorageBuffers = 2 };
        _flowPool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        _flowSet = renderer.Device.AllocateDescriptorSet(_flowPool, _flowSetLayout);
        Span<VkDescriptorImageInfo> images = stackalloc VkDescriptorImageInfo[2];
        images[0] = new VkDescriptorImageInfo { ImageView = _field.ImageView, ImageLayout = VkImageLayout.General };
        images[1] = new VkDescriptorImageInfo { ImageView = _mask.ImageView, ImageLayout = VkImageLayout.General };
        Span<VkDescriptorBufferInfo> buffers = stackalloc VkDescriptorBufferInfo[2];
        buffers[0] = new VkDescriptorBufferInfo { Buffer = _state.VkBuffer, Offset = ByteSize.Zero, Range = VK.WHOLE_SIZE };
        buffers[1] = new VkDescriptorBufferInfo { Buffer = _stats.VkBuffer, Offset = ByteSize.Zero, Range = VK.WHOLE_SIZE };
        Utils.WriteDescriptorSets(_flowSet, images, default, default, default, buffers, renderer);

        _builtCells = n;
        _half = 0;
        _fresh = true;
        _hasGrid = true;
    }

    private void EnsureDraw(RenderTarget target)
    {
        var key = (target.ColorFormat, target.Samples);
        if (_hasDraw && key == _drawKey) return;
        Renderer renderer = Program.GetRenderer();
        if (_hasDraw) RetiredResourceQueue.Retire(new Retired(_drawPipeline));
        _hasDraw = false;

        var blendAttachment = new VkPipelineColorBlendAttachmentState
        {
            BlendEnable = true,
            SrcColorBlendFactor = VkBlendFactor.One,
            DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
            ColorBlendOp = VkBlendOp.Add,
            SrcAlphaBlendFactor = VkBlendFactor.Zero,
            DstAlphaBlendFactor = VkBlendFactor.One,
            AlphaBlendOp = VkBlendOp.Add,
            ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit,
        };
        var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &blendAttachment };
        VkPipelineShaderStageCreateInfo* stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        stages[0] = Stage("SkyFawkes_GpuPlasma_Vert", VkShaderStageFlags.VertexBit);
        stages[1] = Stage("SkyFawkes_GpuPlasma_Frag", VkShaderStageFlags.FragmentBit);
        var vertexInput = new VkPipelineVertexInputStateCreateInfo();
        var multisample = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = target.Samples };
        var depth = new VkPipelineDepthStencilStateCreateInfo();
        VkFormat format = target.ColorFormat;
        var formats = new VkPipelineRenderingCreateInfo { ColorAttachmentCount = 1, ColorAttachmentFormats = &format };
        var info = new VkGraphicsPipelineCreateInfo
        {
            Next = &formats,
            Layout = _drawLayout,
            StageCount = 2,
            Stages = stages,
            DynamicState = renderer.DynamicStateInfo,
            ViewportState = renderer.ViewportState,
            VertexInputState = &vertexInput,
            InputAssemblyState = Presets.InputAssembly.TriangleList,
            RasterizationState = Presets.Rasterization.Fill.CullNone,
            MultisampleState = &multisample,
            DepthStencilState = &depth,
            ColorBlendState = &blend,
        };
        _drawPipeline = renderer.Device.CreateGraphicsPipeline(PipelineCaches.Shared, info, null);
        _drawKey = key;
        _hasDraw = true;
    }

    private static VkPipelineShaderStageCreateInfo Stage(string id, VkShaderStageFlags stage) => new()
    {
        Name = Presets.Entrypoint.Main,
        Stage = stage,
        Module = ModLibrary.Get<ShaderReference>(id).Shader ?? throw new InvalidOperationException($"shader '{id}' did not compile"),
    };

    /// <summary>The set the raymarch reads; a new one when the scene's depth image or the grid was rebuilt.</summary>
    private void EnsureDrawSet(RenderImage depth)
    {
        VkImageView view = depth.ImageView, field = _field!.ImageView;
        if (_hasDrawSet && view.VkHandle == _boundDepth.VkHandle && field.VkHandle == _boundField.VkHandle) return;
        Renderer renderer = Program.GetRenderer();
        if (_hasDrawSet) RetiredResourceQueue.Retire(_drawPool);
        var counts = new Utils.BindingCounts { ImageSamplers = 2 };
        _drawPool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        _drawSet = renderer.Device.AllocateDescriptorSet(_drawPool, _drawSetLayout);
        Span<VkDescriptorImageInfo> images = stackalloc VkDescriptorImageInfo[2];
        images[0] = new VkDescriptorImageInfo
        {
            ImageView = field, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal, Sampler = Program.LinearClampedSampler,
        };
        images[1] = new VkDescriptorImageInfo
        {
            ImageView = view, ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal, Sampler = Program.PointClampedSampler,
        };
        Utils.WriteDescriptorSets(_drawSet, default, images, default, default, default, renderer);
        (_boundDepth, _boundField, _hasDrawSet) = (view, field, true);
    }

    private void RetireGrid()
    {
        if (!_hasGrid) return;
        _hasGrid = false;
        _statsCountdown = -1;
        _statsMemory.Unmap();
        RetiredResourceQueue.Retire(_field!);
        RetiredResourceQueue.Retire(_mask!);
        RetiredResourceQueue.Retire(_state);
        RetiredResourceQueue.Retire(_stats);
        RetiredResourceQueue.Retire(_flowPool);
    }

    private sealed class Retired(params VkPipeline[] pipelines) : IDisposable
    {
        public void Dispose()
        {
            foreach (VkPipeline pipeline in pipelines) Program.GetRenderer().Device.DestroyPipeline(pipeline, null);
        }
    }

    /// <summary>With the device still alive (<c>Program.Dispose</c> prefix).</summary>
    public void Dispose()
    {
        Enabled = false;
        if (_voxelizer is null) return;
        Device device = Program.GetRenderer().Device;
        device.WaitIdle();
        _voxelView?.Dispose();
        _voxelizer.Dispose();
        if (_hasGrid)
        {
            _statsMemory.Unmap();
            _field!.Dispose();
            _mask!.Dispose();
            _state.Dispose();
            _stats.Dispose();
            _flowPool.Dispose();
        }

        if (_hasDrawSet) _drawPool.Dispose();
        if (_hasCompute) new Retired(_maskPipeline, _stepPipeline, _fieldPipeline).Dispose();
        if (_hasDraw) new Retired(_drawPipeline).Dispose();
        if (!_hasLayouts) return;
        device.DestroyPipelineLayout(_computeLayout, null);
        device.DestroyPipelineLayout(_drawLayout, null);
        device.DestroyDescriptorSetLayout(_flowSetLayout, null);
        device.DestroyDescriptorSetLayout(_drawSetLayout, null);
    }

    // ------------------------------------------------------------------ the test command

    /// <summary>Drops the pipelines, so the next frame builds them from the shaders' current modules, and any failure.</summary>
    internal void Rebuild()
    {
        if (_hasCompute) RetiredResourceQueue.Retire(new Retired(_maskPipeline, _stepPipeline, _fieldPipeline));
        if (_hasDraw) RetiredResourceQueue.Retire(new Retired(_drawPipeline));
        _hasCompute = _hasDraw = _failed = false;
        _error = null;
    }

    /// <summary>Starts the flow over.</summary>
    internal void Restart() => _fresh = true;

    internal void RequestStatistics()
    {
        _statistics = null;
        _statsWanted = true;
    }

    /// <summary>A few frames after the passes wrote them, when no frame in flight still does.</summary>
    private void ReadStatistics()
    {
        if (_statsCountdown < 0 || --_statsCountdown >= 0) return;
        ReadOnlySpan<uint> words = _statsMemory.AsSpan<uint>();
        int columns = 0;
        for (int i = StatsHeaderWords; i < words.Length; i++) columns += BitOperations.PopCount(words[i]);
        double area = (double)_cellSize * _cellSize;
        _statistics = new JsonObject
        {
            ["solidCells"] = words[0],
            ["solidVolume"] = words[0] * area * _cellSize,
            // Summed over the steps of one frame.
            ["repairedCellSteps"] = words[1],
            ["maxTemperature"] = words[2] / 1000.0,
            ["maxDensity"] = words[3] / 1000.0,
            ["frontalArea"] = columns * area,
        };
    }

    internal JsonObject State()
    {
        AeroVoxelVolume? volume = _volumes[0];
        return new JsonObject
        {
            ["enabled"] = Enabled,
            ["active"] = Active,
            ["classic"] = Classic,
            ["error"] = _error,
            ["source"] = Source.ToString(),
            ["voxelCells"] = VoxelCells,
            ["voxels"] = volume is null ? null : new JsonArray(volume.Cells.X, volume.Cells.Y, volume.Cells.Z),
            ["voxelSize"] = volume?.CellSize,
            ["voxelMeshes"] = volume?.MeshCount,
            ["voxelizations"] = _voxelizations,
            ["flowCells"] = new JsonArray(_builtCells, _builtCells, 2 * _builtCells),
            ["flowCellSize"] = _cellSize,
            ["boxLength"] = 2 * _builtCells * _cellSize,
            ["stepsPerFrame"] = StepsPerFrame,
            ["steps"] = _steps,
            ["mach"] = _mach,
            ["standoffMetres"] = _look.Standoff,
            ["gatherCpuMs"] = _gatherMs,
            ["recordCpuMs"] = _recordMs,
            ["drawRecordCpuMs"] = _drawRecordMs,
            ["gpu"] = new JsonObject
            {
                ["voxelize"] = Zone(_voxelTag),
                ["mask"] = Zone(_maskTag),
                ["solve"] = Zone(_solveTag),
                ["field"] = Zone(_fieldTag),
                ["raymarch"] = Zone(_drawTag),
                ["classicPlasma"] = Zone(GameProfiler.GpuTag),
            },
            ["statistics"] = _statistics?.DeepClone(),
        };
    }

    private static JsonObject Zone(ProfilerTag? tag)
    {
        var (last, average, frame, frames) = GameProfiler.Read(Profiler.Gpu, tag);
        return new JsonObject { ["lastMs"] = last, ["averageMs"] = average, ["frameMs"] = frame, ["frames"] = frames };
    }

    private static bool Begin(ProfilerTag? tag, CommandBuffer commands)
    {
        if (tag is null || !Profiler.Gpu.IsActive) return false;
        Profiler.Gpu.Begin(tag, commands);
        return true;
    }

    private static void End(bool open, CommandBuffer commands)
    {
        if (open) Profiler.Gpu.End(commands);
    }
}
