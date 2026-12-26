using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using HarmonyLib;
using KSA;
using KSA.Rendering;
using RenderCore;

namespace Stargato;

// Sample the scene KSA actually drew, including scenery without a physics collider.
// Read only after KSA has retired the corresponding resource frame. No GPU wait on fire.
internal static class SurfacePick
{
    private const VkShaderStageFlags Stage = VkShaderStageFlags.ComputeBit;
    private const VkDescriptorType Image = VkDescriptorType.CombinedImageSampler;
    private const VkDescriptorType Storage = VkDescriptorType.StorageBuffer;
    private struct Push { public float4x4 InverseVP; public float2 Uv; }
    private readonly record struct Request(float2 Uv, double3 Shooter, double3 Up, int ShotId, bool Perpendicular, float Scale);
    private readonly record struct Sample(Request Request, double3 Eye, double3 Origin, doubleQuat Cce2Ccf, double3 Direction,
        Celestial Body, Mount.Hit? Target);
    // A hover has no persistent identity or vehicle attachment. Keep its pose inline.
    internal readonly record struct Pick(Gate? Preview, Mount? Mount)
    {
        internal Gate? Gate => Mount == null ? Preview : Mount.Resolve()?.Gate;
    }
    private readonly record struct Result(Sample Sample, double3 Offset, double3 Normal, Pick Pick);
    private sealed class Slot(BufferEx buffer)
    {
        internal readonly BufferEx Buffer = buffer;
        internal readonly MappedMemory Memory = buffer.Map();
        internal Sample? Sample;
    }

    private static Slot?[] _slots = [];
    private static Request? _request;
    private static Result? _result, _hover;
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
        _result = _hover = null;
        foreach (var slot in _slots)
            if (slot != null) slot.Sample = null;
    }

    internal static Gate? BeginFrame(float2 uv, out bool matched, out int shotId, out Mount? shot)
    {
        _request = null;
        var result = _result;
        _result = null;
        shotId = result?.Sample.Request.ShotId ?? 0;
        shot = result?.Pick.Mount;
        _hover = shotId == 0 ? result : null;
        matched = result is { } r && r.Sample.Request.Perpendicular == Options.Perpendicular &&
            r.Sample.Request.Scale == Mod.SizeFor(Mod.Channel) && (r.Sample.Request.Uv - uv).LengthSquared() < .0001f;
        return result?.Pick.Gate;
    }

    internal static Pick RequestPick(float2 uv, double3 shooter, double3 up, int shotId)
    {
        if (Mod.Body is not { } body) return default;
        var request = new Request(uv, shooter, up, shotId, Options.Perpendicular, Mod.SizeFor(Mod.Channel));
        if (Failure == null)
        {
            try
            {
                if (!_ready) Prepare();
                _request = request;
                if (shotId == 0) return default;
            }
            catch (Exception ex) { Fail(ex); }
        }

        var camera = Program.MainViewport.GetCamera();
        var sample = Capture(camera, body, request);
        // The preview tolerates slight cursor motion. A shot requires the same ray,
        // including camera pose, and rechecks the host at press time. Sky stays sky.
        if (_hover is { } hover && hover.Sample.Body == body &&
            (hover.Sample.Request.Uv - uv).LengthSquared() == 0 &&
            (hover.Sample.Eye - sample.Eye).LengthSquared() < 1e-6 &&
            (hover.Sample.Origin - sample.Origin).LengthSquared() < 1e-6 &&
            (hover.Sample.Direction - sample.Direction).LengthSquared() < 1e-14)
            return Resolve(sample, hover.Offset, hover.Normal);

        var limit = sample.Target is { } vehicle
            ? (sample.Eye + vehicle.Offset - sample.Origin).Length() : double.PositiveInfinity;
        if (Placement.Aim(body, sample.Origin, sample.Direction, limit) is { } ground)
            return Resolve(sample with { Target = null }, ground - sample.Eye, Placement.TerrainNormal(body, ground));
        return sample.Target is { } hit ? Resolve(sample, hit.Offset, hit.Normal) : default;
    }

    private static Sample Capture(Camera camera, Celestial body, Request request)
    {
        var rotation = body.GetCce2Ccf();
        var ray = camera.ScreenToEgoRay(request.Uv * camera.ScreenSize);
        var eye = body.GetPositionCce(camera).Transform(rotation);
        return new(request, eye, eye + ray.Origin.Transform(rotation), rotation, ray.Direction.Transform(rotation),
            body, request.ShotId != 0 || Failure != null ? Mount.Trace(camera, body, request.Uv) : null);
    }

    private static Pick Resolve(in Sample sample, double3 offset, double3 normal)
    {
        var request = sample.Request;
        if (Placement.Pick(request.Shooter, request.Up, sample.Eye, sample.Direction, offset, normal) is not { } gate)
            return default;
        // The asynchronous depth correction uses the mode and size at press time.
        gate = gate.Resize(request.Scale);
        if (request.Perpendicular) gate = gate.StandAtHit(request.Shooter - gate.Center);
        // The visible pixel wins over a vehicle hidden behind scenery.
        if (sample.Target is { } hit && hit.Matches(offset))
            return new(null, hit.Attach(sample.Body, gate));
        return request.ShotId == 0 ? new(gate, null) : new(null, new Mount(sample.Body, gate));
    }

    private static void Fail(Exception ex)
    {
        Failure = ex.Message;
        Console.WriteLine($"[stargato] Scene depth unavailable: {ex}");
        Reset();
    }

    private static void AfterDepth(PrePassRenderer __instance, CommandBuffer commandBuffer, IViewport renderedViewport, int frameIndex)
    {
        if (!_ready || Failure != null || !renderedViewport.IsMain() || Mod.Body is not { } body) return;
        try
        {
            using var zone = Performance.Measure(Performance.Cpu.Depth);
            var slot = _slots[frameIndex]!;
            if (slot.Sample is { } sample)
            {
                slot.Sample = null;
                var positions = slot.Memory.AsSpan<float4>();
                var point = double3.Unpack(positions[0].XYZ);
                var normal = FaceNormal(positions, point).Transform(sample.Cce2Ccf);
                var offset = point.Transform(sample.Cce2Ccf);
                _result = new(sample, offset, normal, sample.Body == body ? Resolve(sample, offset, normal) : default);
            }
            if (_request is not { } next) return;
            _request = null;
            var camera = renderedViewport.GetCamera();
            var push = new Push { InverseVP = camera.VPInv.viewProjection, Uv = next.Uv };
            using (Performance.Measure(Performance.Gpu.Depth, commandBuffer))
                Record(commandBuffer, __instance, slot, _sets[frameIndex], push);
            slot.Sample = Capture(camera, body, next);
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
        var shader = ModLibrary.Get<ShaderReference>("Stargato_Pick_Comp") ?? throw new InvalidOperationException("Missing pick shader.");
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
                Name = "Stargato depth samples",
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
