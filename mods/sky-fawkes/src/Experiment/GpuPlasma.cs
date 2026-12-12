using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using SkyFawkes.Geometry;
using SkyFawkes.Gpu;

namespace SkyFawkes.Experiment;

/// <summary>
/// EXPERIMENT (docs/experiments/gpu-volumetric.md), off unless <c>skyfawkes.gpu</c> switches it on: re-entry plasma
/// made entirely on the GPU for the controlled vehicle. KSA's own <c>AeroVoxelizer</c>, as an instance of the mod's,
/// voxelizes the part meshes; compute passes solve a compressible flow round the voxels in a box aligned with the
/// airflow; a fragment pass marches the result to the scene's depth. The colours and their strength are the mod's.
/// </summary>
internal sealed unsafe partial class GpuPlasma : IDisposable
{
    internal enum View
    {
        Plasma = 0,
        Temperature = 1,
        Density = 2,
    }

    /// <summary>Sync with FlowPush in GpuFlow.glsl.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ComputePush
    {
        public Vector4 VoxelFromCellX, VoxelFromCellY, VoxelFromCellZ;
        public int VoxelsX, VoxelsY, VoxelsZ;
        public uint FirstFractionsCell;
        public int DimX, DimY, DimZ;
        public uint ReadHalf;
        public float DtOverH, Mach, Gamma;
        public uint Flags;
        public float OpenThreshold, ScalarDecay, Order, Unused;
    }

    /// <summary>Sync with DrawPush in GpuPlasma.vert and GpuPlasma.frag.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DrawPush
    {
        public float4x4 CellToClip;
        public Vector4 CameraCell, Shock, Wake, Tuning;
    }

    // ------------------------------------------------------------------ settings (skyfawkes.gpu)

    internal bool Enabled;

    /// <summary>False leaves the mod's own plasma out, to look at this one alone.</summary>
    internal bool Classic;

    internal bool ShowVoxels;
    internal bool DrawPlasma = true;
    internal View Mode;
    internal AeroVoxelSourceType Source = AeroVoxelSourceType.PartMeshes;
    internal int VoxelCells = 96;
    internal bool VoxelizeEveryFrame;
    internal int FlowCells = 96;
    internal int StepsPerFrame = 6;
    internal float Cfl = 0.25f;
    internal float Gamma = 1.4f;

    /// <summary>The solver's Mach number: a hypersonic flow keeps its shape above about this, and lower is safer.</summary>
    internal float MaxMach = 8f;

    internal float Order = 1f;
    internal float OpenThreshold = 0.6f;
    internal float Afterglow = 0.04f;
    internal float Brightness = 0.1f;
    internal float RayStride = 1f;
    internal float RaySteps = 192f;
    internal float Streaks = 0.8f;

    // ------------------------------------------------------------------ this frame's flow

    private readonly AeroVoxelVolume?[] _volumes = new AeroVoxelVolume?[1];
    private Vehicle? _vehicle;
    private ulong _updatedFrame = ulong.MaxValue;
    private Vector3 _flow;
    private float _mach;
    private PlasmaFrameParams _look;
    private float _travel;
    private AeroVoxelSourceType? _gathered;
    private bool _fresh, _failed;
    private uint _half;
    private float _cellSize;
    private Vector3 _origin, _e1, _e2;

    private bool Active => Enabled && !_failed && _vehicle is { IsDisposed: false } && Program.FrameNumber - _updatedFrame <= 1;

    /// <summary>The controlled vehicle's entry, from the frame hook.</summary>
    internal void Update(Vehicle vehicle, Vector3 flow, double mach, in PlasmaFrameParams look, double dt)
    {
        if (!Enabled || _failed) return;
        if (!ReferenceEquals(vehicle, _vehicle))
        {
            _vehicle = vehicle;
            _volumes[0] = new AeroVoxelVolume(vehicle, 0);
            _fresh = true;
        }

        _flow = flow;
        _mach = (float)Math.Clamp(mach, 1.5, MaxMach);
        _look = look;
        _updatedFrame = Program.FrameNumber;
        // The streaks run at the pace the solver carries the gas, which is how fast its eddies are seen to move.
        if (dt > 0.0) _travel = (_travel + StepsPerFrame * Cfl) % 65536f;
    }

    // ------------------------------------------------------------------ hooks

    /// <summary><c>AerodynamicEffectsRenderer.GatherVoxelSources()</c> postfix: the game gathers for its own volumes at
    /// the same point of the frame, after the parts' derived state is flushed and before the solvers start.</summary>
    internal void Gather() => Guard("gather", ref _gatherMs, () =>
    {
        if (!Active) return;
        EnsureVoxelizer();
        bool force = VoxelizeEveryFrame || _voxelizer!.CellsOnLongestAxis != VoxelCells || _gathered != Source;
        _voxelizer!.SetResolution(VoxelCells);
        _gathered = Source;
        _volumes[0]!.Gather(Source, force);
    });

    /// <summary><c>AerodynamicEffectsRenderer.Voxelize(CommandBuffer, int)</c> postfix: outside any render pass, before
    /// the frame's first one.</summary>
    internal void Compute(CommandBuffer commands, int frameIndex) =>
        Guard("compute", ref _recordMs, () => RecordCompute(commands, frameIndex));

    private void RecordCompute(CommandBuffer commands, int frameIndex)
    {
        ReadStatistics();
        if (!Active || _voxelizer is null) return;
        AeroVoxelVolume volume = _volumes[0]!;
        EnsureCompute();
        EnsureGrid();

        if (volume.NeedsVoxelizing) _voxelizations++;
        bool zone = Begin(_voxelTag, commands);
        _voxelizer.Voxelize(commands, frameIndex, _volumes);
        End(zone, commands);
        if (volume.CellSize <= 0f) return;

        ComputePush push = Place(volume);
        if (_statsWanted)
        {
            _statsMemory.AsSpan<uint>().Clear();
            push.Flags = 1;
            _statsWanted = false;
            _statsCountdown = 6;
        }

        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[2];
        var batch = new BarrierBatch(images);
        batch.Add(_field!, ImageBarrierInfo.Presets.StorageReadWriteC, inForceBarrier: true);
        batch.Add(_mask!, ImageBarrierInfo.Presets.StorageReadWriteC, inForceBarrier: true);
        batch.SubmitAndFlush(commands);

        // The voxelizer replaces its set when it grows a buffer or the game replaces its mesh buffers: read it here.
        Span<VkDescriptorSet> sets = stackalloc VkDescriptorSet[2];
        sets[0] = _flowSet;
        sets[1] = _voxelizer.DescriptorSet;
        commands.BindDescriptorSets(VkPipelineBindPoint.Compute, _computeLayout, 0, sets, default);

        if (_fresh)
        {
            // Two vec4 of zeros unpack to thin, still gas, which the inflow sweeps away within one crossing.
            commands.FillBuffer(_state.VkBuffer, ByteSize.Zero, VK.WHOLE_SIZE, 0);
            MemoryBarrier(commands, VkPipelineStageFlags2.AllTransferBit, VkAccessFlags2.TransferWriteBit);
            _fresh = false;
        }

        zone = Begin(_maskTag, commands);
        Dispatch(commands, _maskPipeline, in push);
        End(zone, commands);
        MemoryBarrier(commands, VkPipelineStageFlags2.ComputeShaderBit, VkAccessFlags2.ShaderStorageWriteBit);

        zone = Begin(_solveTag, commands);
        for (int i = 0; i < StepsPerFrame; i++)
        {
            push.ReadHalf = _half;
            Dispatch(commands, _stepPipeline, in push);
            MemoryBarrier(commands, VkPipelineStageFlags2.ComputeShaderBit, VkAccessFlags2.ShaderStorageWriteBit);
            _half = 1 - _half;
            _steps++;
        }

        End(zone, commands);

        push.ReadHalf = _half;
        zone = Begin(_fieldTag, commands);
        Dispatch(commands, _fieldPipeline, in push);
        End(zone, commands);

        batch = new BarrierBatch(images);
        batch.Add(_field!, ImageBarrierInfo.Presets.SampledReadF, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
    }

    /// <summary><c>AerodynamicEffectsRenderer.Render(CommandBuffer, IViewport)</c> postfix, inside the opaque pass: the
    /// game's own voxel view, drawing this instance's voxels.</summary>
    internal void DrawVoxels(CommandBuffer commands, IViewport viewport)
    {
        if (!ShowVoxels || !Active || _voxelizer is null || _volumes[0] is not { CellSize: > 0f }) return;
        try
        {
            RenderTarget target = viewport.OffscreenTarget;
            if (_voxelView is null || !ReferenceEquals(_voxelViewTarget, target))
            {
                if (_voxelView is not null) RetiredResourceQueue.Retire(_voxelView);
                _voxelView = new AeroVoxelDebugView(Program.GetRenderer(), target, _voxelizer.DescriptorSetLayout);
                _voxelViewTarget = target;
            }

            _voxelView.Render(commands, viewport, _volumes, _voxelizer);
        }
        catch (Exception error)
        {
            Fail("voxel view", error);
        }
    }

    /// <summary>The raymarch, after the translucency pass, where the mod's own plasma is drawn. Outside any pass.</summary>
    internal void Draw(CommandBuffer commands, IViewport viewport) =>
        Guard("draw", ref _drawRecordMs, () => RecordDraw(commands, viewport));

    private void RecordDraw(CommandBuffer commands, IViewport viewport)
    {
        if (!DrawPlasma || !Active || !_hasGrid || _cellSize <= 0f || !viewport.IsMain()) return;
        // The colour is the multisampled attachment when there is one (the game resolves it after this), the depth
        // the resolved image.
        if (viewport.OffscreenTarget is not { ColorAttachment: { } color, DepthImage: { } depth } target) return;
        EnsureDraw(target);
        EnsureDrawSet(depth);

        Camera camera = viewport.GetCamera();
        float h = _cellSize;
        var cellToAsmb = new double4x4(
            _e1.X * h, _e1.Y * h, _e1.Z * h, 0.0,
            _e2.X * h, _e2.Y * h, _e2.Z * h, 0.0,
            _flow.X * h, _flow.Y * h, _flow.Z * h, 0.0,
            _origin.X, _origin.Y, _origin.Z, 1.0);
        double4x4 cellToEgo = cellToAsmb * _vehicle!.GetMatrixAsmb2Ego(camera);
        double3 t = cellToEgo.Translation;
        double scale = -1.0 / ((double)h * h);
        var push = new DrawPush
        {
            CellToClip = float4x4.Pack(in cellToEgo) * camera.MVP.viewProjection,
            CameraCell = new Vector4(
                (float)(double3.Dot(t, cellToEgo.X.XYZ) * scale),
                (float)(double3.Dot(t, cellToEgo.Y.XYZ) * scale),
                (float)(double3.Dot(t, cellToEgo.Z.XYZ) * scale),
                _travel),
            Shock = new Vector4(_look.ShockRadiance * Brightness, MathF.Max(_look.Standoff / h, 2.5f)),
            Wake = new Vector4(_look.WakeRadiance * Brightness, (int)Mode),
            Tuning = new Vector4(RayStride, RaySteps, Streaks, _look.Seed),
        };

        bool zone = Begin(_drawTag, commands);
        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[2];
        var batch = new BarrierBatch(images);
        batch.Add(color, ImageBarrierInfo.Presets.ColorAttachmentReadWrite, inForceBarrier: true);
        batch.Add(depth, ImageBarrierInfo.Presets.DepthSampledReadF, inForceBarrier: true);
        batch.SubmitAndFlush(commands);

        // No depth attachment: the shader reads the depth, so the same image cannot be attached for writing.
        var attachment = new VkRenderingAttachmentInfo
        {
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            ImageView = color.GetRenderView(),
            ResolveMode = VkResolveModeFlags.None,
            LoadOp = VkAttachmentLoadOp.Load,
            StoreOp = VkAttachmentStoreOp.Store,
        };
        var rendering = new VkRenderingInfo
        {
            RenderArea = new VkRect2D(target.Extent),
            LayerCount = 1,
            ColorAttachmentCount = 1,
            ColorAttachments = &attachment,
        };
        commands.BeginRendering(in rendering);
        Program.SetViewport(commands);
        commands.BindPipeline(VkPipelineBindPoint.Graphics, _drawPipeline);
        VkDescriptorSet set = _drawSet;
        commands.BindDescriptorSets(VkPipelineBindPoint.Graphics, _drawLayout, 0, new ReadOnlySpan<VkDescriptorSet>(in set), default);
        commands.PushConstants(_drawLayout, DrawStages, ByteSize.Zero, push);
        commands.Draw(36, 1, 0, 0);
        commands.EndRendering();

        batch = new BarrierBatch(images);
        batch.Add(depth, ImageBarrierInfo.Presets.DepthStencilAttachmentReadWrite, inForceBarrier: true);
        batch.SubmitAndFlush(commands);
        End(zone, commands);
    }

    // ------------------------------------------------------------------ the box

    /// <summary>Places the box round the voxels along this frame's airflow and fills in a compute push.</summary>
    private ComputePush Place(AeroVoxelVolume volume)
    {
        int n = _builtCells;
        FlowFrame.Compute(_flow, out _e1, out _e2);
        float3 origin = volume.GridOriginAsmb;
        var gridOrigin = new Vector3(origin.X, origin.Y, origin.Z);
        int3 voxels = volume.Cells;
        float size = volume.CellSize;
        Vector3 half = new Vector3(voxels.X, voxels.Y, voxels.Z) * (0.5f * size);
        float across = MathF.Max(Reach(_e1, half), Reach(_e2, half)), along = Reach(_flow, half);

        // Room for the shock beside the craft, and at least as much wake as craft behind a slender one.
        float ahead = 0.3f * across;
        float h = MathF.Max(3.2f * across / n, (ahead + 3f * along) / (2 * n));
        ahead += 4f * h;
        _cellSize = h;
        _origin = gridOrigin + half - (_e1 + _e2) * (0.5f * n * h) - _flow * (along + ahead);

        Vector3 toGrid = (_origin - gridOrigin) / size;
        float k = h / size;
        return new ComputePush
        {
            VoxelFromCellX = new Vector4(_e1.X * k, _e2.X * k, _flow.X * k, toGrid.X),
            VoxelFromCellY = new Vector4(_e1.Y * k, _e2.Y * k, _flow.Y * k, toGrid.Y),
            VoxelFromCellZ = new Vector4(_e1.Z * k, _e2.Z * k, _flow.Z * k, toGrid.Z),
            VoxelsX = voxels.X,
            VoxelsY = voxels.Y,
            VoxelsZ = voxels.Z,
            FirstFractionsCell = _voxelizer!.ToShaderData(volume).FirstFractionsCell,
            DimX = n,
            DimY = n,
            DimZ = 2 * n,
            DtOverH = Cfl,
            Mach = _mach,
            Gamma = Gamma,
            OpenThreshold = OpenThreshold,
            ScalarDecay = Afterglow * 96f / n,
            Order = Order,
        };
    }

    /// <summary>How far a box of these half extents reaches along an axis.</summary>
    private static float Reach(Vector3 axis, Vector3 half) => Vector3.Dot(Vector3.Abs(axis), half);

    private void Dispatch(CommandBuffer commands, VkPipeline pipeline, in ComputePush push)
    {
        commands.BindPipeline(VkPipelineBindPoint.Compute, pipeline);
        commands.PushConstants(_computeLayout, VkShaderStageFlags.ComputeBit, ByteSize.Zero, push);
        int groups = _builtCells / 4;
        commands.Dispatch(groups, groups, 2 * groups);
    }

    /// <summary>Makes earlier writes visible to the compute passes that follow.</summary>
    private static void MemoryBarrier(CommandBuffer commands, VkPipelineStageFlags2 stage, VkAccessFlags2 access)
    {
        Span<VkMemoryBarrier2> memory = stackalloc VkMemoryBarrier2[1];
        var batch = new BarrierBatch(memory, default, default);
        var barrier = new VkMemoryBarrier2
        {
            SrcStageMask = stage,
            SrcAccessMask = access,
            DstStageMask = VkPipelineStageFlags2.ComputeShaderBit,
            DstAccessMask = VkAccessFlags2.ShaderStorageReadBit | VkAccessFlags2.ShaderStorageWriteBit,
        };
        batch.Add(in barrier);
        batch.SubmitAndFlush(commands);
    }

    /// <summary>Times a hook and turns its first exception into a switched-off experiment. The closures allocate, which
    /// a shipped hook must not.</summary>
    private void Guard(string what, ref double milliseconds, Action body)
    {
        if (!Enabled || _failed) return;
        long started = Stopwatch.GetTimestamp();
        try
        {
            body();
        }
        catch (Exception error)
        {
            Fail(what, error);
        }

        double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        milliseconds = milliseconds <= 0.0 ? elapsed : milliseconds * 0.95 + elapsed * 0.05;
    }

    private void Fail(string what, Exception error)
    {
        _failed = true;
        _error = $"{what}: {error}";
        Runtime.RuntimeLog.Report("GPU plasma experiment (" + what + ")", error);
    }
}
