using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using SkyFawkes.Gpu;

namespace SkyFawkes.Rendering;

/// <summary>Pipelines, and the memory all craft share: the noise, the half-resolution glow and the draws' parameters.</summary>
internal sealed unsafe partial class PlasmaRenderer
{
    private const VkShaderStageFlags DrawStages = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit;
    private const VkFormat GlowFormat = VkFormat.R16G16B16A16SFloat;
    private const int NoiseCells = 64;

    /// <summary>The most draws in one frame: craft times views.</summary>
    private const int MaxDraws = 256;

    /// <summary>Frames a view's descriptor set is kept without being used.</summary>
    private const int ViewSetLife = 600;

    /// <summary>The compute passes, in the order of their shaders in <see cref="ShaderIds"/>.</summary>
    private enum Pass
    {
        Noise, Seed, Turn, Solid, Walls, Step, Field, Bricks, Pick, Emitters, Streams, Passes,
    }

    private enum Draws
    {
        Glow, Join, Streamers, Sparks, Kinds,
    }

    /// <summary>Compute passes first, then a vertex and a fragment shader for each of <see cref="Draws"/>.</summary>
    private static readonly string[] ShaderIds =
    [
        "SkyFawkes_GasNoise_Comp", "SkyFawkes_GasSeed_Comp", "SkyFawkes_GasTurn_Comp", "SkyFawkes_GasSolid_Comp",
        "SkyFawkes_GasWalls_Comp", "SkyFawkes_GasStep_Comp", "SkyFawkes_GasField_Comp", "SkyFawkes_GasBricks_Comp", "SkyFawkes_GasPick_Comp",
        "SkyFawkes_GasEmitters_Comp", "SkyFawkes_GasStreams_Comp",
        "SkyFawkes_Glow_Vert", "SkyFawkes_Glow_Frag", "SkyFawkes_GlowJoin_Vert", "SkyFawkes_GlowJoin_Frag",
        "SkyFawkes_Streamer_Vert", "SkyFawkes_Streamer_Frag", "SkyFawkes_Spark_Vert", "SkyFawkes_Spark_Frag",
    ];

    private readonly ShaderReference?[] _shaders = new ShaderReference?[ShaderIds.Length];
    private readonly VkShaderModule[] _modules = new VkShaderModule[ShaderIds.Length];
    private readonly VkPipeline[] _passes = new VkPipeline[(int)Pass.Passes];
    private VkPipeline _glowPipeline, _plumePipeline, _upPipeline;
    private readonly Dictionary<(VkFormat, VkSampleCountFlags), VkPipeline[]> _viewPipelines = [];
    private readonly List<ViewSet> _viewSets = new(4);

    private DescriptorSetLayoutEx _computeSetLayout = null!, _noiseSetLayout = null!, _viewSetLayout = null!, _boxSetLayout = null!;
    private VkPipelineLayout _noiseLayout, _gasLayout, _pairLayout, _voxelLayout, _glowLayout;
    private RenderImage _noise = null!;
    private DescriptorPoolEx _noisePool = null!;
    private VkDescriptorSet _noiseSet;
    private BufferEx _crafts;
    private MappedMemory _craftsMemory;
    private RenderImage? _half, _quarter;
    private int _halfWidth, _halfHeight;
    private bool _hasShared, _hasPasses, _noiseReady;

    /// <summary>The set of the draws' shared inputs for one view.</summary>
    private sealed class ViewSet : IDisposable
    {
        public RenderImage Depth = null!, Half = null!;
        public int DepthGeneration;
        public DescriptorPoolEx Pool = null!;
        public VkDescriptorSet Set;
        public ulong Frame;

        public void Dispose() => Pool.Dispose();
    }

    private sealed class RetiredPipelines(params VkPipeline[] pipelines) : IDisposable
    {
        public void Dispose()
        {
            foreach (VkPipeline pipeline in pipelines) Program.GetRenderer().Device.DestroyPipeline(pipeline, null);
        }
    }

    /// <summary>Times the pipelines were rebuilt because the game had recompiled a shader.</summary>
    public int ShaderReloads { get; private set; }

    private VkPipelineLayout LayoutOf(Pass pass) => pass switch
    {
        Pass.Noise => _noiseLayout,
        Pass.Seed => _pairLayout,
        Pass.Solid or Pass.Pick or Pass.Emitters => _voxelLayout,
        _ => _gasLayout,
    };

    private void EnsureGpu(Renderer renderer, VkDescriptorSetLayout voxelSetLayout)
    {
        if (!_hasShared)
        {
            CreateShared(renderer, voxelSetLayout);
            _hasShared = true;
        }

        if (_hasPasses && !ShadersChanged()) return;
        if (_hasPasses)
        {
            ShaderReloads++;
            RestartGas();       // a settled craft would keep what the old shaders made
        }
        RetirePipelines();
        for (int i = 0; i < ShaderIds.Length; i++) _modules[i] = Module(i);
        for (int i = 0; i < _passes.Length; i++)
        {
            _passes[i] = ComputePipelineWrapper.BuildPipeline(LayoutOf((Pass)i), _shaders[i]!, renderer);
        }

        _glowPipeline = BuildDraw(renderer, Draws.Glow, GlowFormat, VkSampleCountFlags._1Bit, onScreen: false);
        _plumePipeline = BuildDraw(renderer, Draws.Streamers, GlowFormat, VkSampleCountFlags._1Bit, onScreen: false);
        _upPipeline = BuildDraw(renderer, Draws.Join, GlowFormat, VkSampleCountFlags._1Bit, onScreen: false);
        _hasPasses = true;
    }

    /// <summary>Whether the game has compiled any of the shaders anew since the pipelines were built.</summary>
    private bool ShadersChanged()
    {
        for (int i = 0; i < ShaderIds.Length; i++)
        {
            if (_shaders[i]?.Shader is { } module && module.VkHandle != _modules[i].VkHandle) return true;
        }

        return false;
    }

    private VkShaderModule Module(int index)
    {
        string id = ShaderIds[index];
        if (_shaders[index] is null && (!ModLibrary.TryGet(id, out _shaders[index]) || _shaders[index] is null))
        {
            throw new InvalidOperationException($"shader '{id}' is not registered (check Assets/sky-fawkes.xml and mod.toml)");
        }

        return _shaders[index]!.Shader ?? throw new InvalidOperationException($"shader '{id}' did not compile (see the game's content errors)");
    }

    private void CreateShared(Renderer renderer, VkDescriptorSetLayout voxelSetLayout)
    {
        _computeSetLayout = Utils.BuildDescriptorSetLayout(renderer, "Sky Fawkes gas set layout", GasBox.ComputeBindings);
        _noiseSetLayout = Utils.BuildDescriptorSetLayout(renderer, "Sky Fawkes noise set layout", new Utils.BindingCounts { StorageImages = 1 });
        _viewSetLayout = Utils.BuildDescriptorSetLayout(renderer, "Sky Fawkes view set layout", ViewBindings, DrawStages);
        _boxSetLayout = Utils.BuildDescriptorSetLayout(renderer, "Sky Fawkes box set layout", GasBox.DrawBindings, DrawStages);

        VkDescriptorSetLayout compute = _computeSetLayout, noise = _noiseSetLayout, view = _viewSetLayout, box = _boxSetLayout;
        Span<VkPushConstantRange> gas = stackalloc VkPushConstantRange[1], draw = stackalloc VkPushConstantRange[1];
        gas[0] = new VkPushConstantRange { StageFlags = VkShaderStageFlags.ComputeBit, Offset = ByteSize.Zero, Size = ByteSize.Of<GasPush>() };
        draw[0] = new VkPushConstantRange { StageFlags = DrawStages, Offset = ByteSize.Zero, Size = ByteSize.Of<DrawPush>() };
        DeviceEx device = renderer.Device;
        _noiseLayout = device.CreatePipelineLayout([noise], gas, null);
        _gasLayout = device.CreatePipelineLayout([compute], gas, null);
        _pairLayout = device.CreatePipelineLayout([compute, compute], gas, null);
        _voxelLayout = device.CreatePipelineLayout([compute, voxelSetLayout], gas, null);
        _glowLayout = device.CreatePipelineLayout([view, box], draw, null);

        _noise = RenderImage.CreateVolumeStorage(renderer, "Sky Fawkes noise",
            new VkExtent3D { Width = NoiseCells, Height = NoiseCells, Depth = NoiseCells }, VkFormat.R8G8B8A8UNorm);
        var counts = new Utils.BindingCounts { StorageImages = 1 };
        _noisePool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        _noiseSet = device.AllocateDescriptorSet(_noisePool, _noiseSetLayout);
        var image = new VkDescriptorImageInfo { ImageView = _noise.ImageView, ImageLayout = VkImageLayout.General };
        Utils.WriteDescriptorSets(_noiseSet, new Span<VkDescriptorImageInfo>(ref image), default, default, default, default, renderer);

        _crafts = renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
        {
            Name = "Sky Fawkes draws",
            BufferUsage = VkBufferUsageFlags.StorageBufferBit,
            BufferSize = ByteSize.Of<CraftDraw>(MaxDraws * renderer.MaxFramesInFlight),
            AllocRequiredProperties = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit,
        });
        _craftsMemory = _crafts.Map();
    }

    private static Utils.BindingCounts ViewBindings => new() { ImageSamplers = 3, StorageBuffers = 1 };

    private void MakeNoise(CommandBuffer commands)
    {
        if (_noiseReady) return;
        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[1];
        var batch = new BarrierBatch(images);
        batch.Add(_noise, ImageBarrierInfo.Presets.StorageReadWriteC, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        VkDescriptorSet set = _noiseSet;
        commands.BindPipeline(VkPipelineBindPoint.Compute, _passes[(int)Pass.Noise]);
        commands.BindDescriptorSets(VkPipelineBindPoint.Compute, _noiseLayout, 0, new ReadOnlySpan<VkDescriptorSet>(in set), default);
        commands.Dispatch(NoiseCells / 4, NoiseCells / 4, NoiseCells / 4);
        batch = new BarrierBatch(images);
        batch.Add(_noise, ImageBarrierInfo.Presets.SampledReadVfc, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        _noiseReady = true;
    }

    /// <summary>The target the gas is marched into: half the largest view's size, shared by all of them.</summary>
    private RenderImage HalfTarget(int width, int height)
    {
        if (_half is not null && _halfWidth >= width && _halfHeight >= height) return _half;
        if (_half is not null)
        {
            RetiredResourceQueue.Retire(_half);
            if (_quarter is not null) RetiredResourceQueue.Retire(_quarter);
            _quarter = null;
            foreach (ViewSet set in _viewSets) RetiredResourceQueue.Retire(set);
            _viewSets.Clear();
        }

        (_halfWidth, _halfHeight) = (Math.Max(width, _halfWidth), Math.Max(height, _halfHeight));
        return _half = RenderImage.CreateColorStorage(Program.GetRenderer(), "Sky Fawkes glow",
            new VkExtent2D { Width = _halfWidth, Height = _halfHeight }, GlowFormat);
    }

    /// <summary>The target of the layers drawn at a quarter of the view's resolution: half the size of the half-resolution
    /// one, with which it is replaced. Made when a craft is first seen from close by.</summary>
    private RenderImage QuarterTarget() => _quarter ??= RenderImage.CreateColorStorage(Program.GetRenderer(), "Sky Fawkes glow, quarter",
        new VkExtent2D { Width = (_halfWidth + 1) / 2, Height = (_halfHeight + 1) / 2 }, GlowFormat);

    private VkDescriptorSet ViewSetOf(RenderImage depth, RenderImage half)
    {
        ulong now = Program.FrameNumber;
        VkImageView view = depth.ImageView;
        for (int i = _viewSets.Count - 1; i >= 0; i--)
        {
            ViewSet known = _viewSets[i];
            // The game rebuilds the image in place when the view's size changes, and the new one can get the old one's
            // handles: only its generation tells them apart.
            if (ReferenceEquals(known.Depth, depth) && known.DepthGeneration == depth.Generation && ReferenceEquals(known.Half, half))
            {
                known.Frame = now;
                return known.Set;
            }

            if (now - known.Frame <= ViewSetLife) continue;
            _viewSets.RemoveAt(i);
            RetiredResourceQueue.Retire(known);
        }

        Renderer renderer = Program.GetRenderer();
        Utils.BindingCounts counts = ViewBindings;
        DescriptorPoolEx pool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        VkDescriptorSet set = renderer.Device.AllocateDescriptorSet(pool, _viewSetLayout);
        Span<VkDescriptorImageInfo> images = stackalloc VkDescriptorImageInfo[3];
        images[0] = new VkDescriptorImageInfo
        {
            ImageView = view, ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal, Sampler = Program.PointClampedSampler,
        };
        images[1] = new VkDescriptorImageInfo
        {
            ImageView = _noise.ImageView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal, Sampler = Program.LinearRepeatSampler,
        };
        images[2] = new VkDescriptorImageInfo
        {
            ImageView = half.ImageView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal, Sampler = Program.PointClampedSampler,
        };
        var buffer = new VkDescriptorBufferInfo { Buffer = _crafts.VkBuffer, Offset = ByteSize.Zero, Range = VK.WHOLE_SIZE };
        Utils.WriteDescriptorSets(set, default, images, default, default, new Span<VkDescriptorBufferInfo>(ref buffer), renderer);
        _viewSets.Add(new ViewSet { Depth = depth, DepthGeneration = depth.Generation, Half = half, Pool = pool, Set = set, Frame = now });
        return set;
    }

    /// <summary>The pipelines that draw into a view's colour target, indexed by <see cref="Draws"/>.</summary>
    private VkPipeline[] ViewPipelines(RenderTarget target)
    {
        var key = (target.ColorFormat, target.Samples);
        if (_viewPipelines.TryGetValue(key, out VkPipeline[]? pipelines)) return pipelines;
        Renderer renderer = Program.GetRenderer();
        pipelines = new VkPipeline[(int)Draws.Kinds];
        for (Draws kind = Draws.Join; kind < Draws.Kinds; kind++)
        {
            pipelines[(int)kind] = BuildDraw(renderer, kind, target.ColorFormat, target.Samples, onScreen: true);
        }

        return _viewPipelines[key] = pipelines;
    }

    /// <summary>A pipeline that adds premultiplied radiance: no vertex input, no depth attachment.</summary>
    private VkPipeline BuildDraw(Renderer renderer, Draws kind, VkFormat format, VkSampleCountFlags samples, bool onScreen)
    {
        var blendAttachment = new VkPipelineColorBlendAttachmentState
        {
            BlendEnable = true,
            SrcColorBlendFactor = VkBlendFactor.One,
            DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
            ColorBlendOp = VkBlendOp.Add,
            // The half-resolution target collects how much of the scene the gas hides; the view's own alpha stays.
            SrcAlphaBlendFactor = onScreen ? VkBlendFactor.Zero : VkBlendFactor.One,
            DstAlphaBlendFactor = onScreen ? VkBlendFactor.One : VkBlendFactor.OneMinusSrcAlpha,
            AlphaBlendOp = VkBlendOp.Add,
            ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit
                | (onScreen ? VkColorComponentFlags.None : VkColorComponentFlags.ABit),
        };
        var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &blendAttachment };
        int first = (int)Pass.Passes + 2 * (int)kind;
        VkPipelineShaderStageCreateInfo* stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        stages[0] = new VkPipelineShaderStageCreateInfo
        {
            Name = Presets.Entrypoint.Main, Stage = VkShaderStageFlags.VertexBit, Module = _modules[first],
        };
        stages[1] = new VkPipelineShaderStageCreateInfo
        {
            Name = Presets.Entrypoint.Main, Stage = VkShaderStageFlags.FragmentBit, Module = _modules[first + 1],
        };
        var vertexInput = new VkPipelineVertexInputStateCreateInfo();
        var multisample = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = samples };
        var depth = new VkPipelineDepthStencilStateCreateInfo();
        var formats = new VkPipelineRenderingCreateInfo { ColorAttachmentCount = 1, ColorAttachmentFormats = &format };
        var info = new VkGraphicsPipelineCreateInfo
        {
            Next = &formats,
            Layout = _glowLayout,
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
        return renderer.Device.CreateGraphicsPipeline(PipelineCaches.Shared, info, null);
    }

    /// <summary>Hands the pipelines to the game's queue, which destroys them once no frame in flight uses them.</summary>
    private void RetirePipelines()
    {
        if (!_hasPasses) return;
        _hasPasses = false;
        RetiredResourceQueue.Retire(new RetiredPipelines([.. _passes, _glowPipeline, _plumePipeline, _upPipeline]));
        foreach (VkPipeline[] pipelines in _viewPipelines.Values) RetiredResourceQueue.Retire(new RetiredPipelines(pipelines[1..]));
        _viewPipelines.Clear();
    }

    /// <summary>With the device still alive.</summary>
    private void ReleaseGpuObjects(Renderer renderer)
    {
        DeviceEx device = renderer.Device;
        device.WaitIdle();
        foreach (CraftGas gas in _gases)
        {
            gas.Box?.Dispose();
            gas.Box = null;
        }

        _gases.Clear();
        _fine.Dispose();
        _coarse.Dispose();
        if (_hasPasses)
        {
            new RetiredPipelines([.. _passes, _glowPipeline, _plumePipeline, _upPipeline]).Dispose();
            foreach (VkPipeline[] pipelines in _viewPipelines.Values) new RetiredPipelines(pipelines[1..]).Dispose();
            _hasPasses = false;
        }

        foreach (ViewSet set in _viewSets) set.Dispose();
        _viewSets.Clear();
        _half?.Dispose();
        _half = null;
        _quarter?.Dispose();
        _quarter = null;
        if (!_hasShared) return;
        _hasShared = false;
        _craftsMemory.Unmap();
        _crafts.Dispose();
        _noisePool.Dispose();
        _noise.Dispose();
        foreach (VkPipelineLayout layout in (ReadOnlySpan<VkPipelineLayout>)[_noiseLayout, _gasLayout, _pairLayout, _voxelLayout, _glowLayout])
        {
            device.DestroyPipelineLayout(layout, null);
        }

        foreach (VkDescriptorSetLayout layout in (ReadOnlySpan<VkDescriptorSetLayout>)[_computeSetLayout, _noiseSetLayout, _viewSetLayout, _boxSetLayout])
        {
            device.DestroyDescriptorSetLayout(layout, null);
        }
    }
}
