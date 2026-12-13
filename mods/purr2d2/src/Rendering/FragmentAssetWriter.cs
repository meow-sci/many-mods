using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Brutal.Numerics;
using Purr2D2.Cutting;
using Purr2D2.Slicing;

namespace Purr2D2.Rendering;

internal sealed record CpuMeshUpload(string Name, int VertexBytes, int IndexBytes, byte[] Bytes);
internal readonly record struct SliceSpark(double3 Point, double3 Normal);
internal sealed record CpuFragmentAsset(string Id, GlbParts Mesh, byte[] Xml, CpuMeshUpload[] Uploads,
    string[] MeshNames, PrincipalFragment Frame, double3 Extents, float MassKg, bool PositiveSide, SliceSpark[] Sparks)
{
    /// <summary>The whole file, made anew on each call.</summary>
    internal byte[] Glb => Mesh.ToFile();
}

/// <summary>Pure worker-side export. No game objects, native registry, renderer or shared shape pool.</summary>
internal static class FragmentAssetWriter
{
    internal const string Prefix = "Purr2D2_Fragment_", CapMaterial = "Purr2D2_CutSurface", WoodCapMaterial = "Purr2D2_WoodCutSurface";
    // Identities are hashes of what is exported. Change this when the same bytes come to mean something else, and raise
    // SaveData.Version when pieces that are already saved no longer fit.
    private const string Version = "Purr2D2|indexed-surfaces-v9|";
    private static readonly SliceMaterialData CutSurface = new(CapMaterial, false);
    private static readonly SliceMaterialData WoodCutSurface = new(WoodCapMaterial, false);
    internal static bool IsCapMaterial(string? id) => id is CapMaterial or WoodCapMaterial;
    /// <summary>The triangles of one durable material, as the game renders them.</summary>
    private sealed class Surface(SliceMaterialData material)
    {
        internal readonly SliceMaterialData Material = material;
        internal bool Cap => IsCapMaterial(Material.Id);
        internal bool Foliage => Material.Foliage;
        internal int Faces, IndexCount, VertexCount;
        internal int[] Indices = [];
        internal float[] Vertices = [];
        /// <summary>Indices that are geometry. The renderer's reversed copies of leaf cards follow them.</summary>
        internal int Canonical;

        internal int Add(float3 position, float3 normal, float2 uv)
        {
            int at = VertexCount * FragmentGlbWriter.VertexFloats;
            if (at + FragmentGlbWriter.VertexFloats > Vertices.Length) Grow(at);
            var v = Vertices.AsSpan(at, FragmentGlbWriter.VertexFloats);
            v[7] = uv.Y; v[0] = position.X; v[1] = position.Y; v[2] = position.Z; v[3] = normal.X; v[4] = normal.Y; v[5] = normal.Z; v[6] = uv.X;
            return VertexCount++;
        }
        // Borrowed: everything that is kept is copied out of it, in the size it has in the end.
        private void Grow(int used)
        {
            var larger = ArrayPool<float>.Shared.Rent(Math.Max(Vertices.Length * 2, 64 * FragmentGlbWriter.VertexFloats));
            Vertices.AsSpan(0, used).CopyTo(larger);
            Return(); Vertices = larger;
        }
        internal void Return()
        {
            if (Vertices.Length > 0) ArrayPool<float>.Shared.Return(Vertices);
            Vertices = [];
        }
        internal ReadOnlyMemory<float> Used => Vertices.AsMemory(0, VertexCount * FragmentGlbWriter.VertexFloats);

        internal void AddBackfaces()
        {
            Canonical = IndexCount;
            if (!Foliage || !Material.DoubleSided) return;
            int front = VertexCount, shift = 0;
            if (!Material.KeepBackfaceNormals)
            {
                shift = front;
                for (int i = 0; i < front; i++)
                {
                    var v = Vertices.AsSpan(i * FragmentGlbWriter.VertexFloats, FragmentGlbWriter.VertexFloats);
                    Add(new(v[0], v[1], v[2]), new(-v[3], -v[4], -v[5]), new(v[6], v[7]));
                }
            }
            Array.Resize(ref Indices, IndexCount * 2);
            for (int i = 0; i < Canonical; i += 3)
            {
                Indices[IndexCount++] = Indices[i] + shift; Indices[IndexCount++] = Indices[i + 2] + shift; Indices[IndexCount++] = Indices[i + 1] + shift;
            }
        }
    }

    private static SliceMaterialData ResolveMaterial(int index, IReadOnlyDictionary<int, SliceMaterialData> materials, SliceCutKind cutKind)
    {
        if (index == SliceSection.CapMaterial) return cutKind == SliceCutKind.Wood ? WoodCutSurface : CutSurface;
        if (!materials.TryGetValue(index, out var material) || string.IsNullOrEmpty(material.Id))
            throw new InvalidDataException("A source surface has no durable material ID.");
        return material;
    }

    /// <summary>One surface per durable material, with its own compact vertices around the fragment's centre of mass.</summary>
    private static Surface[] BuildSurfaces(FragmentSource source, in PrincipalFragment frame, IReadOnlyDictionary<int, SliceMaterialData> materials,
        CancellationToken cancel)
    {
        var chunks = source.Foliage == null ? source.Solids : [.. source.Solids, source.Foliage];
        var byMaterial = new Dictionary<SliceMaterialData, Surface>(); var byIndex = new Dictionary<int, Surface>();
        foreach (var chunk in chunks)
        {
            Surface? surface = null; int material = 0;
            foreach (int index in chunk.Materials)
            {
                if (surface == null || index != material)
                {
                    material = index;
                    if (!byIndex.TryGetValue(index, out surface))
                    {
                        var resolved = ResolveMaterial(index, materials, source.CutKind);
                        if (!byMaterial.TryGetValue(resolved, out surface)) byMaterial.Add(resolved, surface = new(resolved));
                        byIndex.Add(index, surface);
                    }
                }
                surface.Faces++;
            }
        }
        foreach (var surface in byMaterial.Values) surface.Indices = new int[surface.Faces * 3];
        var m = frame.SourceToFragment; var center = frame.Centroid;
        foreach (var chunk in chunks)
        {
            cancel.ThrowIfCancellationRequested();
            int length = chunk.PointOf.Length;
            var copies = ArrayPool<int>.Shared.Rent(length); var owners = ArrayPool<Surface?>.Shared.Rent(length);
            Array.Clear(owners, 0, length);
            Surface surface = null!; int material = int.MinValue;
            for (int f = 0; f < chunk.Materials.Length; f++)
            {
                if (chunk.Materials[f] != material) surface = byIndex[material = chunk.Materials[f]];
                for (int k = 0; k < 3; k++)
                {
                    int vertex = chunk.Corners[f * 3 + k];
                    if (owners[vertex] != surface)
                    {
                        owners[vertex] = surface;
                        var p = chunk.Points[chunk.PointOf[vertex]] - center; var a = chunk.Attributes[vertex]; var n = a.Normal;
                        copies[vertex] = surface.Add(new((float)(p.X * m.M11 + p.Y * m.M21 + p.Z * m.M31),
                                (float)(p.X * m.M12 + p.Y * m.M22 + p.Z * m.M32), (float)(p.X * m.M13 + p.Y * m.M23 + p.Z * m.M33)),
                            new((float)(n.X * m.M11 + n.Y * m.M21 + n.Z * m.M31), (float)(n.X * m.M12 + n.Y * m.M22 + n.Z * m.M32),
                                (float)(n.X * m.M13 + n.Y * m.M23 + n.Z * m.M33)), a.Uv);
                    }
                    surface.Indices[surface.IndexCount++] = copies[vertex];
                }
            }
            ArrayPool<int>.Shared.Return(copies); ArrayPool<Surface?>.Shared.Return(owners, clearArray: true);
        }
        foreach (var surface in byMaterial.Values) surface.AddBackfaces();
        return byMaterial.Values.OrderBy(s => s.Material.Id, StringComparer.Ordinal).ThenBy(s => s.Material.Glass).ToArray();
    }

    internal static CpuFragmentAsset Build(FragmentSource source, IReadOnlyDictionary<int, SliceMaterialData> materials, CancellationToken cancel)
    {
        var frame = SlicePrincipalFrame.Create(source.Mass); var inertia = frame.PrincipalSpecificInertia;
        var surfaces = BuildSurfaces(source, frame, materials, cancel);
        var hull = SliceColliderGeometry.Build(surfaces.Where(s => !s.Foliage).Select(s => s.Used).ToArray(), FragmentGlbWriter.VertexFloats, cancel);
        var low = new float3(float.MaxValue, float.MaxValue, float.MaxValue); var high = new float3(float.MinValue, float.MinValue, float.MinValue);
        foreach (var surface in surfaces)
            for (var v = surface.Used.Span; v.Length > 0; v = v[FragmentGlbWriter.VertexFloats..])
            {
                low = new(Math.Min(low.X, v[0]), Math.Min(low.Y, v[1]), Math.Min(low.Z, v[2]));
                high = new(Math.Max(high.X, v[0]), Math.Max(high.Y, v[1]), Math.Max(high.Z, v[2]));
            }
        var extents = new double3(Math.Max(1e-4, high.X - low.X), Math.Max(1e-4, high.Y - low.Y), Math.Max(1e-4, high.Z - low.Z));

        // The bytes that go to the GPU are also the ones in the file and in the identity.
        var bytes = new byte[surfaces.Length][]; int pickerLength = 0;
        string id;
        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            Text(Version + source.CutKind);
            for (int i = 0; i < surfaces.Length; i++)
            {
                cancel.ThrowIfCancellationRequested();
                var surface = surfaces[i]; var material = surface.Material;
                var vertices = MemoryMarshal.AsBytes(surface.Used.Span); var indices = MemoryMarshal.AsBytes(surface.Indices.AsSpan(0, surface.IndexCount));
                bytes[i] = new byte[vertices.Length + indices.Length];
                vertices.CopyTo(bytes[i]); indices.CopyTo(bytes[i].AsSpan(vertices.Length));
                Text(material.Id);
                Text(string.Create(CultureInfo.InvariantCulture, $"{material.Glass} {material.ClutterColor} {material.ClutterLuminosity} {material.Foliage} {material.DoubleSided} {material.KeepBackfaceNormals} {surface.VertexCount} {surface.IndexCount} {surface.Canonical}"));
                hash.AppendData(bytes[i]); pickerLength += surface.Canonical;
            }
            hash.AppendData(MemoryMarshal.AsBytes(hull.Points.AsSpan())); hash.AppendData(MemoryMarshal.AsBytes(hull.Triangles.AsSpan()));
            Text(string.Create(CultureInfo.InvariantCulture, $"{source.MassKg:R} {inertia.X:R} {inertia.Y:R} {inertia.Z:R}"));
            id = Prefix + Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();

            void Text(string value) { hash.AppendData(BitConverter.GetBytes(value.Length)); hash.AppendData(Encoding.UTF8.GetBytes(value)); }
        }
        // _s indexes render surfaces. Saved fragments, cut faces and clutter colours are recognised by these names.
        var names = surfaces.Select((s, i) => $"{id}_s{i}"
            + (s.Cap ? "_cap" : (s.Foliage ? "_fol" : "")
                + ClutterSurfaceTint.MeshSuffix(s.Material.ClutterColor, s.Material.ClutterLuminosity) + "_m" + i)).ToList();
        var uploads = new CpuMeshUpload[surfaces.Length]; var picker = new int[pickerLength]; int next = 0, first = 0;
        for (int i = 0; i < surfaces.Length; i++)
        {
            var surface = surfaces[i]; int vertexBytes = surface.VertexCount * FragmentGlbWriter.VertexBytes;
            uploads[i] = new(names[i], vertexBytes, bytes[i].Length - vertexBytes, bytes[i]);
            for (int k = 0; k < surface.Canonical; k++) picker[next++] = surface.Indices[k] + first;
            first += surface.VertexCount;
        }
        names.Add(id + "_hull"); names.Add(id + "_collision");
        var collision = new float[hull.Points.Length * FragmentGlbWriter.VertexFloats];
        for (int i = 0; i < hull.Points.Length; i++)
        {
            var p = hull.Points[i]; float length = p.Length(); var n = length > 0 ? p / length : System.Numerics.Vector3.UnitZ;
            new ReadOnlySpan<float>([p.X, p.Y, p.Z, n.X, n.Y, n.Z, 0, 0]).CopyTo(collision.AsSpan(i * FragmentGlbWriter.VertexFloats));
        }
        cancel.ThrowIfCancellationRequested();
        var glb = FragmentGlbWriter.Write(uploads, names[^2], picker, new(names[^1], collision, hull.Triangles));
        var xml = AssetXml(id, names, surfaces, source.MassKg, inertia, source.CutKind);
        var result = new CpuFragmentAsset(id, glb, Encoding.UTF8.GetBytes(xml.ToString()), uploads, names.ToArray(), frame, extents, source.MassKg,
            source.PositiveSide, Sparks(surfaces));
        // A cut that is cancelled or fails leaves its arrays to the garbage collector.
        foreach (var surface in surfaces) surface.Return();
        return result;
    }

    private static SliceSpark[] Sparks(Surface[] surfaces)
    {
        const int Maximum = 24;
        var sparks = new List<SliceSpark>(); int faces = surfaces.Where(s => s.Cap).Sum(s => s.Faces), stride = Math.Max(1, (faces + Maximum - 1) / Maximum);
        foreach (var surface in surfaces)
        {
            if (!surface.Cap) continue;
            for (int f = 0; f < surface.Faces; f += stride)
            {
                var point = Read(f * 3, 0) + Read(f * 3 + 1, 0) + Read(f * 3 + 2, 0);
                sparks.Add(new(point / 3, Read(f * 3, 3)));
            }
            double3 Read(int index, int offset)
            {
                var v = surface.Vertices.AsSpan(surface.Indices[index] * FragmentGlbWriter.VertexFloats + offset, 3);
                return new(v[0], v[1], v[2]);
            }
        }
        return sparks.ToArray();
    }

    private static XDocument AssetXml(string id, IReadOnlyList<string> names,
        IReadOnlyList<Surface> surfaces, float mass, double3 inertia, SliceCutKind cutKind)
    {
        string subpartId = id + "_visual";
        // Native part raycasts visit visual subparts. The single identity child
        // owns the complete picker, including every disconnected closed solid.
        var components = new XElement("Components", new XElement("MeshView", new XAttribute("Key", id + "_pick"),
            new XElement("Mesh", new XAttribute("Ref", id + "_hull"))));
        for (int i = 0; i < surfaces.Count; i++)
        {
            var name = names[i];
            var material = surfaces[i].Material;
            var model = new XElement(material.Glass ? "PartModelGlass" : "PartModel", new XAttribute("Key", name + "_model"),
                new XElement("Mesh", new XAttribute("Ref", name)),
                new XElement("Material", new XAttribute("Ref", material.Id)),
                // Native part shadows are vertex-only and cannot alpha-test leaf
                // cards. Keep wood/cap shadows without casting opaque rectangles.
                new XElement("ShadowCaster", !surfaces[i].Foliage));
            // Native RT part geometry is ForceOpaque and ignores ShadowCaster.
            // Cards stay in the ordinary alpha-tested raster path in RT views too.
            if (surfaces[i].Foliage) model.Add(new XElement("RayTracing", "Disabled"));
            components.Add(model);
        }
        var subpart = new XElement("SubPart", new XAttribute("Id", subpartId), components);
        var part = new XElement("Part", new XAttribute("Id", id), new XAttribute("DisplayName", "Sliced fragment"),
            new XElement("Components", new XElement("Collider", new XAttribute("Key", id + "_collider"),
                new XElement("Colliders", new XElement("ConvexHull", new XAttribute("Key", id + "_hullCollider"),
                    new XElement("Mesh", new XAttribute("Ref", id + "_collision")))))),
            new XElement("SubParts", new XElement("SubPart", new XAttribute("Ref", subpartId), new XAttribute("Key", subpartId))),
            new XElement("InertMasses", new XElement("CustomMass", new XElement("Mass", new XAttribute("Kg", F(mass))),
                new XElement("MassSpecificInertia", new XAttribute("Ixx", F(inertia.X)),
                    new XAttribute("Iyy", F(inertia.Y)), new XAttribute("Izz", F(inertia.Z))))));
        // Everything solid is one closed surface to a later cut. Leaf cards have to be told apart from it.
        var topology = new FragmentTopology(1,
            surfaces.Select((s, i) => (Name: names[i], Surface: s)).Where(s => !s.Surface.Foliage)
                .ToDictionary(s => s.Name, s => new FragmentSolidRun[] { new(0, s.Surface.Faces) }, StringComparer.Ordinal),
            surfaces.Select((s, i) => (Name: names[i], Surface: s)).Where(s => s.Surface.Foliage)
                .ToDictionary(s => s.Name, s => new FragmentFoliageRun(s.Surface.Faces,
                    s.Surface.Material.DoubleSided, s.Surface.Material.KeepBackfaceNormals), StringComparer.Ordinal), cutKind);
        return new XDocument(new XElement("Assets", subpart, part, topology.ToXml()));
    }

    private static string F(double number) => number.ToString("R", CultureInfo.InvariantCulture);
}
