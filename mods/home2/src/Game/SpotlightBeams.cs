using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using HarmonyLib;
using KSA;
using KSA.Rendering;
using MeowSci.Home2.Core;
using RenderCore;

namespace MeowSci.Home2.Game;

/// <summary>
/// The searchlights' light in the dusty air, added over each view after the game's translucent meshes: for every lit head a cone whose
/// back is drawn and in which the fragment shader adds up the lit dust between the camera and the scene, and specks that drift
/// in it. The scene's depth is sampled, not attached, so a beam ends softly where it meets something, and looks right from inside.
/// </summary>
/// <remarks>
/// Main thread. Nothing is made and nothing recorded before the first head is lit. The first exception switches the beams off until
/// the game compiles one of their shaders anew; the lights stay.
/// </remarks>
internal static unsafe class SpotlightBeams
{
    /// <summary>The lit air on its target, before the shaders' phase and dust.</summary>
    private const float Brightness = 0.09f;

    /// <summary>Radius of a lamp's glass, m.</summary>
    private const double LampRadiusM = 0.5;

    /// <summary>A beam seen from far away is drawn this many pixels wide at least, and as much weaker.</summary>
    private const double LeastPixels = 0.75;

    /// <summary>From a beam further away than this no specks are drawn, m.</summary>
    private const double MotesFarM = 900.0;

    /// <summary>The specks round the camera (Mote.vert, NEAR_BOX) are drawn when a beam passes within this of it, m.</summary>
    private const double MotesNearM = 9.0;

    /// <summary>Vertices of the cone and of one speck; specks spread over a beam, and round the camera. Sync with Beam.vert and Mote.vert.</summary>
    private const int ConeVertices = 24 * 12, MoteVertices = 6, BeamMotes = 1200, NearMotes = 4000;

    /// <summary>All motion of the dust repeats after this long, s, so that the shaders get by with a small number.</summary>
    private const double PeriodSeconds = 512.0;

    /// <summary>The dust drifts with the simulation, but no faster than this over real time.</summary>
    private const double MostSpeed = 3.0;

    /// <summary>Frames a view's descriptor set is kept without being used.</summary>
    private const int ViewSetLife = 600;

    private const VkShaderStageFlags Stages = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit;

    private static readonly string[] ShaderIds = ["Home2_Beam_Vert", "Home2_Beam_Frag", "Home2_Mote_Vert", "Home2_Mote_Frag"];

    /// <summary>What the shaders know of one beam (Spotlight.glsl). All lengths and places are the drum's.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Push
    {
        public float4x4 ToClip;
        /// <summary>The lamp, and the beam's radius there.</summary>
        public float4 Lamp;
        /// <summary>Its direction, and its length.</summary>
        public float4 Along;
        /// <summary>The camera, and by how much the beam widens in a metre.</summary>
        public float4 Eye;
        /// <summary>Brightness for a beam 1 m in radius, the dust's clock (0 to 1), its colour (<see cref="Packed"/>), and the height of a pixel in
        /// clip space. With these the block has the 128 bytes that every device takes.</summary>
        public float4 Look;
    }

    private sealed class ViewSet : IDisposable
    {
        public required RenderImage Depth;
        public required int Generation;
        public required DescriptorPoolEx Pool;
        public required VkDescriptorSet Set;
        public ulong Frame;

        public void Dispose() => Pool.Dispose();
    }

    private sealed record Pipelines(VkPipeline Cone, VkPipeline Motes) : IDisposable
    {
        public void Dispose()
        {
            DeviceEx device = Program.GetRenderer().Device;
            device.DestroyPipeline(Cone, null);
            device.DestroyPipeline(Motes, null);
        }
    }

    private static readonly ShaderReference?[] Shaders = new ShaderReference?[ShaderIds.Length];
    private static readonly VkShaderModule[] Modules = new VkShaderModule[ShaderIds.Length];
    private static readonly Dictionary<(VkFormat, VkSampleCountFlags), Pipelines> ByTarget = [];
    private static readonly List<ViewSet> ViewSets = [];
    private static readonly List<(Push Push, int Motes)> Beams = [];
    private static DescriptorSetLayoutEx? _setLayout;
    private static VkPipelineLayout _layout;
    private static ProfilerTag? _tag;
    private static bool _failed;
    private static double _phase, _simAt;
    private static long _realAt;
    private static ulong _drawnFrame;
    private static int _drawn;

    /// <summary>Beams drawn in the last frame that drew any, over all its views; 0 once that is over a second ago.</summary>
    public static int LastDrawn => Program.FrameNumber - _drawnFrame <= 60 ? _drawn : 0;

    /// <summary>Why there are no beams.</summary>
    public static string? Error { get; private set; }

    public static void Apply(Harmony harmony)
    {
        var pass = AccessTools.DeclaredMethod(typeof(SuperMeshRenderSystem), nameof(SuperMeshRenderSystem.RenderTranslucencyPass))
                   ?? throw new MissingMethodException("KSA.SuperMeshRenderSystem.RenderTranslucencyPass not found");
        // The device is gone when StarMap unloads a mod at the game's end.
        var end = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)) ?? throw new MissingMethodException("KSA.Program.Dispose not found");
        harmony.Patch(pass, postfix: new HarmonyMethod(typeof(SpotlightBeams), nameof(AfterTranslucencyPass)));
        harmony.Patch(end, prefix: new HarmonyMethod(typeof(SpotlightBeams), nameof(BeforeProgramDispose)));
    }

    private static void AfterTranslucencyPass(IViewport viewport, CommandBuffer commandBuffer, bool useCustomRenderPass)
    {
        Hits.Count(ref Hits.BeamPass);
        // Without a pass of its own the game's is still open, and nothing can be drawn that reads its depth. The game never calls it so.
        if (Spotlights.Lit.Count == 0 || !useCustomRenderPass || Program.EditorFlag) return;
        try
        {
            if (_failed && !ShadersChanged()) return;
            _failed = false;
            Draw(viewport, commandBuffer);
        }
        catch (Exception ex)
        {
            _failed = true;
            Error = ex.Message;
            Hits.Fault(ex);
            Console.WriteLine($"home2: searchlight beams: {ex}");
        }
    }

    private static void BeforeProgramDispose()
    {
        try { Release(); }
        catch (Exception ex) { Console.WriteLine($"home2: searchlight beams cleanup: {ex}"); }
    }

    // ---- drawing ------------------------------------------------------------------------------------

    private static void Draw(IViewport viewport, CommandBuffer commands)
    {
        if (!viewport.Visible || viewport.Type is not (ViewportType.Main or ViewportType.Secondary) || !viewport.HasAny(ViewportOptionFlags.RenderVehicles)
            || viewport.OffscreenTarget is not { ColorAttachment: { } colour, DepthImage: { } depth } target) return;
        int2 size = Program.CompositeViewportSizeOverride ?? viewport.Size;
        int width = Math.Min(size.X, (int)target.Extent.Width), height = Math.Min(size.Y, (int)target.Extent.Height);
        if (width < 2 || height < 2) return;
        Collect(viewport.GetCamera(), width, height);
        if (Beams.Count == 0) return;

        Pipelines pipelines = PipelinesFor(target);
        VkDescriptorSet set = SetOf(depth);
        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[2];
        var batch = new BarrierBatch(images);
        // The colour is the multisampled image when there is one, which the game resolves later; the depth is the resolved one.
        batch.Add(colour, ImageBarrierInfo.Presets.ColorAttachmentReadWrite, inForceBarrier: true);
        batch.Add(depth, ImageBarrierInfo.Presets.DepthSampledReadF, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        var area = new VkRect2D { Extent = new VkExtent2D(width, height) };
        var attachment = new VkRenderingAttachmentInfo
        {
            ImageLayout = VkImageLayout.ColorAttachmentOptimal, ImageView = colour.GetRenderView(), ResolveMode = VkResolveModeFlags.None,
            LoadOp = VkAttachmentLoadOp.Load, StoreOp = VkAttachmentStoreOp.Store,
        };
        var rendering = new VkRenderingInfo { RenderArea = area, LayerCount = 1, ColorAttachmentCount = 1, ColorAttachments = &attachment };
        bool timed = Profiler.Gpu.IsActive;
        if (timed) Profiler.Gpu.Begin(_tag ??= Profiler.GetOrRegisterTag("HOME2 Searchlights"), commands);
        commands.BeginRendering(in rendering);
        try
        {
            var view = new VkViewport { Width = width, Height = height, MinDepth = 0f, MaxDepth = 1f };
            commands.SetViewport(0, new ReadOnlySpan<VkViewport>(in view));
            commands.SetScissor(0, new ReadOnlySpan<VkRect2D>(in area));
            commands.BindDescriptorSets(VkPipelineBindPoint.Graphics, _layout, 0, new ReadOnlySpan<VkDescriptorSet>(in set), default);
            commands.BindPipeline(VkPipelineBindPoint.Graphics, pipelines.Cone);
            foreach (var (push, _) in Beams)
            {
                commands.PushConstants(_layout, Stages, ByteSize.Zero, push);
                commands.Draw(ConeVertices, 1, 0, 0);
            }
            commands.BindPipeline(VkPipelineBindPoint.Graphics, pipelines.Motes);
            foreach (var (push, motes) in Beams)
            {
                if (motes == 0) continue;
                commands.PushConstants(_layout, Stages, ByteSize.Zero, push);
                commands.Draw(MoteVertices, motes, 0, 0);
            }
        }
        finally
        {
            commands.EndRendering();
            if (timed) Profiler.Gpu.End(commands);
        }
        batch = new BarrierBatch(images);
        batch.Add(depth, ImageBarrierInfo.Presets.DepthStencilAttachmentReadWrite, inForceBarrier: true);
        batch.SubmitAndFlush(commands);

        if (_drawnFrame != Program.FrameNumber) _drawn = 0;
        _drawnFrame = Program.FrameNumber;
        _drawn += Beams.Count;
    }

    /// <summary>The beams this camera can see.</summary>
    private static void Collect(Camera camera, int width, int height)
    {
        Beams.Clear();
        float4x4 viewProjection = camera.MVP.viewProjection;
        double pixel = 2.0 / (height * Math.Abs(camera.MVP.projection.M22));
        float phase = Clock();
        foreach (LitHead lit in Spotlights.Lit)
        {
            if (Spotlights.AimIn(camera, in lit, out double4x4 drum2Ego) is not { } aim || !double4x4.Invert(drum2Ego, out double4x4 ego2Drum)) continue;
            Vec3 middle = aim.Lamp + 0.5 * aim.Reach * aim.Direction;
            double wide = Math.Max(aim.Radius * aim.Reach / aim.Distance, LampRadiusM);
            if (camera.IsSphereOutsideFrustum(middle.ToDouble3().Transform(drum2Ego), 0.5 * aim.Reach + wide)) continue;

            Vec3 eye = double3.Zero.Transform(ego2Drum).ToVec3();
            double ahead = Math.Clamp(Vec3.Dot(eye - aim.Lamp, aim.Direction), 0.0, aim.Reach);
            double beside = (eye - aim.Lamp - ahead * aim.Direction).Length;
            // Never thinner than a pixel: a thinner line would flicker.
            double grow = (aim.Radius - LampRadiusM) / aim.Distance;
            double least = LeastPixels * pixel, foot = Math.Max(LampRadiusM + grow * aim.Reach, least * (eye - aim.Lamp - aim.Reach * aim.Direction).Length);
            double head = Math.Max(LampRadiusM, least * (eye - aim.Lamp).Length);
            double from = LampRadiusM + grow * ahead;
            var push = new Push
            {
                ToClip = float4x4.Pack(in drum2Ego) * viewProjection,
                Lamp = Pack(aim.Lamp, head),
                Along = Pack(aim.Direction, aim.Reach),
                Eye = Pack(eye, (foot - head) / aim.Reach),
                Look = new float4((float)(Brightness * aim.Radius), phase, Packed(lit.Colour), 2f / height),
            };
            Beams.Add((push, beside > MotesFarM ? 0 : beside < from + MotesNearM ? BeamMotes + NearMotes : BeamMotes));
        }

        // Seven bits each, as the last bits of a float between 1 and 2, which nothing on the way changes.
        static float Packed(float3 colour)
        {
            static uint Part(float value) => (uint)Math.Round(Math.Clamp(value, 0f, 1f) * 127f);
            return BitConverter.UInt32BitsToSingle(0x3F800000u | Part(colour.X) << 14 | Part(colour.Y) << 7 | Part(colour.Z));
        }

        static float4 Pack(Vec3 v, double w) => new((float)v.X, (float)v.Y, (float)v.Z, (float)w);
    }

    /// <summary>How far the dust has drifted, 0 to 1 over <see cref="PeriodSeconds"/>. Stands still while the game is paused.</summary>
    private static float Clock()
    {
        long real = System.Diagnostics.Stopwatch.GetTimestamp();
        double sim = Universe.GetElapsedSeconds(), most = MostSpeed * System.Diagnostics.Stopwatch.GetElapsedTime(_realAt, real).TotalSeconds;
        double step = Math.Clamp(sim - _simAt, 0.0, Math.Min(most, 1.0));
        (_realAt, _simAt) = (real, sim);
        _phase = (_phase + step / PeriodSeconds) % 1.0;
        return (float)_phase;
    }

    // ---- what it is drawn with ----------------------------------------------------------------------

    private static bool ShadersChanged()
    {
        for (int i = 0; i < ShaderIds.Length; i++)
            if (Shaders[i]?.Shader is { } module && module.VkHandle != Modules[i].VkHandle) return true;
        return false;
    }

    private static Pipelines PipelinesFor(RenderTarget target)
    {
        Renderer renderer = Program.GetRenderer();
        if (_setLayout is null)
        {
            _setLayout = Utils.BuildDescriptorSetLayout(renderer, "HOME2 beams set layout", new Utils.BindingCounts { ImageSamplers = 1 }, Stages);
            var range = new VkPushConstantRange { StageFlags = Stages, Offset = ByteSize.Zero, Size = ByteSize.Of<Push>() };
            VkDescriptorSetLayout sets = _setLayout;
            _layout = renderer.Device.CreatePipelineLayout([sets], [range], null);
        }
        if (ShadersChanged())
        {
            foreach (Pipelines old in ByTarget.Values) RetiredResourceQueue.Retire(old);
            ByTarget.Clear();
        }
        var key = (target.ColorFormat, target.Samples);
        if (ByTarget.TryGetValue(key, out Pipelines? known)) return known;
        for (int i = 0; i < ShaderIds.Length; i++)
        {
            if (Shaders[i] is null && !ModLibrary.TryGet(ShaderIds[i], out Shaders[i])) throw new InvalidOperationException($"shader {ShaderIds[i]} is not in the game's library");
            Modules[i] = Shaders[i]!.Shader ?? throw new InvalidOperationException($"shader {ShaderIds[i]} did not compile");
        }
        VkPipeline cone = Build(renderer, target, 0);
        try { known = new Pipelines(cone, Build(renderer, target, 2)); }
        catch
        {
            renderer.Device.DestroyPipeline(cone, null);
            throw;
        }
        Error = null;
        return ByTarget[key] = known;
    }

    /// <summary>A pipeline that adds light: no vertex input, no depth attachment, and the view's alpha stays as it is.</summary>
    private static VkPipeline Build(Renderer renderer, RenderTarget target, int first)
    {
        VkFormat format = target.ColorFormat;
        var add = new VkPipelineColorBlendAttachmentState
        {
            BlendEnable = true,
            SrcColorBlendFactor = VkBlendFactor.One, DstColorBlendFactor = VkBlendFactor.One, ColorBlendOp = VkBlendOp.Add,
            SrcAlphaBlendFactor = VkBlendFactor.Zero, DstAlphaBlendFactor = VkBlendFactor.One, AlphaBlendOp = VkBlendOp.Add,
            ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit,
        };
        var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &add };
        VkPipelineShaderStageCreateInfo* stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        stages[0] = new VkPipelineShaderStageCreateInfo { Name = Presets.Entrypoint.Main, Stage = VkShaderStageFlags.VertexBit, Module = Modules[first] };
        stages[1] = new VkPipelineShaderStageCreateInfo { Name = Presets.Entrypoint.Main, Stage = VkShaderStageFlags.FragmentBit, Module = Modules[first + 1] };
        var input = new VkPipelineVertexInputStateCreateInfo();
        var samples = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = target.Samples };
        var depth = new VkPipelineDepthStencilStateCreateInfo();
        var formats = new VkPipelineRenderingCreateInfo { ColorAttachmentCount = 1, ColorAttachmentFormats = &format };
        var info = new VkGraphicsPipelineCreateInfo
        {
            Next = &formats,
            Layout = _layout,
            StageCount = 2,
            Stages = stages,
            DynamicState = renderer.DynamicStateInfo,
            ViewportState = renderer.ViewportState,
            VertexInputState = &input,
            InputAssemblyState = Presets.InputAssembly.TriangleList,
            RasterizationState = Presets.Rasterization.Fill.CullNone,
            MultisampleState = &samples,
            DepthStencilState = &depth,
            ColorBlendState = &blend,
        };
        return renderer.Device.CreateGraphicsPipeline(PipelineCaches.Shared, info, null);
    }

    private static VkDescriptorSet SetOf(RenderImage depth)
    {
        ulong now = Program.FrameNumber;
        for (int i = ViewSets.Count - 1; i >= 0; i--)
        {
            ViewSet known = ViewSets[i];
            // The game rebuilds the image in place when a view's size changes: only its generation tells.
            if (ReferenceEquals(known.Depth, depth) && known.Generation == depth.Generation)
            {
                known.Frame = now;
                return known.Set;
            }
            if (now - known.Frame <= ViewSetLife) continue;
            ViewSets.RemoveAt(i);
            RetiredResourceQueue.Retire(known);
        }
        Renderer renderer = Program.GetRenderer();
        var counts = new Utils.BindingCounts { ImageSamplers = 1 };
        DescriptorPoolEx pool = Utils.CreateDescriptorPool(renderer, new Span<Utils.BindingCounts>(ref counts));
        VkDescriptorSet set = renderer.Device.AllocateDescriptorSet(pool, _setLayout!);
        var image = new VkDescriptorImageInfo { ImageView = depth.ImageView, ImageLayout = VkImageLayout.DepthStencilReadOnlyOptimal, Sampler = Program.PointClampedSampler };
        Utils.WriteDescriptorSets(set, default, new Span<VkDescriptorImageInfo>(ref image), default, default, default, renderer);
        ViewSets.Add(new ViewSet { Depth = depth, Generation = depth.Generation, Pool = pool, Set = set, Frame = now });
        return set;
    }

    /// <summary>Frees everything on the GPU's side, with the device still alive. Drawing again makes it anew.</summary>
    public static void Release()
    {
        Beams.Clear();
        if (_setLayout is null) return;
        DeviceEx device = Program.GetRenderer().Device;
        device.WaitIdle();
        foreach (Pipelines pipelines in ByTarget.Values) pipelines.Dispose();
        ByTarget.Clear();
        foreach (ViewSet set in ViewSets) set.Dispose();
        ViewSets.Clear();
        device.DestroyPipelineLayout(_layout, null);
        VkDescriptorSetLayout sets = _setLayout;
        device.DestroyDescriptorSetLayout(sets, null);
        _setLayout = null;
        Array.Clear(Shaders);
    }

    /// <summary>What the game's GPU profiler holds, averaged over its complete frames: the whole frame and the beams, ms.</summary>
    public static (double Frame, double Beams, int Frames) GpuCost()
    {
        double whole = 0.0, beams = 0.0;
        int count = 0;
        foreach (ProfilerFrame frame in Profiler.Gpu.Frames)
        {
            ReadOnlySpan<Sample> samples = frame.IsValid ? frame.AsSpan() : default;
            if (samples.Length == 0) continue;
            count++;
            whole += ProfilerWindowBase.TicksToMs(samples[0].Ticks);
            foreach (Sample sample in samples)
                if (_tag is not null && sample.IdIndex == _tag.Index) beams += ProfilerWindowBase.TicksToMs(sample.Ticks);
        }
        return count == 0 ? default : (whole / count, beams / count, count);
    }
}
