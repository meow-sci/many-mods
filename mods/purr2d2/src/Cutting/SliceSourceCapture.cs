using System.Diagnostics;
using Brutal.Numerics;
using KSA;
using KSA.Deformation;
using Purr2D2.Core;
using Purr2D2.Rendering;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Cutting;

/// <summary>Copies a part's native buffers on the main thread, whole meshes at a time. The worker receives no live references.</summary>
internal sealed class SliceSourceCapture : IDisposable
{
    private sealed record Node(Part Part, double4x4 Transform, MeshReference?[] Meshes, SliceMaterialData[] Materials);
    private const double FrameBudgetMs = 2;
    private readonly SlicePlaneRequest _plane;
    private readonly Part _full;
    private readonly Vehicle _vehicle;
    private readonly float _mass;
    private readonly List<Node> _nodes = new();
    private readonly IEnumerator<int> _steps;
    internal long EstimatedBytes { get; private set; }
    internal bool EstimateDone { get; private set; }
    internal long RetainedBytes => Input?.Bytes ?? 0;
    internal SliceInput? Input { get; private set; }
    internal bool Done { get; private set; }

    /// <param name="plane">In the coordinates of the part's vehicle assembly.</param>
    internal SliceSourceCapture(Part struck, SlicePlaneRequest plane)
    {
        _plane = plane;
        _full = struck.StructuralPart;
        _vehicle = _full.Tree?.OwningVehicle ?? throw new InvalidOperationException("Source vessel is unavailable.");
        if (!NativeSlicePhysics.ValidateSource(_full, out var reason)) throw new InvalidDataException(reason);
        _mass = NativeSlicePhysics.SourceMass(_full);
        _steps = Copy().GetEnumerator();
    }

    /// <summary>Reads mesh sizes only.</summary>
    internal void AdvanceEstimate()
    {
        if (EstimateDone) return;
        long triangles = 0;
        foreach (var part in Parts())
            foreach (var model in EnumerateModels(part))
                foreach (var primitive in model.Mesh?.HostPrimitives ?? []) triangles += NativeMeshCopy.Triangles(primitive);
        EstimatedBytes = NativeMeshCopy.EstimatedBytes(triangles); EstimateDone = true;
    }

    internal void Advance()
    {
        if (Done) return;
        long start = Stopwatch.GetTimestamp();
        do { if (!_steps.MoveNext()) { Done = true; _steps.Dispose(); break; } }
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < FrameBudgetMs);
    }

    internal bool IsCurrent(Part source, IsolatedSliceSource? isolated = null)
    {
        if (source.StructuralPart != _full || _full.SubParts.Length + 1 != _nodes.Count) return false;
        if (isolated == null)
        {
            if (_vehicle.IsDisposed || _full.Tree?.OwningVehicle != _vehicle) return false;
        }
        else if (isolated.Source != _full || !isolated.IsCurrent(out _)) return false;
        foreach (var node in _nodes)
        {
            var expected = isolated == null ? node.Transform : node.Transform * isolated.SourceToIsolated;
            // Split can rotate/rebase an assembly, including docking-port roots.
            // Compare transformed capture points with numerical tolerance while
            // retaining the exact owner/tree gate above against later edits.
            if (node.Part.FullPart != _full || (isolated == null
                ? !node.Part.MatrixAsmb2VehicleAsmb.Equals(expected) : !SliceSourceFrame.SameTransform(node.Part.MatrixAsmb2VehicleAsmb, expected))) return false;
            var models = Models(node.Part);
            if (models.Count != node.Meshes.Length) return false;
            for (int i = 0; i < models.Count; i++)
                if (!ReferenceEquals(models[i].Mesh, node.Meshes[i])
                    || (models[i].Material?.Id ?? "") != node.Materials[i].Id || models[i].Glass != node.Materials[i].Glass) return false;
        }
        return Math.Abs(NativeSlicePhysics.SourceMass(_full) - _mass) <= Math.Max(.001, _mass * 2e-5);
    }

    private Part[] Parts() => [_full, .. _full.SubParts];

    private IEnumerable<int> Copy()
    {
        var groups = new List<SliceSource>(); var foliage = new List<SlicePrimitive>(); var foliageTransform = double4x4.Identity;
        var materials = new Dictionary<int, SliceMaterialData>(); var indices = new Dictionary<SliceMaterialData, int>();
        var topology = FragmentTopology.Find(_full.Template.Id);
        foreach (var part in Parts())
        {
            if (_vehicle.IsDisposed || part.FullPart.Tree?.OwningVehicle != _vehicle) throw new InvalidOperationException("Source changed during capture.");
            var transform = part.MatrixAsmb2VehicleAsmb; var models = Models(part);
            _nodes.Add(new(part, transform, models.Select(m => m.Mesh).ToArray(),
                models.Select(m => new SliceMaterialData(m.Material?.Id ?? "", m.Glass)).ToArray()));
            var plain = new List<SlicePrimitive>();
            foreach (var (mesh, material, glass) in models)
            {
                // A model that shows nothing has nothing to cut.
                if (mesh?.HostPrimitives == null) continue;
                FragmentFoliageRun leaf = default;
                bool foliar = topology?.TryFoliage(mesh.Id, out leaf) == true;
                if (foliar && !ClutterTintShader.FoliageReady)
                    throw new InvalidDataException("The native foliage renderer is unavailable; preserving this fragment's appearance.");
                ClutterSurfaceTint.TryRead(mesh.Id, out uint color, out uint luminosity);
                // A material that only exists inline cannot be named by a saved fragment.
                string name = material is { IsReferenceable: true } && !string.IsNullOrEmpty(material.Id) ? material.Id : FragmentAssetWriter.CapMaterial;
                var surface = new SliceMaterialData(name, glass, color, luminosity, foliar, leaf.DoubleSided, leaf.KeepBackfaceNormals);
                if (!indices.TryGetValue(surface, out int index)) { indices.Add(surface, index = indices.Count); materials.Add(index, surface); }
                var dents = foliar ? null : Dents(part, mesh);
                var dented = new List<SlicePrimitive>();
                foreach (var primitive in mesh.HostPrimitives)
                {
                    if (NativeMeshCopy.Copy(primitive, index, foliar ? leaf.Triangles : int.MaxValue) is { } copy)
                        (foliar ? foliage : dents != null ? dented : plain).Add(copy);
                    yield return 0;
                }
                if (foliar) foliageTransform = transform;
                if (dented.Count > 0) groups.Add(new(dented.ToArray(), transform, copy => Press(copy, dents!)));
            }
            if (plain.Count > 0) groups.Add(new(plain.ToArray(), transform));
            yield return 0;
        }
        if (groups.Count == 0) throw new InvalidDataException("This part has no surface that can be cut.");
        Input = new(groups.ToArray(), SlicePlaneStrategies.Select(_plane), materials, _mass)
        {
            CutKind = topology?.CutKind ?? SliceCutKind.Metal,
            Foliage = foliage.Count > 0 ? new(foliage.ToArray(), foliageTransform) : null
        };
        if (!IsCurrent(_full)) throw new InvalidOperationException("Source changed during capture; try again.");
    }

    /// <summary>The dents the game's renderer presses into this mesh, in mesh coordinates.</summary>
    private static Dent[]? Dents(Part part, MeshReference mesh)
    {
        // No render frame has this number, so the renderer still rebuilds its own view of the dents.
        if (part.Tree is not { } tree || !FxDeformation.TryGetDentsForTree(tree, ulong.MaxValue - 1, out var all)) return null;
        var matrix = part.ComputeMatrixAsmb2VehicleAsmb(); var near = new Dent[FxDeformation.MaxDents];
        int count = FxDeformation.GatherForSubPart(all, in matrix, mesh.BoundsCenter, mesh.BoundsRadius, near);
        // Gathering packs each radius as the shader wants it, 1 / r^2. The field on the CPU takes the radius.
        for (int i = 0; i < count; i++) near[i].Radius = 1 / MathF.Sqrt(near[i].Radius);
        return count > 0 ? near[..count] : null;
    }

    /// <summary>Worker: the same displacement as the game's vertex shader.</summary>
    private static void Press(SlicePrimitive primitive, Dent[] dents)
    {
        bool normals = primitive.Normals.Length == primitive.Positions.Length;
        for (int i = 0; i < primitive.Positions.Length; i++)
        {
            float depth = DentField.Evaluate(primitive.Positions[i], normals ? primitive.Normals[i] : default, dents, 1, in FxDeformation.Shared.Params, out var position, out var normal);
            if (!(depth > 0)) continue;
            primitive.Positions[i] = position;
            if (normals) primitive.Normals[i] = normal;
        }
    }

    internal static List<(MeshReference? Mesh, PbrMaterialReference? Material, bool Glass)> Models(Part part) => EnumerateModels(part).ToList();

    internal static IEnumerable<(MeshReference? Mesh, PbrMaterialReference? Material, bool Glass)> EnumerateModels(Part part)
    {
        for (int i = 0; i < part.Modules.Get<PartModelModule>().Length; i++)
        {
            var model = part.Modules.Get<PartModelModule>()[i];
            if (NativeInteriorShell.ExcludedFromCapture(model.PartModel.Template)) continue;
            yield return (model.PartModel.Template.Mesh?.Value, model.PartModel.Template.Material?.Value, false);
        }
        for (int i = 0; i < part.Modules.Get<PartModelDynamicModule>().Length; i++)
        { var model = part.Modules.Get<PartModelDynamicModule>()[i]; yield return (model.PartModelDynamic.Template.Mesh?.Value, model.PartModelDynamic.Template.Material?.Value, false); }
        for (int i = 0; i < part.Modules.Get<PartModelGlassModule>().Length; i++)
        { var model = part.Modules.Get<PartModelGlassModule>()[i]; yield return (model.PartModelGlass.Template.Mesh?.Value, model.PartModelGlass.Template.Material?.Value, true); }
    }

    public void Dispose() => _steps.Dispose();
}
