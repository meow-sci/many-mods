using System.Numerics;
using Brutal.Numerics;
using KSA;
using KSA.Aero;
using SkyFawkes.Gpu;

namespace SkyFawkes.Rendering;

/// <summary>The gas round one craft: its voxels, its box and when that is solved. Main thread only.</summary>
internal sealed class CraftGas(Vehicle vehicle)
{
    internal Vehicle Vehicle { get; } = vehicle;

    // ---- shape

    internal GasVoxels? Voxels { get; private set; }

    internal AeroVoxelVolume? Volume { get; private set; }

    internal PartTree? Tree { get; private set; }

    internal AeroMesh? Mesh { get; private set; }

    internal double NextCheck { get; private set; }

    /// <summary>Kittens on its seats that are part of its shape.</summary>
    internal int Crew;

    /// <summary>False until the craft's meshes were collected once for its present voxelizer.</summary>
    internal bool KnowsShape { get; private set; }

    /// <summary>The craft's voxels changed: its solid cells and surface points are to be worked out again.</summary>
    internal bool ShapeIsNew;

    internal void Attach(GasVoxels voxels, AeroVoxelVolume volume)
    {
        Voxels?.Remove(this);
        (Voxels, Volume) = (voxels, volume);
        ForgetShape();
    }

    internal void ForgetShape() => KnowsShape = false;

    internal void Gathered(PartTree tree, AeroMesh? mesh, double nextCheck)
    {
        (Tree, NextCheck, KnowsShape) = (tree, nextCheck, true);
        if (mesh is not null) Mesh = mesh;
    }

    internal void ShapeChanged() => ShapeIsNew = true;

    /// <summary>The box the craft's parts fill, from its voxels. False before the first voxelization.</summary>
    internal bool TryGetBounds(out Vector3 centre, out Vector3 half)
    {
        centre = half = default;
        if (Volume is not { CellSize: > 0f } volume) return false;
        float3 origin = volume.GridOriginAsmb;
        int3 cells = volume.Cells;
        half = new Vector3(cells.X, cells.Y, cells.Z) * (0.5f * volume.CellSize);
        centre = new Vector3(origin.X, origin.Y, origin.Z) + half;
        return true;
    }

    // ---- box

    internal GasBox? Box;

    /// <summary>The box this one takes its first gas from, and where that lay; null for undisturbed air.</summary>
    internal GasBox? SeedBox;

    internal GasPlacement SeedPlacement;
    internal Vehicle? SeedVehicle;
    internal bool NeedsSeed;

    /// <summary>Where the gas came from when the box was last made, for diagnostics.</summary>
    internal string? SeededFrom;

    internal void SeedFrom(GasBox box, in GasPlacement placement, Vehicle vehicle) =>
        (SeedBox, SeedPlacement, SeedVehicle) = (box, placement, vehicle);

    /// <summary>The box as it was last solved, and as it is drawn in this frame.</summary>
    internal GasPlacement Solved, Placement;

    internal Vector3 SolvedCentre;
    internal SolveClock Clock;

    /// <summary>The steps to record in this frame.</summary>
    internal int Steps;

    // ---- this frame

    /// <summary>The frame this craft was last submitted in.</summary>
    internal ulong Frame;

    internal float Mach;

    /// <summary>Cells across the box the planner gave it.</summary>
    internal int WantedCells;

    internal float Pixels;

    internal long StepsMade;
}
