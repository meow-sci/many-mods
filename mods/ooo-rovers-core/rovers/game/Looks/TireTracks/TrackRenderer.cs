using System.Runtime.InteropServices;
using System.Text;
using Brutal;
using Brutal.Numerics;
using Brutal.Pointers.Extensions;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using MeowSci.ProjectedDecals;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>One dynamic rendering pass and one indexed instance draw, with a mapped vertex buffer per flight frame.</summary>
internal sealed unsafe class TrackRenderer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Instance
    {
        public float4 CentreStrength, RightWidth, ForwardLength, NormalDepth, Tread, Disturbance;
    }

    private readonly DecalTextureCache _textures = new("ooo-rovers-core");
    private readonly uint _atlas;
    private readonly Renderer _renderer;
    private readonly VkFormat _colourFormat, _depthFormat;
    private DescriptorSetLayoutEx? _depthLayout;
    private DescriptorPoolEx? _pool;
    private readonly VkDescriptorSet[] _sets;
    private readonly BufferEx[] _instances;
    private readonly MappedMemory[] _mapped;
    private BufferEx _vertices, _indices;
    private VkPipelineLayout _layout;
    private VkPipeline _pipeline;
    private bool _disposed;

    public TrackRenderer(Renderer renderer, VkFormat colourFormat, VkFormat depthFormat, int capacity)
    {
        _renderer = renderer;
        _colourFormat = colourFormat;
        _depthFormat = depthFormat;
        int frames = Math.Max(1, renderer.MaxFramesInFlight);
        _sets = new VkDescriptorSet[frames];
        _instances = new BufferEx[frames];
        _mapped = new MappedMemory[frames];
        try
        {
            DeviceEx device = renderer.Device;
            var binding = new VkDescriptorSetLayoutBinding
            {
                Binding = 0, DescriptorType = VkDescriptorType.CombinedImageSampler, DescriptorCount = 1,
                StageFlags = VkShaderStageFlags.FragmentBit,
            };
            _depthLayout = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo
                { Bindings = new Span<VkDescriptorSetLayoutBinding>(ref binding) }, null);
            var size = new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = frames };
            _pool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo
                { MaxSets = frames, PoolSizes = new Span<VkDescriptorPoolSize>(ref size) }, null);
            for (int i = 0; i < frames; i++)
            {
                _sets[i] = device.AllocateDescriptorSet(_pool, _depthLayout);
                _instances[i] = Buffer<Instance>("ooo-rovers-core-track-instances", capacity, VkBufferUsageFlags.VertexBufferBit);
                _mapped[i] = _instances[i].Map();
            }
            Span<VkDescriptorSetLayout> layouts = stackalloc VkDescriptorSetLayout[3]
                { GlobalShaderBindings.DescriptorSetLayout, _depthLayout, Program.Instance.BindlessTextures.DescriptorSetLayout };
            var push = new VkPushConstantRange { StageFlags = VkShaderStageFlags.FragmentBit,
                Offset = ByteSize.Zero, Size = ByteSize.Of<uint>() };
            _layout = device.CreatePipelineLayout(layouts, [push], null);
            _pipeline = BuildPipeline();
            BuildGeometry();
            string path = Path.Combine(Path.GetDirectoryName(typeof(TrackRenderer).Assembly.Location)!, "Tread.png");
            _atlas = (uint)(_textures.Resolve(path, out var state)
                ?? throw new InvalidDataException($"Cannot load {path}: {state} {_textures.LastError}"));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool Matches(Renderer renderer, RenderImage colour, RenderImage depth)
        => ReferenceEquals(_renderer, renderer) && colour.Format == _colourFormat && depth.Format == _depthFormat
            && renderer.MaxFramesInFlight == _sets.Length;

    internal int FrameSlots => _sets.Length;

    private BufferEx Buffer<T>(string name, int count, VkBufferUsageFlags usage) where T : unmanaged =>
        _renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
        {
            Name = name, BufferUsage = usage, BufferSize = ByteSize.Of<T>(count),
            AllocRequiredProperties = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit,
        });

    private void BuildGeometry()
    {
        Span<float3> vertices =
        [
            new(-.5f, -.5f, -.5f), new(.5f, -.5f, -.5f), new(.5f, .5f, -.5f), new(-.5f, .5f, -.5f),
            new(-.5f, -.5f, .5f), new(.5f, -.5f, .5f), new(.5f, .5f, .5f), new(-.5f, .5f, .5f),
        ];
        Span<ushort> indices =
        [
            4, 5, 6, 4, 6, 7, 0, 3, 2, 0, 2, 1, 1, 2, 6, 1, 6, 5,
            0, 4, 7, 0, 7, 3, 3, 7, 6, 3, 6, 2, 0, 1, 5, 0, 5, 4,
        ];
        _vertices = Buffer<float3>("ooo-rovers-core-track-cube", vertices.Length, VkBufferUsageFlags.VertexBufferBit);
        _indices = Buffer<ushort>("ooo-rovers-core-track-indices", indices.Length, VkBufferUsageFlags.IndexBufferBit);
        using (var mapped = _vertices.Map()) vertices.CopyTo(mapped.AsSpan<float3>());
        using (var mapped = _indices.Map()) indices.CopyTo(mapped.AsSpan<ushort>());
    }

    private VkShaderModule Compile(string source, string file, VkShaderStageFlags stage)
    {
        var reference = ModLibrary.Get<ShaderReference>("GridFrag")
            ?? throw new InvalidOperationException("GridFrag is missing");
        string path = Path.Combine(Path.GetDirectoryName(reference.ModPath)!, file);
        return ShaderModuleUtils.FromString(_renderer.Device, Encoding.UTF8.GetBytes(source), stage, null,
            Encoding.UTF8.GetBytes(path + "\0"));
    }

    private VkPipeline BuildPipeline()
    {
        DeviceEx device = _renderer.Device;
        VkShaderModule vertex = Compile(TrackShaders.Vertex, "ooo-rovers-core-track.vert", VkShaderStageFlags.VertexBit);
        VkShaderModule fragment = default;
        try
        {
            fragment = Compile(TrackShaders.Fragment, "ooo-rovers-core-track.frag", VkShaderStageFlags.FragmentBit);
            Span<VkPipelineShaderStageCreateInfo> stages = stackalloc VkPipelineShaderStageCreateInfo[2]
            {
                new() { Name = "main"u8.AsPointer(), Module = vertex, Stage = VkShaderStageFlags.VertexBit },
                new() { Name = "main"u8.AsPointer(), Module = fragment, Stage = VkShaderStageFlags.FragmentBit },
            };
            using var input = new VertexInput(2, 6)
                .AddBinding(0, ByteSize.Of<float3>(), VkVertexInputRate.Vertex)
                .AddBinding(1, ByteSize.Of<Instance>(), VkVertexInputRate.Instance)
                .AddAttribute(0, 0, VkFormat.R32G32B32SFloat, ByteSize.Zero);
            for (int i = 0; i < 6; i++)
                input.AddAttribute(i + 1, 1, VkFormat.R32G32B32A32SFloat, ByteSize.Of<float4>(i));
            input.Check();

            // The planet prepass leaves stencil 0. KSA's part, generic, spline and other deferred-mesh
            // prepasses write 1 or 2. A read-only stencil test avoids projecting onto those foreground objects.
            var stencil = new VkStencilOpState { CompareOp = VkCompareOp.Equal, CompareMask = -1, Reference = 0 };
            var depthStencil = new VkPipelineDepthStencilStateCreateInfo
                { StencilTestEnable = true, Front = stencil, Back = stencil };
            var blend = new VkPipelineColorBlendAttachmentState
            {
                BlendEnable = true, SrcColorBlendFactor = VkBlendFactor.DstColor,
                DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha, DstAlphaBlendFactor = VkBlendFactor.One,
                ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit,
            };
            var blending = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &blend };
            var samples = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = VkSampleCountFlags._1Bit };
            VkFormat colour = _colourFormat;
            var rendering = new VkPipelineRenderingCreateInfo
            {
                ColorAttachmentCount = 1, ColorAttachmentFormats = &colour,
                StencilAttachmentFormat = _depthFormat, DepthAttachmentFormat = VkFormat.Undefined,
            };
            var pipeline = new VkGraphicsPipelineCreateInfo
            {
                Layout = _layout, Next = &rendering, RenderPass = VkRenderPass.NullHandle,
                StageCount = stages.Length, Stages = stages.AsPointer(),
                DynamicState = _renderer.DynamicStateInfo, ViewportState = _renderer.ViewportState,
                VertexInputState = input, InputAssemblyState = Presets.InputAssembly.TriangleList,
                RasterizationState = Presets.Rasterization.Fill.CullFront, DepthStencilState = &depthStencil,
                ColorBlendState = &blending, MultisampleState = &samples,
            };
            return device.CreateGraphicsPipeline(default(VkPipelineCache), pipeline, null);
        }
        finally
        {
            device.DestroyShaderModule(vertex, null);
            if (!fragment.IsNull()) device.DestroyShaderModule(fragment, null);
        }
    }

    public void Record(CommandBuffer command, RenderTarget target, RenderImage depth, RenderImage colour,
        ReadOnlySpan<Instance> instances)
    {
        if (_disposed || instances.IsEmpty) return;
        int slot = Program.Instance.ResourceFrameIndex % _sets.Length;
        instances.CopyTo(_mapped[slot].AsSpan<Instance>());
        VkDescriptorSet depthSet = _sets[slot];
        var image = new VkDescriptorImageInfo
        {
            ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal,
            ImageView = depth.ImageView, Sampler = Program.PointClampedSampler,
        };
        var write = new VkWriteDescriptorSet
        {
            DescriptorType = VkDescriptorType.CombinedImageSampler, DstSet = depthSet, DstBinding = 0,
            DescriptorCount = 1, ImageInfo = &image,
        };
        _renderer.Device.UpdateDescriptorSets(new ReadOnlySpan<VkWriteDescriptorSet>(ref write), default(ReadOnlySpan<VkCopyDescriptorSet>));

        Span<VkImageMemoryBarrier2> barrierImages = stackalloc VkImageMemoryBarrier2[2];
        var barriers = new BarrierBatch(barrierImages);
        barriers.Add(depth, ImageBarrierInfo.Presets.DepthStencilAttachmentReadF);
        barriers.Add(colour, ImageBarrierInfo.Presets.ColorAttachmentReadWrite, 0, inForceBarrier: true);
        barriers.SubmitAndFlush(command);
        var attachment = new VkRenderingAttachmentInfo
        {
            ImageView = colour.ImageView, ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Load, StoreOp = VkAttachmentStoreOp.Store,
        };
        var stencil = new VkRenderingAttachmentInfo
        {
            ImageView = depth.GetRenderView(), ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal,
            LoadOp = VkAttachmentLoadOp.Load, StoreOp = VkAttachmentStoreOp.Store,
        };
        var rendering = new VkRenderingInfo
        {
            RenderArea = new VkRect2D { Extent = target.Extent }, LayerCount = 1,
            ColorAttachmentCount = 1, ColorAttachments = &attachment, StencilAttachment = &stencil,
        };
        command.BeginRendering(in rendering);
        try
        {
            command.BindPipeline(VkPipelineBindPoint.Graphics, _pipeline);
            Program.SetViewport(command);
            var globalSet = GlobalShaderBindings.DescriptorSet(Program.MainViewport.ShaderSlot);
            command.BindDescriptorSets(VkPipelineBindPoint.Graphics, _layout, 0,
                new ReadOnlySpan<VkDescriptorSet>(ref globalSet), default(Span<ByteSize32>));
            command.BindDescriptorSets(VkPipelineBindPoint.Graphics, _layout, 1,
                new ReadOnlySpan<VkDescriptorSet>(ref depthSet), default(Span<ByteSize32>));
            var atlasSet = Program.Instance.BindlessTextures.DescriptorSet;
            command.BindDescriptorSets(VkPipelineBindPoint.Graphics, _layout, 2,
                new ReadOnlySpan<VkDescriptorSet>(ref atlasSet), default(Span<ByteSize32>));
            command.PushConstants(_layout, VkShaderStageFlags.FragmentBit, ByteSize.Zero, _atlas);
            Span<VkBuffer> buffers = stackalloc VkBuffer[2] { _vertices.VkBuffer, _instances[slot].VkBuffer };
            Span<ByteSize64> offsets = stackalloc ByteSize64[2]
                { (ByteSize64)_vertices.BindOffset, (ByteSize64)_instances[slot].BindOffset };
            command.BindVertexBuffers(0, buffers, offsets);
            command.BindIndexBuffer(_indices.VkBuffer, (ByteSize64)_indices.BindOffset, VkIndexType.UInt16);
            command.DrawIndexed(36, instances.Length, 0, 0, 0);
        }
        finally
        {
            command.EndRendering();
        }
    }

    // Callers wait for in-flight frames before disposal. Construction faults cannot have submitted any of these objects.
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var device = _renderer.Device;
        if (!_pipeline.IsNull()) device.DestroyPipeline(_pipeline, null);
        if (!_layout.IsNull()) device.DestroyPipelineLayout(_layout, null);
        if (!_vertices.IsNull()) _vertices.Dispose();
        if (!_indices.IsNull()) _indices.Dispose();
        for (int i = 0; i < _instances.Length; i++)
        {
            if (!_mapped[i].MapPtr.IsNull()) _mapped[i].Dispose();
            if (!_instances[i].IsNull()) _instances[i].Dispose();
        }
        _textures.DisposeAll();
        _pool?.Dispose();
        _depthLayout?.Dispose();
    }
}
