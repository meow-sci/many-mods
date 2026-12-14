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
using SkyFawkes.Gpu;
using SkyFawkes.Physics;

namespace SkyFawkes.Rendering;

/// <summary>The compute side: voxels, solid cells, solver steps and the field the views sample.</summary>
internal sealed unsafe partial class PlasmaRenderer
{
    private const float Courant = 0.25f;
    /// <summary>Ratio of specific heats: hot air gives its energy to breaking up its molecules and not to pressure, so a
    /// hypersonic shock layer is denser and lies closer to the hull than at the 1.4 of cold air.</summary>
    internal static float Gamma = 1.2f;

    /// <summary>The solver's Mach number is held to this: a hypersonic flow keeps its shape above about 6.</summary>
    private const float MaxMach = 8f;

    private const float MinMach = 1.5f;

    /// <summary>A cell less open than this is solid.</summary>
    private const float OpenThreshold = 0.6f;

    /// <summary>Share of the afterglow lost in crossing a box's width.</summary>
    private const float AfterglowDecay = 1.2f;

    /// <summary>Boxes made in one frame at most: a break-up spreads its boxes over a few.</summary>
    private const int MaxNewBoxes = 4;

    /// <summary>The craft the passes run for in this frame.</summary>
    private readonly List<CraftGas> _solving = new(16);

    private uint _frameIndex;
    private ulong _computedFrame = ulong.MaxValue;

    /// <summary>Records this frame's voxelization and solving. Outside any render pass, before the frame's first.</summary>
    public void Compute(CommandBuffer commands, int frameIndex)
    {
        if (_disposed || _failed || _items.Count == 0) return;
        try
        {
            if (Program.GetRenderer() is { } renderer) RecordCompute(commands, frameIndex, renderer);
        }
        catch (Exception ex)
        {
            Fail("solving", ex);
        }
        finally
        {
            GameProfiler.EndGpu(commands);
        }
    }

    private void RecordCompute(CommandBuffer commands, int frameIndex, Renderer renderer)
    {
        ReadCounts();
        VkDescriptorSetLayout voxelLayout = _fine.Prepare(renderer, _quality.VoxelCells);
        _coarse.Prepare(renderer, CoarseVoxels);
        EnsureGpu(renderer, voxelLayout);
        _frameIndex = (uint)frameIndex;
        _computedFrame = Program.FrameNumber;
        _written = 0;

        GameProfiler.BeginGpu(GameProfiler.Gpu.Voxels, commands);
        _current.Voxelized = _fine.Voxelize(commands, frameIndex) | _coarse.Voxelize(commands, frameIndex);
        GameProfiler.EndGpu(commands);

        Schedule(CollectionsMarshal.AsSpan(_items), renderer);
        if (_noiseReady && _solving.Count == 0) return;

        GameProfiler.BeginGpu(GameProfiler.Gpu.Gas, commands);
        MakeNoise(commands);
        if (_solving.Count > 0) Solve(commands);
        GameProfiler.EndGpu(commands);
    }

    /// <summary>Decides which craft are solved in this frame, makes the boxes they lack and places all of them.</summary>
    private void Schedule(Span<PlasmaDrawItem> items, Renderer renderer)
    {
        _solving.Clear();
        int made = 0;
        for (int i = 0; i < items.Length; i++)
        {
            ref PlasmaDrawItem item = ref items[i];
            CraftGas gas = item.Gas;
            gas.Steps = 0;
            gas.NeedsSeed = gas.NeedsTurn = false;
            gas.SeedBox = null;
            if (gas.WantedCells == 0) continue;

            Vector3 flow = FlowOrDefault(item.Frame.FlowDirection);
            bool ready = gas.TryGetBounds(out Vector3 centre, out Vector3 half) && gas.HasVoxels;
            GasBox? old = gas.Box;
            bool fresh = ready && old?.Cells != gas.WantedCells && made < MaxNewBoxes;
            if (fresh)
            {
                made++;
                gas.Box = new GasBox(renderer, gas.WantedCells, _computeSetLayout, _boxSetLayout);
                gas.NeedsSeed = true;
                gas.ShapeIsNew = true;
                gas.SeededFrom = old is not null ? "own" : "air";
                if (old is not null)
                {
                    // Read in this frame for the last time, and freed once no frame in flight uses it.
                    gas.SeedFrom(old, in gas.Held, gas.Vehicle);
                    RetiredResourceQueue.Retire(old);
                }
                else if (FindSource(gas, in item) is { } source)
                {
                    // That craft may have been placed anew earlier in this loop; its gas still lies in the old cells.
                    gas.SeedFrom(source.Box!, in source.Held, source.Vehicle);
                    gas.SeededFrom = source.Vehicle.Id;
                }
            }

            if (gas.Box is not { } box) continue;
            int cells = box.Cells;
            if (ready)
            {
                bool turned = gas.Clock.Observe(flow, Math.Clamp(gas.Mach, MinMach, MaxMach), cells);
                if (gas.ShapeIsNew) gas.Clock.Restart(cells);
                gas.Steps = gas.Clock.Take(cells, _seconds, _solverSpeed, _alwaysSolve, gas.Pace);
                if (gas.ShapeIsNew || turned) gas.Steps = Math.Max(gas.Steps, 1);
            }

            if (gas.Steps == 0)
            {
                gas.Placement = gas.Solved.Cells == 0 ? default : gas.Solved.Turned(gas.SolvedCentre, flow);
                continue;
            }

            GasPlacement now = GasPlacement.Around(centre, half, flow, cells, in gas.Solved);
            if (!fresh && Vector3.Distance(centre, gas.SolvedCentre) > gas.Held.CellSize)
            {
                // Parts came or went: the box fits the craft anew, and the gas stays where it was.
                gas.NeedsSeed = true;
                gas.SeedFrom(box, in gas.Held, gas.Vehicle);
            }
            else if (!fresh) gas.NeedsTurn = GasTurn.Shift(in gas.Held, in now, centre, half) > GasTurn.LeastShift;

            gas.Solved = gas.Placement = now;
            (gas.SolvedCentre, gas.SolvedHalf) = (centre, half);
            _solving.Add(gas);
        }

        _current.NewBoxes = made;
    }

    /// <summary>The craft whose gas a new craft appeared in: what it broke off from.</summary>
    private CraftGas? FindSource(CraftGas gas, in PlasmaDrawItem item)
    {
        Camera camera = Program.GetMainCamera();
        double3 at = TransformPoint(item.Centre, gas.Vehicle.GetMatrixAsmb2Ego(camera));
        CraftGas? nearest = null;
        double least = double.MaxValue;
        foreach (CraftGas other in _gases)
        {
            if (ReferenceEquals(other, gas) || other.Box is not { HasField: true } || other.Vehicle.IsDisposed
                || Program.FrameNumber - other.Frame > 2) continue;
            double3 local = TransformPoint(at, Inverse(other.Vehicle.GetMatrixAsmb2Ego(camera)));
            var p = new Vector4(ToVector(local), 1f);
            GasPlacement box = other.Solved;
            float x = Vector4.Dot(box.CellRow(box.AxisX), p), y = Vector4.Dot(box.CellRow(box.AxisY), p), z = Vector4.Dot(box.CellRow(box.Flow), p);
            if (!(x > 0f && y > 0f && z > 0f && x < box.Cells && y < box.Cells && z < box.Length)) continue;
            double distance = Vector3.Distance(ToVector(local), other.SolvedCentre);
            if (distance < least) (least, nearest) = (distance, other);
        }

        return nearest;
    }

    private void Solve(CommandBuffer commands)
    {
        Span<VkImageMemoryBarrier2> images = stackalloc VkImageMemoryBarrier2[GasBox.Images * DetailPlanner.MaxCraft];
        var batch = new BarrierBatch(images);
        foreach (CraftGas gas in _solving) gas.Box!.Transition(ref batch, write: true);
        batch.SubmitAndFlush(commands);

        SeedBoxes(commands);
        PickSurfacePoints(commands);

        foreach (CraftGas gas in _solving)
        {
            GasPush push = PushOf(gas);
            SetVoxels(ref push, gas);
            GasPlacement p = gas.Placement;
            float size = gas.Volume!.CellSize, k = p.CellSize / size;
            Vector3 toGrid = (p.Origin - ToVector(gas.Volume.GridOriginAsmb)) / size;
            push.FromCellX = new Vector4(p.AxisX.X * k, p.AxisY.X * k, p.Flow.X * k, toGrid.X);
            push.FromCellY = new Vector4(p.AxisX.Y * k, p.AxisY.Y * k, p.Flow.Y * k, toGrid.Y);
            push.FromCellZ = new Vector4(p.AxisX.Z * k, p.AxisY.Z * k, p.Flow.Z * k, toGrid.Z);
            Dispatch(commands, Pass.Solid, gas, gas.Voxels!.DescriptorSet, in push, Groups(gas.Box!));
        }

        Barrier(commands);
        foreach (CraftGas gas in _solving) Dispatch(commands, Pass.Walls, gas, PushOf(gas), Groups(gas.Box!));
        Barrier(commands);

        // Every craft's n-th step together: one wait a step, however many craft there are.
        int most = 0;
        foreach (CraftGas gas in _solving) most = Math.Max(most, gas.Steps);
        for (int step = 0; step < most; step++)
        {
            foreach (CraftGas gas in _solving)
            {
                if (step >= gas.Steps) continue;
                GasBox box = gas.Box!;
                Dispatch(commands, Pass.Step, gas, PushOf(gas), Groups(box));
                box.Half = 1u - box.Half;
                gas.StepsMade++;
                _current.Steps++;
                _current.CellSteps += 2L * box.Cells * box.Cells * box.Cells;
            }

            Barrier(commands);
        }

        foreach (CraftGas gas in _solving) Dispatch(commands, Pass.Field, gas, PushOf(gas), Groups(gas.Box!));
        Barrier(commands);
        foreach (CraftGas gas in _solving)
        {
            // Four bricks a group, four cells a brick.
            int across = (gas.Box!.Cells + 15) / 16;
            Dispatch(commands, Pass.Bricks, gas, PushOf(gas), new int3(across, across, (2 * gas.Box.Cells + 15) / 16));
            GasPush push = PushOf(gas);
            GasPlacement p = gas.Placement;
            (push.FromCellX, push.FromCellY, push.FromCellZ) = (p.CellRow(p.AxisX), p.CellRow(p.AxisY), p.CellRow(p.Flow));
            Dispatch(commands, Pass.Streams, gas, in push, new int3(LookTuning.SurfacePoints / 64, 1, 1));
            gas.Box.HasField = true;
            gas.ShapeIsNew = false;
        }

        Barrier(commands);
        batch = new BarrierBatch(images);
        foreach (CraftGas gas in _solving) gas.Box!.Transition(ref batch, write: false);
        batch.SubmitAndFlush(commands);
        _current.Solved = _solving.Count;
    }

    private void SeedBoxes(CommandBuffer commands)
    {
        bool any = false;
        foreach (CraftGas gas in _solving)
        {
            if (!gas.NeedsSeed && !gas.NeedsTurn) continue;
            any = true;
            if (gas.NeedsSeed) Seed(commands, gas);
            else Turn(commands, gas);
        }

        if (!any) return;
        Barrier(commands);
        // Only now: a craft may have read the gas of another that was itself moved.
        foreach (CraftGas gas in _solving)
        {
            if (!gas.NeedsSeed && !gas.NeedsTurn) continue;
            gas.Box!.Half = gas.NeedsTurn || ReferenceEquals(gas.SeedBox, gas.Box) ? 1u - gas.Box.Half : 0u;
            gas.Held = gas.Placement;
        }
    }

    /// <summary>Turns the gas next to the hull along with it, from where the craft's gas lies to the box it now has.</summary>
    private void Turn(CommandBuffer commands, CraftGas gas)
    {
        GasPush push = PushOf(gas);
        GasPlacement to = gas.Placement;
        GasTurn turn = GasTurn.Between(in gas.Held, in to, gas.SolvedCentre);
        Vector3 half = gas.SolvedHalf / to.CellSize;
        push.FromCellX = new Vector4(to.AxisX.X, to.AxisY.X, to.Flow.X, half.X);
        push.FromCellY = new Vector4(to.AxisX.Y, to.AxisY.Y, to.Flow.Y, half.Y);
        push.FromCellZ = new Vector4(to.AxisX.Z, to.AxisY.Z, to.Flow.Z, half.Z);
        push.Turn = new Vector4(turn.Turn, turn.Scale);
        (push.MiddleFrom, push.MiddleTo) = (turn.MiddleFrom, turn.MiddleTo);
        Dispatch(commands, Pass.Turn, gas, in push, Groups(gas.Box!));
        gas.Turns++;
    }

    private void Seed(CommandBuffer commands, CraftGas gas)
    {
        GasPush push = PushOf(gas);
        GasBox box = gas.Box!;
        push.ReadHalf = 0u;
        if (gas.SeedBox is not { } other)
        {
            push.Flags |= GasPush.Fresh;
            Dispatch(commands, Pass.Seed, gas, box.ComputeSet, in push, Groups(box));
            return;
        }

        if (ReferenceEquals(other, box)) push.ReadHalf = 1u - box.Half;
        GasPlacement from = gas.SeedPlacement, to = gas.Placement;
        double3 origin = new(to.Origin.X, to.Origin.Y, to.Origin.Z), x = Edge(to.AxisX), y = Edge(to.AxisY), z = Edge(to.Flow);
        if (!ReferenceEquals(gas.SeedVehicle, gas.Vehicle))
        {
            // Assembly axes of this craft -> of the other.
            Camera camera = Program.GetMainCamera();
            double4x4 change = gas.Vehicle.GetMatrixAsmb2Ego(camera) * Inverse(gas.SeedVehicle!.GetMatrixAsmb2Ego(camera));
            (origin, x, y, z) = (TransformPoint(origin, in change), TransformPoint(x, in change), TransformPoint(y, in change), TransformPoint(z, in change));
        }

        Vector3 start = ToVector(origin), dx = ToVector(x - origin), dy = ToVector(y - origin), dz = ToVector(z - origin);
        push.FromCellX = Row(from.CellRow(from.AxisX));
        push.FromCellY = Row(from.CellRow(from.AxisY));
        push.FromCellZ = Row(from.CellRow(from.Flow));
        (push.OtherCellsX, push.OtherCellsY, push.OtherCellsZ) = (other.Cells, other.Cells, 2 * other.Cells);
        push.OtherFirst = other.Half;
        Dispatch(commands, Pass.Seed, gas, other.ComputeSet, in push, Groups(box));

        double3 Edge(Vector3 axis)
        {
            Vector3 p = to.Origin + axis * to.CellSize;
            return new double3(p.X, p.Y, p.Z);
        }

        Vector4 Row(Vector4 row)
        {
            var axis = new Vector3(row.X, row.Y, row.Z);
            return new Vector4(Vector3.Dot(axis, dx), Vector3.Dot(axis, dy), Vector3.Dot(axis, dz), Vector3.Dot(axis, start) + row.W);
        }
    }

    /// <summary>Picks the points on the hull that streamers and sparks start from, for craft whose shape is new.</summary>
    private void PickSurfacePoints(CommandBuffer commands)
    {
        bool any = false;
        foreach (CraftGas gas in _solving)
        {
            if (!gas.ShapeIsNew) continue;
            any = true;
            commands.FillBuffer(gas.Box!.Picks, ByteSize.Zero, VK.WHOLE_SIZE, -1);
        }

        if (!any) return;
        Barrier(commands, VkPipelineStageFlags2.AllTransferBit, VkAccessFlags2.TransferWriteBit);
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (CraftGas gas in _solving)
            {
                if (!gas.ShapeIsNew) continue;
                GasPush push = PushOf(gas);
                SetVoxels(ref push, gas);
                push.FromCellX = new Vector4(ToVector(gas.Volume!.GridOriginAsmb), gas.Volume.CellSize);
                int3 cells = gas.Volume.Cells;
                Dispatch(commands, pass == 0 ? Pass.Pick : Pass.Emitters, gas, gas.Voxels!.DescriptorSet, in push, pass == 0
                    ? new int3((cells.X + 3) / 4, (cells.Y + 3) / 4, (cells.Z + 3) / 4)
                    : new int3(LookTuning.SurfacePoints / 64, 1, 1));
            }

            Barrier(commands);
        }
    }

    private static void SetVoxels(ref GasPush push, CraftGas gas)
    {
        int3 cells = gas.Volume!.Cells;
        (push.OtherCellsX, push.OtherCellsY, push.OtherCellsZ) = (cells.X, cells.Y, cells.Z);
        push.OtherFirst = gas.Voxels!.FirstCell(gas.Volume);
    }

    private GasPush PushOf(CraftGas gas)
    {
        int n = gas.Box!.Cells;
        return new GasPush
        {
            DimX = n,
            DimY = n,
            DimZ = 2 * n,
            ReadHalf = gas.Box.Half,
            DtOverH = Courant,
            Mach = Math.Clamp(gas.Mach, MinMach, MaxMach),
            Gamma = PlasmaRenderer.Gamma,
            OpenThreshold = OpenThreshold,
            AfterglowDecay = AfterglowDecay / n,
            Flags = _countdown == CountFrames && ReferenceEquals(gas, _counted) ? GasPush.Count : 0u,
        };
    }

    private static int3 Groups(GasBox box) => new(box.Cells / 4, box.Cells / 4, box.Cells / 2);

    private void Dispatch(CommandBuffer commands, Pass pass, CraftGas gas, in GasPush push, int3 groups)
    {
        VkDescriptorSet set = gas.Box!.ComputeSet;
        commands.BindPipeline(VkPipelineBindPoint.Compute, _passes[(int)pass]);
        commands.BindDescriptorSets(VkPipelineBindPoint.Compute, _gasLayout, 0, new ReadOnlySpan<VkDescriptorSet>(in set), default);
        commands.PushConstants(_gasLayout, VkShaderStageFlags.ComputeBit, ByteSize.Zero, push);
        commands.Dispatch(groups.X, groups.Y, groups.Z);
    }

    /// <summary>A pass that also reads another box (<see cref="Pass.Seed"/>) or the craft's voxels.</summary>
    private void Dispatch(CommandBuffer commands, Pass pass, CraftGas gas, VkDescriptorSet other, in GasPush push, int3 groups)
    {
        VkPipelineLayout layout = LayoutOf(pass);
        Span<VkDescriptorSet> sets = stackalloc VkDescriptorSet[2];
        (sets[0], sets[1]) = (gas.Box!.ComputeSet, other);
        commands.BindPipeline(VkPipelineBindPoint.Compute, _passes[(int)pass]);
        commands.BindDescriptorSets(VkPipelineBindPoint.Compute, layout, 0, sets, default);
        commands.PushConstants(layout, VkShaderStageFlags.ComputeBit, ByteSize.Zero, push);
        commands.Dispatch(groups.X, groups.Y, groups.Z);
    }

    /// <summary>Makes earlier writes visible to the passes that follow, and to the vertex stages, which read the surface
    /// points.</summary>
    private static void Barrier(CommandBuffer commands, VkPipelineStageFlags2 stage = VkPipelineStageFlags2.ComputeShaderBit,
        VkAccessFlags2 access = VkAccessFlags2.ShaderStorageWriteBit)
    {
        Span<VkMemoryBarrier2> memory = stackalloc VkMemoryBarrier2[1];
        var batch = new BarrierBatch(memory, default, default);
        var barrier = new VkMemoryBarrier2
        {
            SrcStageMask = stage,
            SrcAccessMask = access,
            DstStageMask = VkPipelineStageFlags2.ComputeShaderBit | VkPipelineStageFlags2.VertexShaderBit,
            DstAccessMask = VkAccessFlags2.ShaderStorageReadBit | VkAccessFlags2.ShaderStorageWriteBit,
        };
        batch.Add(in barrier);
        batch.SubmitAndFlush(commands);
    }

    // ---- counts, when a test asks for them

    /// <summary>Frames between a count and reading it: by then no frame in flight writes it.</summary>
    private const int CountFrames = 8;

    private CraftGas? _counted;
    private int _countdown = -1;

    /// <summary>Solid cells, repaired cells, highest temperature and density (thousandths of the stagnation temperature and
    /// of the free-stream density), surface points and cells of undisturbed air of the last count, or null. Those of the
    /// steps are summed over one frame's.</summary>
    internal uint[]? Counts { get; private set; }

    /// <summary>Has the next frame's passes count a craft's cells; <see cref="Counts"/> has them a few frames later.</summary>
    internal void Count(CraftGas gas)
    {
        Counts = null;
        (_counted, _countdown) = (gas, CountFrames + 1);
    }

    private void ReadCounts()
    {
        if (_countdown < 0 || _counted is not { Box: { } box } gas) return;
        _countdown--;
        if (_countdown == CountFrames)
        {
            box.Statistics.Clear();
            // So that every pass runs in this frame, the surface points' too.
            gas.ShapeIsNew = true;
        }
        else if (_countdown == 0)
        {
            Counts = box.Statistics.ToArray();
            _countdown = -1;
        }
    }
}
