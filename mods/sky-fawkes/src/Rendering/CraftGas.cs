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

    internal AeroGeometryVolume? Volume { get; private set; }

    internal PartTree? Tree { get; private set; }

    internal AeroMesh? Mesh { get; private set; }

    internal double NextCheck { get; private set; }

    /// <summary>Kittens on its seats that are part of its shape.</summary>
    internal int Crew;

    /// <summary>False until the craft's meshes were collected once for its present voxelizer.</summary>
    internal bool KnowsShape { get; private set; }

    /// <summary>The craft's voxels changed: its solid cells and surface points are to be worked out again.</summary>
    internal bool ShapeIsNew;

    internal void Attach(GasVoxels voxels, AeroGeometryVolume volume)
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

    private Vector3 _centre, _half;

    /// <summary>Its present voxels are made. Not so for a few frames after it changed to another voxelizer.</summary>
    internal bool HasVoxels => Volume is { CellSize: > 0f, NeedsVoxelizing: false };

    /// <summary>The box the craft's parts fill, from its voxels. False before the first voxelization.</summary>
    /// <remarks>While it changes to voxels of another size this stays the box of the last ones. The size of the box on
    /// the screen decides which voxels it gets: going back to the game's bounding box meanwhile, which can be half
    /// as large again, had a craft near the limit change to and fro without end, and its trail with it.</remarks>
    internal bool TryGetBounds(out Vector3 centre, out Vector3 half)
    {
        if (Volume is { CellSize: > 0f } volume)
        {
            float3 origin = volume.GridOriginAsmb;
            int3 cells = volume.Cells;
            Vector3 grid = new Vector3(cells.X, cells.Y, cells.Z) * (0.5f * volume.CellSize);
            _centre = new Vector3(origin.X, origin.Y, origin.Z) + grid;
            // The game keeps MarginCells empty cells on every side of the parts.
            _half = grid - new Vector3(AeroGeometryVolume.MarginCells * volume.CellSize);
        }

        (centre, half) = (_centre, _half);
        return half != default;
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

    /// <summary>The box its gas lies in: <see cref="Solved"/>, or one that differs from it by less than
    /// <see cref="GasTurn.LeastShift"/>.</summary>
    internal GasPlacement Held;

    /// <summary>Its gas is to be turned from <see cref="Held"/> to <see cref="Solved"/> before it is solved.</summary>
    internal bool NeedsTurn;

    internal Vector3 SolvedHalf;

    internal long Turns;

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

    /// <summary>Angle between the airflow it was last submitted with and the craft's own, degrees, for diagnostics.</summary>
    internal double FlowLag;

    /// <summary>How fast the craft turns against the airflow, and the pace the planner gave it for that.</summary>
    internal Haste Haste;

    internal float Pace = 1f;

    /// <summary>How much of its glow was last drawn from the copies of the field at half and at a quarter of its cells.</summary>
    internal Vector2 Copies;

    /// <summary>The camera was last near enough for its strands to be spread out beside it (Streamer.vert).</summary>
    internal bool CloseStrands;

    /// <summary>The last view that drew it drew its soft layers at a quarter of the view's resolution.</summary>
    internal bool QuarterGlow;

    internal long StepsMade;
}
