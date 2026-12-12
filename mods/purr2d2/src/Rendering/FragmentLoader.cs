using System.Runtime.InteropServices;
using System.Xml.Linq;
using Brutal.GltfApi;
using KSA;
using Purr2D2.Core;

namespace Purr2D2.Rendering;

/// <summary>
/// Turns a piece's files into detached meshes and templates and back. CPU only: no registry, renderer, shared mesh
/// buffer or world, so several threads may load pieces at once.
/// </summary>
internal static class FragmentLoader
{
    internal sealed record SavedFragment(string Id, MeshReference[] Meshes, AssetBundle Bundle, CpuMeshUpload[] Uploads,
        (int Mesh, CpuMeshUpload Upload)[] Colliders);

    /// <summary>The game's own atlas loading, for one mesh of the file.</summary>
    internal static MeshReference LoadMesh(GltfLoader gltf, int index, string id, KSA.Mod mod)
    {
        var mesh = new MeshReference { Id = id, Simple = false, Interleaved = true };
        mesh.OnDataLoad(mod); // Only sets the mesh's own identity and mod.
        mesh.Load(gltf, index, createDeviceMesh: false); // Never invokes Bind/Shared.Build.
        // Fragments are often hit again as soon as they appear.
        Purr2D2.Slicing.Detection.TriangleTree.Prepare(mesh.PositionsCompare);
        return mesh;
    }

    /// <summary>A piece read back from disk, of this or an earlier version. Throws when anything in it does not fit.</summary>
    internal static SavedFragment LoadSaved(string id, byte[] xml, byte[] glb, KSA.Mod mod)
    {
        var document = Parse(xml);
        string[] rendered = MeshNames(document, "PartModel", "PartModelGlass");
        var bundle = FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), xml, id, RenderedCount(document));
        using var gltf = MemoryGltf.Open(glb);
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < gltf.GltfJson.Meshes.Length; i++) indices[gltf.GltfJson.Meshes[i].Name ?? ""] = i;
        // Upload order: what is drawn comes first.
        var names = rendered.Concat(MeshNames(document, "MeshView", "ConvexHull")).Distinct(StringComparer.Ordinal).ToArray();
        var meshes = names.Select(name => indices.TryGetValue(name, out int index) ? LoadMesh(gltf, index, name, mod)
            : throw new InvalidDataException($"Mesh '{name}' is missing.")).ToArray();
        var uploads = meshes.Take(rendered.Length).Select(Interleave).ToArray();
        FragmentTopology.Remember(document);
        return new(id, meshes, bundle, uploads, ColliderUploads(bundle, meshes, rendered.Length));
    }

    /// <summary>Furce debris: only a description that reuses the meshes of the parts it came from.</summary>
    internal static AssetBundle LoadSavedDebris(string id, byte[] xml) =>
        FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), xml, id, RenderedCount(Parse(xml)));

    /// <summary>The first mesh or material the piece needs that the game does not have, for example from a removed mod.</summary>
    internal static string? MissingReference(AssetBundle bundle, IReadOnlyCollection<string> own)
    {
        foreach (var component in bundle.Assets.OfType<PartTemplate>().SelectMany(part => part.Components))
        {
            var (mesh, material) = component switch
            {
                PartModelModule.Template model => (model.Mesh?.Ref, model.Material?.Ref),
                PartModelGlassModule.Template glass => (glass.Mesh?.Ref, glass.Material?.Ref),
                MeshViewModule.Template picker => (picker.MeshView?.Ref, null),
                _ => (null, null),
            };
            if (mesh != null && !own.Contains(mesh) && !FragmentAssetRegistration.TryGetAsset<MeshReference>(mesh, out _)) return mesh;
            if (material != null && !FragmentAssetRegistration.TryGetAsset<PbrMaterialReference>(material, out _)) return material;
        }
        return null;
    }

    /// <summary>The mesh file of a piece, made again from the meshes the game holds. Meshes do not change once registered.</summary>
    internal static byte[] Export(IReadOnlyList<MeshReference> meshes) => FragmentGlbWriter.Write(meshes.Select(mesh =>
    {
        var upload = Interleave(mesh);
        return new FragmentGlbWriter.Mesh(mesh.Id,
            MemoryMarshal.Cast<byte, float>(upload.Bytes.AsSpan(0, upload.VertexBytes)).ToArray(),
            MemoryMarshal.Cast<byte, int>(upload.Bytes.AsSpan(upload.VertexBytes)).ToArray());
    }).ToArray());

    /// <summary>What <see cref="Export"/> needs, drawn meshes first. Empty for Furce debris.</summary>
    internal static string[] ExportedMeshes(byte[] xml)
    {
        var document = Parse(xml);
        return document.Root?.Element("MeshAtlas") == null ? []
            : MeshNames(document, "PartModel", "PartModelGlass").Concat(MeshNames(document, "MeshView", "ConvexHull"))
                .Distinct(StringComparer.Ordinal).ToArray();
    }

    private static XDocument Parse(byte[] xml)
    {
        using var input = new MemoryStream(xml, writable: false);
        return XDocument.Load(input);
    }

    private static int RenderedCount(XDocument document) =>
        document.Descendants().Count(e => e.Name == "PartModel" || e.Name == "PartModelGlass");

    // In the order of the file, which is the order the cut stored the meshes in.
    private static string[] MeshNames(XDocument document, params string[] owners) => document.Descendants()
        .Where(element => owners.Contains(element.Name.LocalName)).Elements("Mesh")
        .Select(mesh => (string?)mesh.Attribute("Id") ?? (string?)mesh.Attribute("Ref") ?? "")
        .Distinct(StringComparer.Ordinal).ToArray();

    // KSA 6005+: ColliderModule.Template.OnDataLoad calls MeshReference.AddToInterleavedBuffers
    // for every mesh collider. Its native DeviceMeshInterleaved constructor would advance the
    // fixed shared-buffer high-water counters after Shared.Build (refusing all later growth) and
    // is never uploaded, while AeroVoxelizer reads collider meshes from the shared buffers every
    // frame. Collider meshes therefore get arena-backed, uploaded device meshes before template
    // initialization, which makes the native call a no-op.
    internal static (int Mesh, CpuMeshUpload Upload)[] ColliderUploads(AssetBundle bundle, MeshReference[] meshes, int renderMeshes)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in bundle.Assets.OfType<PartTemplate>())
            foreach (var colliders in part.Components.OfType<ColliderModule.Template>())
                foreach (var collider in colliders.Colliders.OfType<MeshColliderTemplate>())
                    if (!string.IsNullOrEmpty(collider.Mesh?.Ref)) ids.Add(collider.Mesh.Ref);
        var result = new List<(int, CpuMeshUpload)>();
        for (int m = 0; m < meshes.Length; m++)
        {
            if (!ids.Remove(meshes[m].Id)) continue;
            if (m < renderMeshes) throw new InvalidDataException("A generated collider mesh is also a render surface.");
            result.Add((m, Interleave(meshes[m])));
        }
        if (ids.Count != 0) throw new InvalidDataException("A generated mesh collider names a mesh outside its fragment.");
        return result.ToArray();
    }

    // The exact byte layout DeviceMeshInterleaved.Bind writes for position/normal/UV0 + u32 indices.
    internal static CpuMeshUpload Interleave(MeshReference mesh)
    {
        var host = mesh.HostMesh;
        var positions = host.GetVertexSpan<Brutal.Numerics.float3>(RenderCore.MeshAttribute.Position);
        var normals = host.GetVertexSpan<Brutal.Numerics.float3>(RenderCore.MeshAttribute.Normal);
        var uvs = host.GetVertexSpan<Brutal.Numerics.float2>(RenderCore.MeshAttribute.Uv0);
        var indices = host.IndexBuffer;
        if (positions.Length == 0 || normals.Length != positions.Length || uvs.Length != positions.Length
            || indices == null || indices.IsEmpty || indices.Stride != 4)
            throw new InvalidDataException("Generated mesh does not meet the native position/normal/UV/u32 contract.");
        int vertexBytes = checked(positions.Length * 32), indexBytes = checked(indices.Count * 4);
        var bytes = new byte[vertexBytes + indexBytes];
        for (int v = 0; v < positions.Length; v++)
        {
            var target = bytes.AsSpan(v * 32, 32);
            MemoryMarshal.Write(target, in positions[v]);
            MemoryMarshal.Write(target[12..], in normals[v]);
            MemoryMarshal.Write(target[24..], in uvs[v]);
        }
        indices.AsSpan<byte>().CopyTo(bytes.AsSpan(vertexBytes));
        // The game does not check indices; one past the end would read other meshes or crash the driver.
        foreach (int index in MemoryMarshal.Cast<byte, int>(bytes.AsSpan(vertexBytes)))
            if ((uint)index >= (uint)positions.Length) throw new InvalidDataException("Generated mesh has an index outside its vertices.");
        return new(mesh.Id, vertexBytes, indexBytes, bytes);
    }
}
