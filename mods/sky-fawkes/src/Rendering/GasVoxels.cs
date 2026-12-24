using Brutal.VulkanApi;
using Core;
using KSA;
using KSA.Aero;
using RenderCore;

namespace SkyFawkes.Rendering;

/// <summary>
/// A voxelizer of the mod's own (KSA's <c>AeroVoxelizer</c>, which the game runs for its own effects) with the craft it
/// serves. One resolution holds for all of them, so craft with large and with small boxes use one each.
/// </summary>
/// <remarks>It voxelizes the part meshes, not the colliders the game's own instance uses: KSA scales a part's
/// colliders by its largest axis, which gives parts stretched one way large invisible discs. Only for a part without any
/// mesh, such as a kitten on EVA, the game takes the colliders here too.</remarks>
internal sealed class GasVoxels(int slots) : IDisposable
{
    /// <summary>How long a craft's shape may go unchecked, s: the check collects every part mesh again, so that moving
    /// parts are followed, and takes 0.02 ms for a capsule and about 1 ms for 1400 parts.</summary>
    private const double CheckSeconds = 0.5;

    private const double CheckSecondsPerMesh = 0.002;

    private readonly AeroGeometryVolume?[] _volumes = new AeroGeometryVolume?[slots];
    private readonly CraftGas?[] _craft = new CraftGas?[slots];
    private AeroVoxelizer? _voxelizer;
    private int _next;

    internal int Count { get; private set; }

    internal int Cells => _voxelizer?.CellsOnLongestAxis ?? 0;

    internal VkDescriptorSet DescriptorSet => _voxelizer!.DescriptorSet;

    /// <summary>Times a craft was voxelized.</summary>
    internal long Voxelized { get; private set; }

    /// <summary>The layout of <see cref="DescriptorSet"/>, the same for every instance of the game's class.</summary>
    /// <param name="cells">Cells along the longest side of a craft. The grid gets the game's empty margin on top, as far
    /// as its limit allows: at 128 the craft itself has two fewer.</param>
    internal VkDescriptorSetLayout Prepare(Renderer renderer, int cells)
    {
        cells = Math.Min(cells + 2 * AeroGeometryVolume.MarginCells, AeroVoxelizer.MAX_CELLS_ON_LONGEST_AXIS);
        if (_voxelizer is null)
        {
            _voxelizer = new AeroVoxelizer(renderer, renderer.MaxFramesInFlight, cells);
        }
        else if (_voxelizer.CellsOnLongestAxis != cells)
        {
            _voxelizer.SetResolution(cells);
            foreach (CraftGas? gas in _craft) gas?.ForgetShape();
        }

        return _voxelizer.DescriptorSetLayout;
    }

    internal bool TryAdd(CraftGas gas)
    {
        int slot = Array.IndexOf(_volumes, null);
        if (slot < 0) return false;
        _volumes[slot] = new AeroGeometryVolume(gas.Vehicle, slot);
        _craft[slot] = gas;
        Count++;
        gas.Attach(this, _volumes[slot]!);
        return true;
    }

    internal void Remove(CraftGas gas)
    {
        int slot = Array.IndexOf(_craft, gas);
        if (slot < 0) return;
        _volumes[slot] = null;
        _craft[slot] = null;
        Count--;
    }

    /// <summary>Collects the meshes of craft whose parts changed, and of one more whose check is due.</summary>
    internal void Gather(double now)
    {
        if (Count == 0 || _voxelizer is null) return;
        bool checkedOne = false;
        for (int i = 0; i < _craft.Length; i++)
        {
            int slot = (_next + i) % _craft.Length;
            if (_craft[slot] is not { Vehicle: { IsDisposed: false } vehicle } gas) continue;
            PartTree? tree = vehicle.Parts;
            if (tree is null || tree.IsDisposed) continue;
            // The game rebuilds a craft's aero mesh when parts come, go or deploy; its identity tells of it.
            AeroMesh? mesh = tree.Aerodynamics?.Mesh;
            bool changed = !gas.KnowsShape || !ReferenceEquals(tree, gas.Tree) || (mesh is not null && !ReferenceEquals(mesh, gas.Mesh));
            if (!changed && (checkedOne || now < gas.NextCheck)) continue;
            if (!changed)
            {
                checkedOne = true;
                _next = slot + 1;
            }

            AeroGeometryVolume volume = _volumes[slot]!;
            CrewShapes.Gathering = true;
            try
            {
                volume.Gather(AeroVoxelSourceType.PartMeshes, force: !gas.KnowsShape);
            }
            finally
            {
                CrewShapes.Gathering = false;
            }

            gas.Crew = CrewShapes.Last;
            gas.Gathered(tree, mesh, now + CheckSeconds + CheckSecondsPerMesh * volume.MeshCount);
        }
    }

    /// <summary>Voxelizes the craft whose meshes changed. Outside any render pass.</summary>
    /// <returns>Whether there were any.</returns>
    internal bool Voxelize(CommandBuffer commands, int frameIndex)
    {
        if (_voxelizer is null) return false;
        int pending = 0;
        for (int slot = 0; slot < _volumes.Length; slot++)
        {
            if (_volumes[slot] is not { NeedsVoxelizing: true }) continue;
            pending++;
            _craft[slot]!.ShapeChanged();
        }

        if (pending == 0) return false;
        Voxelized += pending;
        _voxelizer.Voxelize(commands, frameIndex, _volumes);
        return true;
    }

    internal uint FirstCell(AeroGeometryVolume volume) => _voxelizer!.ToShaderData(volume).FirstFractionsCell;

    public void Dispose() => _voxelizer?.Dispose();
}
