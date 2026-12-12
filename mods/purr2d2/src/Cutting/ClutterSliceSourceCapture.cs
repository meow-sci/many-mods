using System.Diagnostics;
using Brutal.Numerics;
using Purr2D2.Core;
using Purr2D2.Force;
using Purr2D2.Rendering;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Cutting;

/// <summary>Copies a tree's or rock's native buffers on the settled thread. Coordinates are scaled object metres.</summary>
internal sealed class ClutterSliceSourceCapture : IDisposable
{
    private const double FrameBudgetMs = 2;
    private readonly ClutterSliceDescription _source;
    private readonly SlicePlaneRequest _plane;
    private readonly IEnumerator<int> _steps;
    internal long EstimatedBytes { get; private set; }
    internal bool EstimateDone { get; private set; }
    internal long RetainedBytes => Input?.Bytes ?? 0;
    internal SliceInput? Input { get; private set; }
    internal bool Done { get; private set; }

    internal ClutterSliceSourceCapture(ClutterSliceDescription source, SlicePlaneRequest plane)
    { _source = source; _plane = plane; _steps = Copy().GetEnumerator(); }

    /// <summary>Open cards that only show leaves are cut, but are not wood.</summary>
    internal static bool IsFoliage(bool opacity, bool transmission, bool doubleSided) => opacity || transmission || doubleSided;

    /// <summary>Reads mesh sizes only.</summary>
    internal void AdvanceEstimate()
    {
        if (EstimateDone) return;
        long triangles = 0;
        foreach (var mesh in _source.Object.Lods[0].Meshes)
            foreach (var primitive in mesh.HostPrimitives ?? []) triangles += NativeMeshCopy.Triangles(primitive);
        EstimatedBytes = NativeMeshCopy.EstimatedBytes(triangles); EstimateDone = true;
    }

    internal void Advance()
    {
        if (Done) return;
        long started = Stopwatch.GetTimestamp();
        do { if (!_steps.MoveNext()) { Done = true; _steps.Dispose(); return; } }
        while (Stopwatch.GetElapsedTime(started).TotalMilliseconds < FrameBudgetMs);
    }

    private IEnumerable<int> Copy()
    {
        var lod = _source.Object.Lods[0];
        if (!ClutterTintShader.Ready) throw new InvalidDataException("Native surface tint shader is unavailable; preserving the ground object's appearance.");
        var parent = (KSA.Celestial)_source.Target.Parent;
        float luminosity = (float)Math.Pow(parent.BodyTemplate.ScatteringReference?.MeanDiffuseLuminosity ?? .5f, 2.2);
        uint luminosityBits = ClutterSurfaceTint.Luminosity(luminosity);
        var transform = double4x4.CreateScale(_source.Scale, _source.Scale, _source.Scale);
        var materials = new Dictionary<int, SliceMaterialData>(); var indices = new Dictionary<SliceMaterialData, int>();
        var groups = new List<SliceSource>(); var foliage = new List<SlicePrimitive>();
        foreach (var mesh in lod.Meshes)
        {
            if (!_source.Target.IsValid) throw new InvalidDataException("The ground object left native physics during capture.");
            var solid = new List<SlicePrimitive>(); int count = Math.Min(mesh.HostPrimitives?.Length ?? 0, mesh.PrimitiveMaterialIds.Length);
            for (int p = 0; p < count; p++)
            {
                var material = lod.ResolveMaterial(mesh.PrimitiveMaterialIds[p]);
                bool leaf = IsFoliage(material.OpacityMap != null, material.ThicknessMap != null, material.DoubleSided.Value);
                if (leaf && !ClutterTintShader.FoliageReady)
                    throw new InvalidDataException("The native foliage renderer is unavailable; preserving the ground object's appearance.");
                string name = material.IsReferenceable && !string.IsNullOrEmpty(material.Id) ? material.Id
                    : _source.Tree ? FragmentAssetWriter.WoodCapMaterial : FragmentAssetWriter.CapMaterial;
                var surface = new SliceMaterialData(name, false, _source.PackedColor, luminosityBits,
                    leaf, leaf && material.DoubleSided.Value, leaf && material.KeepBackfaceNormals.Value);
                if (!indices.TryGetValue(surface, out int index)) { indices.Add(surface, index = indices.Count); materials.Add(index, surface); }
                if (NativeMeshCopy.Copy(mesh.HostPrimitives![p], index) is { } copy) (leaf ? foliage : solid).Add(copy);
                yield return 0;
            }
            if (solid.Count > 0) groups.Add(new(solid.ToArray(), transform));
        }
        if (groups.Count == 0)
        {
            // A bush made of leaf cards only: they are all there is to cut.
            if (foliage.Count == 0) throw new InvalidDataException("The ground object has no surface that can be cut.");
            groups.Add(new(foliage.ToArray(), transform)); foliage.Clear();
            foreach (int index in materials.Keys.ToArray()) materials[index] = materials[index] with { Foliage = false, DoubleSided = false, KeepBackfaceNormals = false };
        }
        Input = new(groups.ToArray(), SlicePlaneStrategies.Select(_plane), materials, _source.MassKg)
        {
            SolidWood = _source.Tree,
            CutKind = _source.Tree ? SliceCutKind.Wood : SliceCutKind.Metal,
            Foliage = foliage.Count > 0 ? new(foliage.ToArray(), transform) : null
        };
    }

    public void Dispose() => _steps.Dispose();
}
