using System.Diagnostics;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using HarmonyLib;
using KSA;
using KSA.Rendering;

namespace Foldpaw;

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
    }

    private static readonly Dictionary<TargetKey, VkPipeline> Pipelines = new();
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
        harmony.Patch(AccessTools.Method(typeof(KittenRenderable), nameof(KittenRenderable.UpdateRenderData)),
            postfix: new HarmonyMethod(typeof(GateViews), nameof(AfterKitten)));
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
                int count = 2 * renderer.MaxFramesInFlight;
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
            if (ModLibrary.Get<ShaderReference>("Foldpaw_Gate_Vert")?.Shader is not { } vert ||
                ModLibrary.Get<ShaderReference>("Foldpaw_Gate_Frag")?.Shader is not { } frag)
                throw new InvalidOperationException("Gate shaders unavailable, using the overlay.");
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
                DepthStencilState = RenderingPresets.ReverseZDepthStencil.DepthTestWrite,
                ColorBlendState = Presets.BlendState.BlendNone
            };
            target.SetupGraphicsPipeline(ref info);
            Pipelines.Add(Key(target), device.CreateGraphicsPipeline(default(VkPipelineCache), info, null));
        }
        catch (Exception ex)
        {
            _failed = true;
            Report("pipeline", ex);
        }
    }

    private static void AfterOpaque(IViewport viewport, CommandBuffer commandBuffer)
    {
        if (_body == null || !viewport.IsMain() || (!Pink.Posed && !Yellow.Posed) || !NativeReady)
            return;
        try
        {
            // RenderGame completes RenderViewport for every visible secondary first.
            // Its resolved HDR color is already in SampledReadVfc for the KSA compositor.
            commandBuffer.BindPipeline(VkPipelineBindPoint.Graphics, Pipelines[Key(viewport.OffscreenTarget)]);
            DrawLens(commandBuffer, Pink, _body);
            DrawLens(commandBuffer, Yellow, _body);
        }
        catch (Exception ex)
        {
            _failed = true;
            Report("rendering", ex);
        }
    }

    private static unsafe void DrawLens(CommandBuffer commands, Lens lens, Celestial body)
    {
        if (!lens.Posed || lens.Gate is not { } gate || lens.View is not { Visible: true } view || !lens.Owns(view) || view.OffscreenTarget.ColorImage is not { } source)
            return;

        // Update only the descriptor belonging to this retired resource frame, never one in flight.
        var set = _sets[Program.Instance.ResourceFrameIndex * 2 + lens.Index];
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

        var camera = Program.MainViewport.GetCamera();
        var rotation = body.GetCcf2Cce();
        bool front = gate.Depth(body.GetPositionCce(camera).Transform(rotation.Inverse())) > 0;
        var model = new double4x4
        {
            X = new double4(gate.Right.Transform(rotation), 0),
            Y = new double4(gate.Up.Transform(rotation), 0),
            Z = new double4(gate.Normal.Transform(rotation), 0),
            W = new double4(gate.Center.Transform(rotation) - body.GetPositionCce(camera), 1)
        };
        float phase = (float)(Stopwatch.GetTimestamp() * 2.6 / Stopwatch.Frequency % Math.Tau);
        var push = new GatePush
        {
            Mvp = float4x4.Pack(in model) * camera.MVP.viewProjection,
            ColorTime = lens == Pink ? new float4(1, .007f, .31f, phase) : new float4(1, .76f, .005f, phase),
            Extent = new float4((float)Gate.HalfWidth, (float)Gate.HalfHeight, front ? 1 : 0, 0)
        };
        commands.PushConstants(_layout, Stages, ByteSize.Zero, push);
        commands.Draw(4, 1, 0, 0);
    }

    private static unsafe void ReleasePass()
    {
        if (_binding == null)
            return;
        var device = Program.GetRenderer().Device;
        device.WaitIdle();
        foreach (var pipeline in Pipelines.Values)
            device.DestroyPipeline(pipeline, null);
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
