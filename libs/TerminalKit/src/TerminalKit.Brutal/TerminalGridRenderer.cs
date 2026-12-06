using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;
using TerminalKit.Text.Atlas;
using TerminalKit.Text.Gpu;
using TerminalKit.Text.Grid;

namespace TerminalKit.Brutal;

/// <summary>Construction options for <see cref="TerminalGridRenderer"/>.</summary>
public sealed class TerminalGridRendererOptions
{
    /// <summary>
    /// The host's frames in flight: when <see cref="TerminalGridRenderer.BeginFrame"/> starts frame N,
    /// every frame before N - FramesInFlight must have completed on the GPU. KSA: <c>Renderer.MaxFramesInFlight</c> (2).
    /// </summary>
    public int FramesInFlight { get; init; } = 2;

    /// <summary>
    /// The hb-gpu GLSL sources by index (0 fragment helpers, 1 draw fragment, 2 paint fragment), or
    /// null for none. Default (null provider): read from the fontstack native library
    /// (<c>fs_gpu_shader</c>); if it cannot be loaded, outline and paint instances draw nothing.
    /// </summary>
    public Func<int, string?>? HbGpuShaderSource { get; init; }

    /// <summary>Optional pipeline cache for pipeline creation (KSA: <c>PipelineCaches.Shared</c>).</summary>
    public VkPipelineCache PipelineCache { get; init; }
}

/// <summary>
/// The GPU half of the TerminalKit grid renderer on BRUTAL (Vulkan): runtime-compiled shaders, one
/// pipeline per <see cref="GridDrawTarget"/>, the shared glyph mirrors (<see cref="Resources"/>), per-grid
/// instance buffers (<see cref="GridGpuHandle"/>) and the draw call. Engine-agnostic: the host passes
/// the command buffer and target of every draw, and calls <see cref="BeginFrame"/> once per frame.
/// <para>
/// <b>Threading:</b> render thread only (the thread that records the command buffers and builds the
/// grids). <b>Allocation:</b> none per frame in steady state; buffers are created only when something
/// grows, and freed <see cref="SlotCount"/> frames after they were retired.
/// </para>
/// </summary>
public sealed unsafe class TerminalGridRenderer : IDisposable
{
    private const int SharedSetsPerPool = 8;
    private const int GridSetsPerPool = 64;

    private readonly VkShaderModule _vertex;
    private readonly VkShaderModule _fragment;
    private readonly DescriptorSetLayoutEx _sharedLayout;
    private readonly DescriptorSetLayoutEx _gridLayout;
    private readonly DescriptorSetAllocator _sharedSets;
    private readonly DescriptorSetAllocator _gridSets;
    private readonly VkPipelineCache _pipelineCache;
    private readonly Dictionary<GridDrawTarget, VkPipeline> _pipelines = new();
    private readonly List<Retired> _retired = new(32);
    private GridDrawTarget _lastTarget;
    private VkPipeline _lastPipeline;
    private ulong _hostFrame = ulong.MaxValue;
    private ulong _frame;
    private int _slot;
    private bool _disposed;

    /// <summary>
    /// Creates the renderer and compiles the shaders (first instance per process only). Any store may be
    /// null when the host never draws that kind (a 16-byte placeholder is bound in its place).
    /// </summary>
    /// <param name="device">The Vulkan device (KSA: <c>Renderer.Device</c>).</param>
    /// <param name="allocator">The device's VMA allocator (KSA: <c>Renderer.Allocator</c>).</param>
    /// <param name="maskAtlas">The R8 coverage atlas.</param>
    /// <param name="colorAtlas">The RGBA8 premultiplied colour atlas.</param>
    /// <param name="glyphStore">The hb-gpu glyph store.</param>
    /// <param name="options">Frames in flight, hb-gpu source override, pipeline cache.</param>
    public TerminalGridRenderer(Device device, IVmaAllocator allocator, GlyphAtlas? maskAtlas, GlyphAtlas? colorAtlas,
        GpuGlyphStore? glyphStore, TerminalGridRendererOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(allocator);
        options ??= new TerminalGridRendererOptions();
        Device = device;
        Allocator = allocator;
        FramesInFlight = Math.Max(1, options.FramesInFlight);
        SlotCount = FramesInFlight + 1;
        _pipelineCache = options.PipelineCache;

        try
        {
            GridShaders.GetSpirv(options.HbGpuShaderSource, out byte[] vertex, out byte[] fragment, out bool hbGpu);
            HbGpuAvailable = hbGpu;
            _vertex = CreateShaderModule(vertex);
            _fragment = CreateShaderModule(fragment);

            Span<VkDescriptorSetLayoutBinding> shared = stackalloc VkDescriptorSetLayoutBinding[3];
            for (int i = 0; i < shared.Length; i++)
            {
                shared[i] = new VkDescriptorSetLayoutBinding
                {
                    Binding = i,
                    DescriptorType = VkDescriptorType.StorageBuffer,
                    DescriptorCount = 1,
                    StageFlags = VkShaderStageFlags.FragmentBit,
                };
            }

            _sharedLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo { Bindings = shared }, null);

            var grid = new VkDescriptorSetLayoutBinding
            {
                Binding = 0,
                DescriptorType = VkDescriptorType.StorageBuffer,
                DescriptorCount = 1,
                StageFlags = VkShaderStageFlags.VertexBit,
            };
            _gridLayout = device.CreateDescriptorSetLayout(
                new DescriptorSetLayoutEx.CreateInfo { Bindings = new Span<VkDescriptorSetLayoutBinding>(ref grid) }, null);

            Span<VkDescriptorSetLayout> layouts = stackalloc VkDescriptorSetLayout[2];
            layouts[0] = _sharedLayout;
            layouts[1] = _gridLayout;
            var push = new VkPushConstantRange
            {
                StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit,
                Offset = default,
                Size = (ByteSize32)sizeof(GridPushConstants),
            };
            PipelineLayout = device.CreatePipelineLayout(layouts, new ReadOnlySpan<VkPushConstantRange>(ref push), null);

            _sharedSets = new DescriptorSetAllocator(device, _sharedLayout, 3, SharedSetsPerPool);
            _gridSets = new DescriptorSetAllocator(device, _gridLayout, 1, GridSetsPerPool);
            Resources = new TerminalGpuResources(this, maskAtlas, colorAtlas, glyphStore);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public Device Device { get; }

    public IVmaAllocator Allocator { get; }

    public int FramesInFlight { get; }

    /// <summary>Per-grid buffer slots: <see cref="FramesInFlight"/> + 1, one frame of margin.</summary>
    public int SlotCount { get; }

    /// <summary>The mirrored glyph stores (descriptor set 0).</summary>
    public TerminalGpuResources Resources { get; } = null!;

    /// <summary>False when the hb-gpu GLSL could not be loaded: Outline and Paint instances draw nothing.</summary>
    public bool HbGpuAvailable { get; }

    /// <summary>Set 0: the glyph stores; set 1: one grid's instances. Push constants: 112 bytes, both stages.</summary>
    public VkPipelineLayout PipelineLayout { get; }

    /// <summary>Retired buffers and sets waiting for the GPU to finish with them.</summary>
    public int PendingReleases => _retired.Count;

    /// <summary>
    /// Starts a frame: picks the frame slot and frees what was retired <see cref="SlotCount"/> frames
    /// ago. Call it once per frame before any draw (calling again with the same
    /// <paramref name="frameNumber"/> does nothing, so several hooks may call it). The host guarantees
    /// that when frame N begins, frames up to N - <see cref="FramesInFlight"/> have completed.
    /// </summary>
    /// <param name="frameNumber">Any number that changes every frame (KSA: <c>Renderer.FrameCount</c>).</param>
    public void BeginFrame(ulong frameNumber)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (frameNumber == _hostFrame)
        {
            return;
        }

        _hostFrame = frameNumber;
        _frame++;
        _slot = (int)(_frame % (ulong)SlotCount);
        for (int i = _retired.Count - 1; i >= 0; i--)
        {
            var r = _retired[i];
            if (_frame >= r.Frame + (ulong)SlotCount)
            {
                Release(r);
                _retired[i] = _retired[^1];
                _retired.RemoveAt(_retired.Count - 1);
            }
        }
    }

    /// <summary>A new grid's GPU state; dispose it with the grid.</summary>
    public GridGpuHandle CreateGrid()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new GridGpuHandle(this, SlotCount);
    }

    /// <summary>
    /// Records one instanced draw of <paramref name="geometry"/> (backgrounds first, then text, as
    /// built) into <paramref name="commandBuffer"/>, which must be inside a dynamic-rendering scope
    /// matching <paramref name="target"/>. Uploads changed glyphs and instances first. Binds its own
    /// pipeline, descriptor sets and push constants; does <b>not</b> set the viewport or scissor
    /// (dynamic state the host or <see cref="ImGuiGridBridge"/> sets). Allocates nothing.
    /// </summary>
    /// <param name="commandBuffer">The command buffer being recorded.</param>
    /// <param name="target">The scope's attachment formats and kind.</param>
    /// <param name="grid">The grid's GPU state.</param>
    /// <param name="geometry">The grid's built quads.</param>
    /// <param name="transform">Grid pixels (origin top-left, y down) to clip space, row-vector convention.</param>
    /// <param name="clipRect">Fragments outside (x0, y0, x1, y1), in grid pixels, are dropped (except NoClip instances).</param>
    /// <param name="brightness">Linear-output colour multiplier (an emissive screen in an HDR scene); 1 on screen.</param>
    /// <param name="flags">Sampling options.</param>
    public void Draw(CommandBuffer commandBuffer, in GridDrawTarget target, GridGpuHandle grid, GridGeometry geometry,
        in float4x4 transform, in float4 clipRect, float brightness = 1f, GridDrawFlags flags = GridDrawFlags.None)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (grid.IsDisposed)
        {
            return;
        }

        Resources.Sync();
        int count = grid.Prepare(_slot, _frame, geometry, out var gridSet);
        if (count <= 0)
        {
            return;
        }

        var pipeline = GetPipeline(target);
        commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, pipeline);

        Span<VkDescriptorSet> sets = stackalloc VkDescriptorSet[2];
        sets[0] = Resources.DescriptorSet;
        sets[1] = gridSet;
        commandBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, PipelineLayout, 0, sets, default);

        uint mode = 0;
        if (target.LinearOutput)
        {
            mode |= GridPushConstants.ModeLinearOutput;
        }

        if (target.Kind != GridTargetKind.Screen || (flags & GridDrawFlags.BilinearAtlas) != 0)
        {
            mode |= GridPushConstants.ModeBilinear;
        }

        var push = new GridPushConstants
        {
            Transform = transform,
            Clip = clipRect,
            Params = new float4(target.LinearOutput ? brightness : 1f, 0f, 0f, 0f),
            Mode = mode,
            MaskAtlasWidth = Resources.MaskWidth,
            ColorAtlasWidth = Resources.ColorWidth,
        };
        commandBuffer.PushConstants(PipelineLayout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, 0,
            MemoryMarshal.AsBytes(new ReadOnlySpan<GridPushConstants>(ref push)));
        commandBuffer.Draw(6, count, 0, 0);
    }

    /// <summary>The pipeline for a target, created on first use and cached (create ahead of time to avoid a hitch).</summary>
    public VkPipeline GetPipeline(in GridDrawTarget target)
    {
        if (!_lastPipeline.IsNull() && _lastTarget == target)
        {
            return _lastPipeline;
        }

        if (!_pipelines.TryGetValue(target, out var pipeline))
        {
            pipeline = CreatePipeline(target);
            _pipelines[target] = pipeline;
        }

        _lastTarget = target;
        _lastPipeline = pipeline;
        return pipeline;
    }

    /// <summary>
    /// Destroys every GPU object at once. The device must be idle and still alive: never call this
    /// at process shutdown after the host destroyed the device (a driver access violation cannot be
    /// caught); just drop the renderer then.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var r in _retired)
        {
            Release(r);
        }

        _retired.Clear();
        Resources?.Dispose();
        foreach (var pipeline in _pipelines.Values)
        {
            Device.DestroyPipeline(pipeline, null);
        }

        _pipelines.Clear();
        _lastPipeline = default;
        _gridSets?.Dispose();
        _sharedSets?.Dispose();
        if (!PipelineLayout.IsNull())
        {
            Device.DestroyPipelineLayout(PipelineLayout, null);
        }

        _gridLayout?.Dispose();
        _sharedLayout?.Dispose();
        if (!_fragment.IsNull())
        {
            Device.DestroyShaderModule(_fragment, null);
        }

        if (!_vertex.IsNull())
        {
            Device.DestroyShaderModule(_vertex, null);
        }
    }

    // ---- internal services for the resources and grid handles ----

    internal GpuBuffer CreateStorageBuffer(long bytes) => GpuBuffer.Create(Allocator, bytes, VkBufferUsageFlags.StorageBufferBit);

    internal void RetireBuffer(GpuBuffer buffer)
    {
        if (_disposed)
        {
            buffer.Destroy(Allocator);
            return;
        }

        _retired.Add(new Retired { Buffer = buffer, Frame = _frame });
    }

    internal void RetireSharedSet(VkDescriptorSet set) => RetireSet(set, RetiredKind.SharedSet);

    internal void RetireGridSet(VkDescriptorSet set) => RetireSet(set, RetiredKind.GridSet);

    internal VkDescriptorSet AllocateSharedSet(in GpuBuffer mask, in GpuBuffer color, in GpuBuffer store)
    {
        var set = _sharedSets.Allocate();
        Span<VkDescriptorBufferInfo> infos = stackalloc VkDescriptorBufferInfo[3];
        infos[0] = BufferInfo(mask);
        infos[1] = BufferInfo(color);
        infos[2] = BufferInfo(store);
        Span<VkWriteDescriptorSet> writes = stackalloc VkWriteDescriptorSet[3];
        fixed (VkDescriptorBufferInfo* p = infos)
        {
            for (int i = 0; i < 3; i++)
            {
                writes[i] = new VkWriteDescriptorSet
                {
                    DstSet = set,
                    DstBinding = i,
                    DescriptorCount = 1,
                    DescriptorType = VkDescriptorType.StorageBuffer,
                    BufferInfo = p + i,
                };
            }

            Device.UpdateDescriptorSets(writes, default);
        }

        return set;
    }

    internal VkDescriptorSet AllocateGridSet() => _gridSets.Allocate();

    internal void WriteGridSet(VkDescriptorSet set, in GpuBuffer instances)
    {
        var info = BufferInfo(instances);
        var write = new VkWriteDescriptorSet
        {
            DstSet = set,
            DstBinding = 0,
            DescriptorCount = 1,
            DescriptorType = VkDescriptorType.StorageBuffer,
            BufferInfo = &info,
        };
        Device.UpdateDescriptorSets(new ReadOnlySpan<VkWriteDescriptorSet>(ref write), default);
    }

    private void RetireSet(VkDescriptorSet set, RetiredKind kind)
    {
        if (_disposed || set.IsNull())
        {
            return; // the pools die with the renderer
        }

        _retired.Add(new Retired { Set = set, Kind = kind, Frame = _frame });
    }

    private void Release(in Retired r)
    {
        switch (r.Kind)
        {
            case RetiredKind.Buffer:
                var buffer = r.Buffer;
                buffer.Destroy(Allocator);
                break;
            case RetiredKind.SharedSet:
                _sharedSets.Release(r.Set);
                break;
            case RetiredKind.GridSet:
                _gridSets.Release(r.Set);
                break;
        }
    }

    private static VkDescriptorBufferInfo BufferInfo(in GpuBuffer buffer) => new()
    {
        Buffer = buffer.Buffer,
        Offset = default,
        Range = (ByteSize64)(ulong)buffer.Size,
    };

    private VkShaderModule CreateShaderModule(byte[] spirv)
    {
        fixed (byte* code = spirv)
        {
            var info = new VkShaderModuleCreateInfo
            {
                Code = (int*)code,
                CodeSize = (ByteSize64)(ulong)spirv.Length,
            };
            return Device.CreateShaderModule(in info, null);
        }
    }

    private VkPipeline CreatePipeline(in GridDrawTarget target)
    {
        var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        byte* entry = stackalloc byte[5] { (byte)'m', (byte)'a', (byte)'i', (byte)'n', 0 };
        stages[0] = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.VertexBit, Module = _vertex, Name = entry };
        stages[1] = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.FragmentBit, Module = _fragment, Name = entry };

        VkFormat colorFormat = target.ColorFormat;
        var rendering = new VkPipelineRenderingCreateInfo
        {
            ViewMask = 0,
            ColorAttachmentCount = 1,
            ColorAttachmentFormats = &colorFormat,
            DepthAttachmentFormat = target.DepthFormat,
            StencilAttachmentFormat = VkFormat.Undefined,
        };

        var vertexInput = new VkPipelineVertexInputStateCreateInfo();
        var inputAssembly = new VkPipelineInputAssemblyStateCreateInfo { Topology = VkPrimitiveTopology.TriangleList };
        var viewport = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
        var raster = new VkPipelineRasterizationStateCreateInfo
        {
            PolygonMode = VkPolygonMode.Fill,
            CullMode = VkCullModeFlags.None,
            FrontFace = VkFrontFace.CounterClockwise,
            LineWidth = 1f,
        };
        var multisample = new VkPipelineMultisampleStateCreateInfo
        {
            RasterizationSamples = target.Samples == VkSampleCountFlags.None ? VkSampleCountFlags._1Bit : target.Samples,
        };

        bool depthTest = target.Kind == GridTargetKind.WorldDepthTested && target.DepthFormat != VkFormat.Undefined;
        var depth = new VkPipelineDepthStencilStateCreateInfo
        {
            DepthTestEnable = depthTest,
            DepthWriteEnable = false,
            DepthCompareOp = depthTest ? VkCompareOp.GreaterOrEqual : VkCompareOp.Always, // reverse-Z
            DepthBoundsTestEnable = false,
            StencilTestEnable = false,
        };

        // Premultiplied alpha everywhere. On a gamma UNORM UI target this is exactly ImGui's straight
        // (SrcAlpha, 1-SrcAlpha) blend, because the shader outputs gamma colour times alpha.
        var blend = new VkPipelineColorBlendAttachmentState
        {
            BlendEnable = true,
            SrcColorBlendFactor = VkBlendFactor.One,
            DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
            ColorBlendOp = VkBlendOp.Add,
            SrcAlphaBlendFactor = VkBlendFactor.One,
            DstAlphaBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
            AlphaBlendOp = VkBlendOp.Add,
            ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit | VkColorComponentFlags.ABit,
        };
        var colorBlend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &blend };

        var dynamicStates = stackalloc VkDynamicState[2] { VkDynamicState.Viewport, VkDynamicState.Scissor };
        var dynamic = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dynamicStates };

        var info = new VkGraphicsPipelineCreateInfo
        {
            Next = &rendering,
            StageCount = 2,
            Stages = stages,
            VertexInputState = &vertexInput,
            InputAssemblyState = &inputAssembly,
            ViewportState = &viewport,
            RasterizationState = &raster,
            MultisampleState = &multisample,
            DepthStencilState = &depth,
            ColorBlendState = &colorBlend,
            DynamicState = &dynamic,
            Layout = PipelineLayout,
        };

        return Device.CreateGraphicsPipeline(_pipelineCache, info, null);
    }

    private enum RetiredKind : byte
    {
        Buffer,
        SharedSet,
        GridSet,
    }

    private struct Retired
    {
        public GpuBuffer Buffer;
        public VkDescriptorSet Set;
        public RetiredKind Kind;
        public ulong Frame;
    }
}
