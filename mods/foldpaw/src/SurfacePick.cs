using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using HarmonyLib;
using KSA;
using KSA.Rendering;
using RenderCore;

namespace Foldpaw;

// Sample the scene KSA actually drew, including scenery without a physics collider.
// Read only after KSA has retired the corresponding resource frame. No GPU wait on fire.
internal static class SurfacePick
{
    private const VkShaderStageFlags Stage = VkShaderStageFlags.ComputeBit;
    private const VkDescriptorType Image = VkDescriptorType.CombinedImageSampler;
    private const VkDescriptorType Storage = VkDescriptorType.StorageBuffer;
    private struct Push { public float4x4 InverseVP; public float2 Uv; }
    private readonly record struct Request(float2 Uv, double3 Shooter, double3 Up, bool Click);
    private readonly record struct Sample(Request Request, double3 Eye, doubleQuat Cce2Ccf, double3 Direction,
        Celestial Body, Mount.Hit? Target);
    private sealed class Slot(BufferEx buffer)
    {
        internal readonly BufferEx Buffer = buffer;
        internal readonly MappedMemory Memory = buffer.Map();
        internal Sample? Sample;
    }

    private static Slot?[] _slots = [];
    private static Request? _request;
    private static (float2 Uv, Mount? Mount, bool Click)? _result;
    private static DescriptorSetLayoutEx? _binding;
    private static DescriptorPoolEx? _pool;
    private static VkDescriptorSet[] _sets = [];
    private static VkPipelineLayout _layout;
    private static VkPipeline _pipeline;
    private static bool _hasLayout, _ready;
    internal static string? Failure { get; private set; }

    internal static void Install(Harmony hooks)
    {
        hooks.Patch(AccessTools.Method(typeof(PrePassRenderer), nameof(PrePassRenderer.Render)),
            postfix: new HarmonyMethod(typeof(SurfacePick), nameof(AfterDepth)));
        hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)),
            prefix: new HarmonyMethod(typeof(SurfacePick), nameof(Dispose)));
    }

    internal static void Reset()
    {
        _request = null;
        _result = null;
        foreach (var slot in _slots)
            if (slot != null) slot.Sample = null;
    }

    // Only completed clicks can consume a charge. Never fire from an old hover.
    internal static Gate? BeginFrame(float2 uv, out bool matched)
    {
        _request = null;
        var result = _result;
        _result = null;
        if (result is { Click: true, Mount: { } shot }) Mod.Fire(shot);
        matched = result is { } r && (r.Uv - uv).LengthSquared() < .0001f;
        return result?.Mount?.Resolve()?.Gate;
    }

    internal static bool RequestPick(float2 uv, double3 shooter, double3 up, bool click)
    {
        if (Failure != null) return false;
        try
        {
            if (!_ready) Prepare();
            _request = new(uv, shooter, up, click);
            return true;
        }
        catch (Exception ex) { Fail(ex); return false; }
    }

    private static void Fail(Exception ex)
    {
        Failure = ex.Message;
        Console.WriteLine($"[foldpaw] Scene depth unavailable: {ex}");
        Reset();
    }

    private static void AfterDepth(PrePassRenderer __instance, CommandBuffer commandBuffer, IViewport renderedViewport, int frameIndex)
    {
        if (!_ready || Failure != null || !renderedViewport.IsMain() || Mod.Body is not { } body) return;
        try
        {
            var slot = _slots[frameIndex]!;
            if (slot.Sample is { } sample)
            {
                slot.Sample = null;
                var request = sample.Request;
                var positions = slot.Memory.AsSpan<float4>();
                var point = double3.Unpack(positions[0].XYZ);
                var normal = FaceNormal(positions, point);
                var gate = Placement.Pick(sample.Body, request.Shooter, request.Up, sample.Eye, sample.Direction,
                    point.Transform(sample.Cce2Ccf), normal.Transform(sample.Cce2Ccf));
                Mount? mount = null;
                if (gate is { } frame && sample.Body == body)
                {
                    // A foreground pixel must win over an occluded vehicle.
                    mount = sample.Target is { } hit && Math.Abs(hit.Range - point.Length()) <= .12 + .003 * hit.Range
                        ? hit.Attach(body, frame) : new Mount(body, frame);
                }
                _result = (request.Uv, mount, request.Click);
            }
            if (_request is not { } next) return;
            _request = null;
            var camera = renderedViewport.GetCamera();
            var rotation = body.GetCce2Ccf();
            var ray = camera.ScreenToEgoRay(next.Uv * camera.ScreenSize);
            var push = new Push { InverseVP = camera.VPInv.viewProjection, Uv = next.Uv };
            Record(commandBuffer, __instance, slot, _sets[frameIndex], push);
            slot.Sample = new(next, body.GetPositionCce(camera).Transform(rotation), rotation, ray.Direction.Transform(rotation),
                body, next.Click ? Mount.Trace(camera, body, next.Uv) : null);
        }
        catch (Exception ex) { Fail(ex); }
    }

    // Prefer the short one-sided difference at a silhouette. Missing samples are sky.
    private static double3 FaceNormal(ReadOnlySpan<float4> p, double3 center)
    {
        static double3 Tangent(float4 a, float4 b, double3 middle)
        {
            var minus = middle - double3.Unpack(a.XYZ);
            var plus = double3.Unpack(b.XYZ) - middle;
            if (a.W == 0 && b.W == 0) return default;
            return b.W == 0 || (a.W > 0 && minus.LengthSquared() < plus.LengthSquared()) ? minus : plus;
        }
        return double3.NormalizeOrZero(double3.Cross(Tangent(p[1], p[2], center), Tangent(p[3], p[4], center)));
    }

    private static unsafe void Prepare()
    {
        var renderer = Program.GetRenderer();
        var device = renderer.Device;
        var shader = ModLibrary.Get<ShaderReference>("Foldpaw_Pick_Comp") ?? throw new InvalidOperationException("Missing pick shader.");
        int count = renderer.MaxFramesInFlight;
        Span<VkDescriptorSetLayoutBinding> bindings = stackalloc VkDescriptorSetLayoutBinding[3];
        for (int i = 0; i < 3; i++)
            bindings[i] = new() { Binding = i, DescriptorCount = 1, DescriptorType = i < 2 ? Image : Storage, StageFlags = Stage };
        _binding = device.CreateDescriptorSetLayout(new DescriptorSetLayoutEx.CreateInfo { Bindings = bindings }, null);
        Span<VkDescriptorPoolSize> sizes = stackalloc VkDescriptorPoolSize[2];
        sizes[0] = new() { Type = Image, DescriptorCount = 2 * count };
        sizes[1] = new() { Type = Storage, DescriptorCount = count };
        _pool = device.CreateDescriptorPool(new DescriptorPoolEx.CreateInfo { PoolSizes = sizes, MaxSets = count }, null);
        _sets = new VkDescriptorSet[count];
        device.AllocateDescriptorSets(_pool, _binding, _sets);
        var range = new VkPushConstantRange { StageFlags = Stage, Offset = ByteSize.Zero, Size = ByteSize.Of<Push>() };
        _layout = device.CreatePipelineLayout([_binding], [range], null);
        _hasLayout = true;
        _slots = new Slot[count];
        for (int i = 0; i < count; i++)
            _slots[i] = new Slot(renderer.Allocator.CreateBuffer(new BufferEx.CreateInfo
            {
                Name = "Foldpaw depth samples",
                BufferUsage = VkBufferUsageFlags.StorageBufferBit,
                BufferSize = ByteSize.Of<float4>(5),
                AllocRequiredProperties = VkMemoryPropertyFlags.HostVisibleBit | VkMemoryPropertyFlags.HostCoherentBit
            }));
        _pipeline = ComputePipelineWrapper.BuildPipeline(_layout, shader, renderer);
        _ready = true;
    }

    private static unsafe void Record(CommandBuffer commands, PrePassRenderer pass, Slot slot, VkDescriptorSet set, Push push)
    {
        var renderer = Program.GetRenderer();
        static VkDescriptorImageInfo Depth(PrePassData pass) => new()
        {
            ImageView = pass.DepthTextureForSampling.ImageView, Sampler = Program.PointClampedSampler,
            ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal
        };
        Span<VkDescriptorImageInfo> images = stackalloc VkDescriptorImageInfo[2];
        images[0] = Depth(pass.OpaquePrePassData);
        images[1] = Depth(pass.TranslucentPrePassData);
        var buffer = new VkDescriptorBufferInfo { Buffer = slot.Buffer.VkBuffer, Offset = ByteSize.Zero, Range = VK.WHOLE_SIZE };
        Utils.WriteDescriptorSets(set, default, images, default, default, new Span<VkDescriptorBufferInfo>(ref buffer), renderer);
        commands.BindPipeline(VkPipelineBindPoint.Compute, _pipeline);
        commands.BindDescriptorSets(VkPipelineBindPoint.Compute, _layout, 0, new ReadOnlySpan<VkDescriptorSet>(ref set), default);
        commands.PushConstants(_layout, Stage, ByteSize.Zero, push);
        commands.Dispatch(1, 1, 1);
        var barrier = new VkBufferMemoryBarrier
        {
            SrcAccessMask = VkAccessFlags.ShaderWriteBit, DstAccessMask = VkAccessFlags.HostReadBit,
            Buffer = slot.Buffer.VkBuffer, Size = VK.WHOLE_SIZE
        };
        commands.PipelineBarrier(VkPipelineStageFlags.ComputeShaderBit, VkPipelineStageFlags.HostBit,
            VkDependencyFlags.None, default, new ReadOnlySpan<VkBufferMemoryBarrier>(ref barrier), default);
    }

    internal static void Dispose()
    {
        Reset();
        if (_binding == null) return;
        var device = Program.GetRenderer().Device;
        device.WaitIdle();
        if (_ready) device.DestroyPipeline(_pipeline, null);
        if (_hasLayout) device.DestroyPipelineLayout(_layout, null);
        _pool?.Dispose();
        device.DestroyDescriptorSetLayout(_binding, null);
        foreach (var slot in _slots)
        {
            if (slot == null) continue;
            slot.Memory.Unmap();
            slot.Buffer.Dispose();
        }
        _slots = [];
        _sets = [];
        _binding = null;
        _pool = null;
        _ready = _hasLayout = false;
    }
}
