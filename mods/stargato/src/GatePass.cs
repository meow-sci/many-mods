using System.Diagnostics;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using HarmonyLib;
using KSA;
using KSA.Rendering;

namespace Stargato;

internal static partial class GateViews
{
    private const VkShaderStageFlags Stages = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit;
    private const VkDescriptorType Sampler = VkDescriptorType.CombinedImageSampler;
    private readonly record struct TargetKey(VkSampleCountFlags Samples, VkFormat Color, VkFormat Depth);
    private struct GatePush
    {
        public float4x4 Mvp;
        public float4 ColorTime;
        public float4 Extent;
        public float4 Eye;
    }

    private const double RadiusX = Gate.HalfWidth, RadiusY = Gate.HalfHeight;
    private static double CullRadius(float scale) => Math.Sqrt(RadiusY * RadiusY + 1.44 * RadiusX * RadiusX) * scale + .85;
    private readonly record struct Passes(VkPipeline Image, VkPipeline Mist);
    private static readonly Dictionary<TargetKey, Passes> Pipelines = new();
    private static DescriptorSetLayoutEx? _binding;
    private static DescriptorPoolEx? _pool;
    private static VkDescriptorSet[] _sets = [];
    private static VkPipelineLayout _layout;
    private static bool _hasLayout, _failed;
    internal static bool NativeReady => !_failed && _hasLayout && Pipelines.ContainsKey(Key(Program.MainViewport.OffscreenTarget));

    private static TargetKey Key(RenderTarget target) => new(target.Samples, target.ColorImage?.Format ?? VkFormat.Undefined, target.DepthImage?.Format ?? VkFormat.Undefined);

    private static void InstallPass(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(SuperMeshRenderSystem), nameof(SuperMeshRenderSystem.RenderMainPass)),
            postfix: new HarmonyMethod(typeof(GateViews), nameof(AfterOpaque)));
        InstallSlice(harmony);
    }

    // Build outside command recording. KSA retains the same device on resize and graphics changes.
    private static unsafe void PreparePass()
    {
        if (_failed || NativeReady)
            return;
        try
        {
            var renderer = Program.GetRenderer();
            var device = renderer.Device;
            if (!_hasLayout)
            {
                Span<VkDescriptorSetLayoutBinding> bindings = stackalloc VkDescriptorSetLayoutBinding[1];
                bindings[0] = new() { Binding = 0, DescriptorCount = 1, DescriptorType = Sampler, StageFlags = VkShaderStageFlags.FragmentBit };
                _binding = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo { Bindings = bindings }, null);
                int count = ViewportRegistry.MAX_VIEWPORTS * renderer.MaxFramesInFlight;
                Span<VkDescriptorPoolSize> sizes = stackalloc VkDescriptorPoolSize[1];
                sizes[0] = new() { Type = Sampler, DescriptorCount = count };
                _pool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo { PoolSizes = sizes, MaxSets = count }, null);
                _sets = new VkDescriptorSet[count];
                device.AllocateDescriptorSets(_pool, _binding, _sets);
                var range = new VkPushConstantRange { StageFlags = Stages, Offset = ByteSize.Zero, Size = ByteSize.Of<GatePush>() };
                var binding = (VkDescriptorSetLayout)_binding;
                _layout = device.CreatePipelineLayout(new ReadOnlySpan<VkDescriptorSetLayout>(ref binding),
                    new ReadOnlySpan<VkPushConstantRange>(ref range), null);
                _hasLayout = true;
            }

            var target = Program.MainViewport.OffscreenTarget;
            var image = BuildPipeline(target, mist: false);
            try { Pipelines.Add(Key(target), new(image, BuildPipeline(target, mist: true))); }
            catch
            {
                device.DestroyPipeline(image, null);
                throw;
            }
        }
        catch (Exception ex)
        {
            _failed = true;
            Report("pipeline", ex);
        }
    }

    private static unsafe VkPipeline BuildPipeline(RenderTarget target, bool mist)
    {
        var renderer = Program.GetRenderer();
        string prefix = mist ? "Stargato_Mist_" : "Stargato_Gate_";
        if (ModLibrary.Get<ShaderReference>(prefix + "Vert")?.Shader is not { } vert ||
            ModLibrary.Get<ShaderReference>(prefix + "Frag")?.Shader is not { } frag)
            throw new InvalidOperationException("Gate shaders unavailable, using the overlay.");

        // Premultiplied HDR over the scene. Preserve KSA's transmittance in destination alpha.
        var attachment = new VkPipelineColorBlendAttachmentState
        {
            BlendEnable = true,
            SrcColorBlendFactor = VkBlendFactor.One,
            DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha,
            ColorBlendOp = VkBlendOp.Add,
            SrcAlphaBlendFactor = VkBlendFactor.Zero,
            DstAlphaBlendFactor = VkBlendFactor.One,
            AlphaBlendOp = VkBlendOp.Add,
            ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit
        };
        var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &attachment };
        var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        stages[0] = new() { Stage = VkShaderStageFlags.VertexBit, Module = vert, Name = Presets.Entrypoint.Main };
        stages[1] = new() { Stage = VkShaderStageFlags.FragmentBit, Module = frag, Name = Presets.Entrypoint.Main };
        var vertexInput = new VkPipelineVertexInputStateCreateInfo();
        var info = new VkGraphicsPipelineCreateInfo
        {
            Layout = _layout,
            StageCount = 2,
            Stages = stages,
            DynamicState = renderer.DynamicStateInfo,
            ViewportState = renderer.ViewportState,
            VertexInputState = &vertexInput,
            InputAssemblyState = Presets.InputAssembly.TriangleStrip,
            RasterizationState = Presets.Rasterization.Fill.CullNone,
            DepthStencilState = mist ? RenderingPresets.ReverseZDepthStencil.DepthTestNoWrite
                                     : RenderingPresets.ReverseZDepthStencil.DepthTestWrite,
            ColorBlendState = &blend
        };
        target.SetupGraphicsPipeline(ref info);
        return renderer.Device.CreateGraphicsPipeline(default(VkPipelineCache), info, null);
    }

    private static void AfterOpaque(IViewport viewport, CommandBuffer commandBuffer)
    {
        if (Lenses.Count == 0 || !viewport.IsMain() || _failed || !_hasLayout)
            return;
        try
        {
            // RenderGame completes RenderViewport for every visible secondary first.
            // Its resolved HDR color is already in SampledReadVfc for the KSA compositor.
            using var zone = Performance.Measure(Performance.Cpu.Render);
            if (!Pipelines.TryGetValue(Key(viewport.OffscreenTarget), out var passes)) return;
            using (Performance.Measure(Performance.Gpu.Gates, commandBuffer))
            {
                commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, passes.Image);
                foreach (var lens in Lenses) DrawLens(commandBuffer, lens, lens.Body);
            }

            // All images must have written depth before the translucent volumes are drawn.
            using (Performance.Measure(Performance.Gpu.Mist, commandBuffer))
            {
                commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, passes.Mist);
                foreach (var lens in Lenses) DrawMist(commandBuffer, lens, lens.Body);
            }
        }
        catch (Exception ex)
        {
            _failed = true;
            Report("rendering", ex);
        }
    }

    private static unsafe void DrawLens(CommandBuffer commands, Lens lens, Celestial body)
    {
        if (!lens.Posed || lens.Gate is not { } gate || lens.View is not { } view || !lens.Owns(view) ||
            view.OffscreenTarget.ColorImage is not { } source || !lens.CanSample(view, source))
            return;

        // Update only the descriptor belonging to this retired resource frame, never one in flight.
        var set = _sets[Program.Instance.ResourceFrameIndex * ViewportRegistry.MAX_VIEWPORTS + lens.Index];
        var image = new VkDescriptorImageInfo
        {
            ImageView = source.ImageView,
            ImageLayout = VkImageLayout.ShaderReadOnlyOptimal,
            Sampler = Program.LinearClampedSampler
        };
        var write = new VkWriteDescriptorSet
        {
            DstSet = set, DstBinding = 0, DescriptorType = Sampler, DescriptorCount = 1, ImageInfo = &image
        };
        Program.GetRenderer().Device.UpdateDescriptorSets(new ReadOnlySpan<VkWriteDescriptorSet>(ref write), default);
        commands.BindDescriptorSets(VkPipelineBindPoint.Graphics, _layout, 0, new ReadOnlySpan<VkDescriptorSet>(ref set), default);

        PushFrame(commands, lens, body, gate);
        commands.Draw(4, 1, 0, 0);
    }

    private static void DrawMist(CommandBuffer commands, Lens lens, Celestial body)
    {
        if (lens.Gate is not { } gate) return;
        var camera = Program.MainViewport.GetCamera();
        var delta = gate.Center.Transform(body.GetCcf2Cce()) - body.GetPositionCce(camera);
        if (camera.IsSphereOutsideFrustum(delta, CullRadius(lens.Scale))) return;
        PushFrame(commands, lens, body, gate);
        // Seven diametral slices swept around the trapezoid, then smoke and spark billboards.
        commands.Draw(2 * (128 + 1), 7, 0, 0);
        commands.Draw(4, 112 + 208, 0, 7);
        if (lens.Reveal < 1) commands.Draw(4, 1, 0, 327);
    }

    private static readonly long Started = Stopwatch.GetTimestamp();

    private static void PushFrame(CommandBuffer commands, Lens lens, Celestial body, Gate gate)
    {
        var camera = Program.MainViewport.GetCamera();
        var rotation = body.GetCcf2Cce();
        var position = body.GetPositionCce(camera);
        var eye = position.Transform(rotation.Inverse()) - gate.Center;
        var model = new double4x4
        {
            X = new double4(gate.Right.Transform(rotation), 0),
            Y = new double4(gate.Up.Transform(rotation), 0),
            Z = new double4(gate.Normal.Transform(rotation), 0),
            W = new double4(gate.Center.Transform(rotation) - position, 1)
        };
        float phase = (float)((Stopwatch.GetTimestamp() - Started) / (double)Stopwatch.Frequency);
        var push = new GatePush
        {
            Mvp = float4x4.Pack(in model) * camera.MVP.viewProjection,
            ColorTime = new float4(lens.Color.Linear, phase),
            Extent = new float4((float)RadiusX * lens.Scale, (float)RadiusY * lens.Scale, lens.Solid ? 1 : -1, lens.Exit.HasValue ? 1 : 0),
            Eye = new float4((float)double3.Dot(eye, gate.Right), (float)double3.Dot(eye, gate.Up),
                (float)double3.Dot(eye, gate.Normal), lens.Reveal)
        };
        commands.PushConstants(_layout, Stages, ByteSize.Zero, push);
    }

    private static unsafe void ReleasePass()
    {
        if (_binding == null)
            return;
        var device = Program.GetRenderer().Device;
        device.WaitIdle();
        foreach (var passes in Pipelines.Values)
        {
            device.DestroyPipeline(passes.Image, null);
            device.DestroyPipeline(passes.Mist, null);
        }
        Pipelines.Clear();
        if (_hasLayout)
            device.DestroyPipelineLayout(_layout, null);
        if (_pool != null)
            device.DestroyDescriptorPool(_pool, null);
        device.DestroyDescriptorSetLayout(_binding, null);
        _binding = null;
        _pool = null;
        _sets = [];
        _hasLayout = _failed = false;
    }
}
