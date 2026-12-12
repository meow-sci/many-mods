using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Brutal.Numerics;
using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Slicing;

namespace Purr2D2.Rendering;

internal sealed record CpuMeshUpload(string Name, int VertexBytes, int IndexBytes, byte[] Bytes);
internal readonly record struct SliceSpark(double3 Point, double3 Normal);
internal sealed record CpuFragmentAsset(string Id, byte[] Glb, byte[] Xml, CpuMeshUpload[] Uploads,
    string[] MeshNames, PrincipalFragment Frame, double3 Extents, float MassKg, bool PositiveSide, SliceSpark[] Sparks);

/// <summary>Pure worker-side export. No game objects, native registry, renderer or shared shape pool.</summary>
internal static class FragmentAssetWriter
{
    internal const string Prefix = "Purr2D2_Fragment_", CapMaterial = "Purr2D2_CutSurface", WoodCapMaterial = "Purr2D2_WoodCutSurface";
    private static readonly SliceMaterialData CutSurface = new(CapMaterial, false);
    private static readonly SliceMaterialData WoodCutSurface = new(WoodCapMaterial, false);
    internal static bool IsCapMaterial(string? id) => id is CapMaterial or WoodCapMaterial;
    // Solid provenance is the owning closed solid of each face, or -1 for foliage.
    private sealed class SurfaceBuilder(SliceMaterialData material)
    {
        internal readonly SliceMaterialData Material = material;
        internal int Count, Next;
        internal SliceFace[] Faces = [];
        internal readonly List<FragmentSolidRun> Runs = new();
        internal void Add(in SliceFace face, int solid)
        {
            Faces[Next++] = face;
            if (Runs.Count > 0 && Runs[^1].Solid == solid) Runs[^1] = Runs[^1] with { Triangles = Runs[^1].Triangles + 1 };
            else Runs.Add(new(solid, 1));
        }
    }
    private readonly record struct SurfaceGroup(SliceMaterialData Material, SliceFace[] Faces, FragmentSolidRun[] SolidRuns)
    {
        internal bool Cap => IsCapMaterial(Material.Id);
        internal bool Foliage => Material.Foliage;
        internal SliceFace[] RenderFaces => !Foliage || !Material.DoubleSided ? Faces
            : Faces.Concat(Faces.Select(Backface)).ToArray();
        private SliceFace Backface(SliceFace face) => new(Back(face.A), Back(face.C), Back(face.B), face.Material);
        private SliceVertex Back(SliceVertex vertex) => Material.KeepBackfaceNormals ? vertex
            : vertex with { Normal = vertex.Normal * -1 };
    }

    internal static int CountRenderSurfaces(IEnumerable<SliceFace[]> solids, IReadOnlyDictionary<int, SliceMaterialData> materials,
        IEnumerable<SliceFace>? foliage = null, SliceCutKind cutKind = SliceCutKind.Metal)
    {
        var indices = new HashSet<int>(); int last = int.MinValue;
        foreach (var solid in solids)
            foreach (ref readonly var face in solid.AsSpan())
                if (face.Material != last) { last = face.Material; indices.Add(last); }
        foreach (var face in foliage ?? []) indices.Add(face.Material);
        return indices.Select(i => ResolveMaterial(i, materials, cutKind)).Distinct().Count();
    }

    /// <summary>Durable identity merges material aliases; faces keep their order within each surface.</summary>
    private static SurfaceGroup[] GroupSurfaces(CpuFragment fragment, IReadOnlyDictionary<int, SliceMaterialData> materials, out bool mixedProvenance)
    {
        var builders = new Dictionary<SliceMaterialData, SurfaceBuilder>(); var byIndex = new Dictionary<int, SurfaceBuilder>();
        mixedProvenance = false;
        foreach (var solid in fragment.Solids) Count(solid, foliage: false, ref mixedProvenance);
        Count(fragment.Foliage, foliage: true, ref mixedProvenance);
        foreach (var builder in builders.Values) builder.Faces = new SliceFace[builder.Count];
        for (int i = 0; i < fragment.Solids.Length; i++) Fill(fragment.Solids[i], i);
        Fill(fragment.Foliage, -1);
        return builders.Values.OrderBy(b => b.Material.Id, StringComparer.Ordinal).ThenBy(b => b.Material.Glass)
            .Select(b => new SurfaceGroup(b.Material, b.Faces, b.Material.Foliage ? [] : b.Runs.ToArray())).ToArray();

        void Count(SliceFace[] faces, bool foliage, ref bool mixed)
        {
            SurfaceBuilder? builder = null; int material = 0;
            foreach (ref readonly var face in faces.AsSpan())
            {
                if (builder == null || face.Material != material)
                {
                    material = face.Material;
                    if (!byIndex.TryGetValue(material, out builder))
                    {
                        var resolved = ResolveMaterial(material, materials, fragment.CutKind);
                        if (!builders.TryGetValue(resolved, out builder)) builders.Add(resolved, builder = new(resolved));
                        byIndex.Add(material, builder);
                    }
                    mixed |= builder.Material.Foliage != foliage;
                }
                builder.Count++;
            }
        }
        void Fill(SliceFace[] faces, int solid)
        {
            SurfaceBuilder? builder = null; int material = 0;
            foreach (ref readonly var face in faces.AsSpan())
            {
                if (builder == null || face.Material != material) { material = face.Material; builder = byIndex[material]; }
                builder.Add(in face, solid);
            }
        }
    }

    private static SliceMaterialData ResolveMaterial(int index, IReadOnlyDictionary<int, SliceMaterialData> materials,
        SliceCutKind cutKind = SliceCutKind.Metal)
    {
        if (index == -1) return cutKind == SliceCutKind.Wood ? WoodCutSurface : CutSurface;
        if (!materials.TryGetValue(index, out var material) || string.IsNullOrEmpty(material.Id))
            throw new InvalidDataException("A source surface has no durable material ID.");
        return material;
    }

    internal static CpuFragmentAsset Build(CpuFragment fragment, IReadOnlyDictionary<int, SliceMaterialData> materials, CancellationToken cancel,
        SliceGeometryBudget? geometry = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        if (fragment.CutKind is not (SliceCutKind.Metal or SliceCutKind.Wood))
            throw new InvalidDataException("Fragment cut-surface kind is unsupported.");
        long triangles = fragment.Solids.Sum(s => (long)s.Length) + fragment.Foliage.Length;
        if (!geometry.AllowsFragment(fragment.Solids.Length, triangles))
            throw new InvalidDataException($"Fragment exceeds the export geometry budget ({geometry.FragmentUsage(fragment.Solids.Length, triangles)}). {SliceGeometryBudget.SettingsHint}");
        // Closed-solid boundaries belong to the geometry/recutting pipeline, not the
        // renderer. Concatenate faces without welding or changing their attributes.
        // Durable identity merges aliases while keeping opaque and glass passes apart.
        var surfaces = GroupSurfaces(fragment, materials, out bool mixedProvenance);
        if (mixedProvenance || surfaces.Any(s => s.Foliage && (s.Cap || s.Material.Glass)))
            throw new InvalidDataException("Fragment closed solids and visual foliage have mixed surface provenance.");
        if (surfaces.Length > SliceResourceLimits.MaximumRenderSurfaces)
            throw new InvalidDataException($"Fragment surface count exceeds the export budget ({surfaces.Length:N0} / {SliceResourceLimits.MaximumRenderSurfaces:N0}).");
        long renderedTriangles = surfaces.Sum(s => (long)s.Faces.Length * (s.Foliage && s.Material.DoubleSided ? 2 : 1));
        if (!geometry.AllowsFragment(fragment.Solids.Length, renderedTriangles))
            throw new InvalidDataException($"Fragment render geometry exceeds the export budget ({geometry.FragmentUsage(fragment.Solids.Length, renderedTriangles)}). {SliceGeometryBudget.SettingsHint}");
        cancel.ThrowIfCancellationRequested();
        // Closed faces, then foliage: the complete picking mesh.
        var picker = fragment.Faces ?? PlaneSlicer.Join(fragment.Foliage.Length == 0 ? fragment.Solids : [.. fragment.Solids, fragment.Foliage], triangles);
        var pickerPoints = fragment.Points ?? SlicePoints.FirstSeen(picker);
        var collider = fragment.Foliage.Length == 0 ? SliceColliderGeometry.Build(pickerPoints, cancel)
            : SliceColliderGeometry.Build(picker[..^fragment.Foliage.Length], cancel);
        // Every export below starts from the same eight native floats per vertex.
        var uploadBytes = new byte[surfaces.Length][];
        for (int i = 0; i < uploadBytes.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var faces = surfaces[i].RenderFaces; int vertexBytes = checked(faces.Length * 3 * 32);
            uploadBytes[i] = new byte[checked(vertexBytes + faces.Length * 3 * 4)];
            FragmentGlbWriter.Interleave(faces, MemoryMarshal.Cast<byte, float>(uploadBytes[i].AsSpan(0, vertexBytes)));
        }
        var pickerFloats = FragmentGlbWriter.Interleave(picker); var colliderFloats = FragmentGlbWriter.Interleave(collider);
        var inertia = fragment.Frame.PrincipalSpecificInertia;
        string id;
        using (var hash = new IdentityHash(cancel, fragment.Foliage.Length != 0, fragment.CutKind))
        {
            hash.Int32(surfaces.Length);
            for (int i = 0; i < surfaces.Length; i++)
            {
                var surface = surfaces[i];
                hash.Text(surface.Material.Id);
                hash.Int32(surface.Material.Glass ? 1 : 0);
                hash.Int32(unchecked((int)surface.Material.ClutterColor));
                hash.Int32(unchecked((int)surface.Material.ClutterLuminosity));
                if (fragment.Foliage.Length != 0)
                {
                    hash.Int32(surface.Foliage ? 1 : 0);
                    hash.Int32(surface.Material.DoubleSided ? 1 : 0);
                    hash.Int32(surface.Material.KeepBackfaceNormals ? 1 : 0);
                }
                // Render-only reversed faces follow the canonical ones, which alone are identity.
                hash.Geometry(surface.Faces, MemoryMarshal.Cast<byte, float>(uploadBytes[i].AsSpan(0, surface.Faces.Length * 3 * 32)));
                // Batched triangles can represent independent touching solids or
                // one shell. Persisted recutting provenance is part of identity.
                hash.Int32(surface.SolidRuns.Length);
                foreach (var run in surface.SolidRuns) { hash.Int32(run.Solid); hash.Int32(run.Triangles); }
            }
            // Picker order also determines its compact indices and first attributes
            // at shared positions. Include both exported non-render meshes.
            hash.Geometry(picker, pickerFloats);
            hash.Geometry(collider, colliderFloats);
            id = Prefix + hash.Complete(fragment.MassKg, inertia);
        }
        // _s now indexes render surfaces. Retain this marker and _cap suffix so old
        // saved fragments and every cap group share the existing heat-owner lookup.
        var names = surfaces.Select((s, i) => $"{id}_s{i}"
            + (s.Cap ? "_cap" : (s.Foliage ? "_fol" : "")
                + ClutterSurfaceTint.MeshSuffix(s.Material.ClutterColor, s.Material.ClutterLuminosity) + "_m" + i)).ToList();
        var uploads = new CpuMeshUpload[surfaces.Length]; var meshes = new List<FragmentGlbWriter.Mesh>(surfaces.Length + 2);
        for (int i = 0; i < uploads.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var bytes = uploadBytes[i]; int vertexBytes = bytes.Length / 36 * 32, indexBytes = bytes.Length - vertexBytes;
            var indices = FragmentGlbWriter.Sequence(indexBytes / 4);
            MemoryMarshal.AsBytes(indices.AsSpan()).CopyTo(bytes.AsSpan(vertexBytes));
            uploads[i] = new(names[i], vertexBytes, indexBytes, bytes);
            meshes.Add(new(names[i], new UploadFloats(bytes, vertexBytes / 4).Memory, indices));
        }
        // Full visual picking mesh, plus a compact collider with exactly the same enclosing hull.
        names.Add(id + "_hull"); names.Add(id + "_collision");
        meshes.Add(FragmentGlbWriter.Compact(names[^2], pickerFloats, pickerPoints));
        meshes.Add(FragmentGlbWriter.Compact(names[^1], colliderFloats, SlicePoints.FirstSeen(collider)));
        var sparks = new List<SliceSpark>();
        var caps = new List<int>();
        for (int i = 0; i < fragment.Piece.Faces.Length; i++) if (fragment.Piece.Faces[i].Material == -1) caps.Add(i);
        int stride = Math.Max(1, caps.Count / 24);
        for (int i = 0; i < caps.Count && sparks.Count < 24; i += stride)
        {
            var f = fragment.Piece.Faces[caps[i]]; var center = (f.A.Position + f.B.Position + f.C.Position) / 3;
            var point = double3.Transform(new(center.X, center.Y, center.Z), fragment.Frame.SourceToFragment);
            var normal = double3.TransformNormal(new(f.A.Normal.X, f.A.Normal.Y, f.A.Normal.Z), fragment.Frame.SourceToFragment);
            sparks.Add(new(point, normal));
        }
        var xml = AssetXml(id, "Generated/Slices/" + id + ".glb", names, surfaces, fragment.MassKg, inertia, fragment.CutKind);
        // Cancellation between expensive serialization stages bounds abandoned work.
        cancel.ThrowIfCancellationRequested();
        var glb = FragmentGlbWriter.Write(meshes, geometry);
        return new(id, glb, Encoding.UTF8.GetBytes(xml.ToString()), uploads, names.ToArray(),
            fragment.Frame, fragment.Extents, fragment.MassKg, fragment.Piece.PositiveSide, sparks.ToArray());
    }

    private static XDocument AssetXml(string id, string glbPath, IReadOnlyList<string> names,
        IReadOnlyList<SurfaceGroup> surfaces, float mass, double3 inertia, SliceCutKind cutKind)
    {
        var part = new XElement("Part", new XAttribute("Id", id), new XAttribute("DisplayName", "Sliced fragment"));
        string subpartId = id + "_visual";
        var subpart = new XElement("SubPart", new XAttribute("Id", subpartId),
            // Native part raycasts visit visual subparts. The single identity child
            // owns the complete picker, including every disconnected closed solid.
            new XElement("MeshView", new XAttribute("Id", id + "_pick"),
                new XElement("Mesh", new XAttribute("Id", id + "_hull"))));
        for (int i = 0; i < surfaces.Count; i++)
        {
            var name = names[i];
            var material = surfaces[i].Material;
            var model = new XElement(material.Glass ? "PartModelGlass" : "PartModel", new XAttribute("Id", name + "_model"),
                new XElement("Mesh", new XAttribute("Id", name)),
                new XElement("Material", new XAttribute("Id", material.Id)),
                // Native part shadows are vertex-only and cannot alpha-test leaf
                // cards. Keep wood/cap shadows without casting opaque rectangles.
                new XElement("ShadowCaster", !surfaces[i].Foliage));
            // Native RT part geometry is ForceOpaque and ignores ShadowCaster.
            // Cards stay in the ordinary alpha-tested raster path in RT views too.
            if (surfaces[i].Foliage) model.Add(new XElement("RayTracing", "Disabled"));
            subpart.Add(model);
        }
        part.Add(new XElement("SubPart", new XAttribute("InstanceOf", subpartId)));
        part.Add(new XElement("Collider", new XAttribute("Id", id + "_collider"),
            new XElement("ConvexHull", new XAttribute("Id", id + "_hullCollider"),
                new XElement("Mesh", new XAttribute("Id", id + "_collision")))));
        part.Add(new XElement("CustomMass", new XElement("Mass", new XAttribute("Kg", F(mass))),
            new XElement("MassSpecificInertia", new XAttribute("Ixx", F(inertia.X)),
                new XAttribute("Iyy", F(inertia.Y)), new XAttribute("Izz", F(inertia.Z)))));
        var topology = new FragmentTopology(surfaces.SelectMany(s => s.SolidRuns).Max(r => r.Solid) + 1,
            surfaces.Select((s, i) => (Name: names[i], s.SolidRuns, s.Foliage)).Where(s => !s.Foliage)
                .ToDictionary(s => s.Name, s => s.SolidRuns, StringComparer.Ordinal),
            surfaces.Select((s, i) => (Name: names[i], Surface: s)).Where(s => s.Surface.Foliage)
                .ToDictionary(s => s.Name, s => new FragmentFoliageRun(s.Surface.Faces.Length,
                    s.Surface.Material.DoubleSided, s.Surface.Material.KeepBackfaceNormals), StringComparer.Ordinal), cutKind);
        return new XDocument(new XElement("Assets", new XElement("MeshAtlas", new XAttribute("Id", id + "_atlas"),
            new XAttribute("Path", glbPath)), subpart, part, topology.ToXml()));
    }

    private static string F(double number) => number.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Views the vertex block of an upload as floats without copying it.</summary>
    private sealed class UploadFloats(byte[] bytes, int count) : MemoryManager<float>
    {
        public override Span<float> GetSpan() => MemoryMarshal.Cast<byte, float>(bytes.AsSpan())[..count];
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();
        public override void Unpin() { }
        protected override void Dispose(bool disposing) { }
    }

    /// <summary>Versioned, length-delimited little-endian content stream, without a discarded GLB.</summary>
    private sealed class IdentityHash : IDisposable
    {
        // A new identity never overwrites a v3 saved asset; startup still reads its
        // original XML/GLB and names. Bump this when durable export semantics change.
        private const string Version = "Purr2D2|merged-surfaces-pick-v5|durable-clutter-tint|canonical-le";
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly IncrementalHash _hash;
        private readonly byte[] _buffer = new byte[16 * 1024];
        private readonly CancellationToken _cancel;
        private int _used;

        internal IdentityHash(CancellationToken cancel, bool foliage = false, SliceCutKind cutKind = SliceCutKind.Metal)
        {
            _cancel = cancel;
            cancel.ThrowIfCancellationRequested();
            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Text(cutKind == SliceCutKind.Wood ? "Purr2D2|solid-wood-rings-v7|durable-cut-kind|canonical-le"
                : foliage ? "Purr2D2|wood-solids-foliage-v6|durable-clutter-tint|canonical-le" : Version);
        }

        internal void Int32(int value)
        {
            Ensure(sizeof(int));
            BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_used), value);
            _used += sizeof(int);
        }

        internal void Text(string value)
        {
            Int32(Utf8.GetByteCount(value));
            var encoder = Utf8.GetEncoder();
            ReadOnlySpan<char> remaining = value.AsSpan();
            bool complete;
            do
            {
                Ensure(4); // Space for a complete UTF-8 scalar, even at a chunk boundary.
                encoder.Convert(remaining, _buffer.AsSpan(_used), true, out int characters, out int bytes, out complete);
                _used += bytes;
                remaining = remaining[characters..];
            } while (!complete);
        }

        /// <summary>The faces' exported floats: position, normal and UV of each corner, little-endian.</summary>
        internal void Geometry(SliceFace[] faces, ReadOnlySpan<float> floats)
        {
            _cancel.ThrowIfCancellationRequested();
            Int32(faces.Length);
            foreach (float value in floats)
                if (!float.IsFinite(value)) throw new InvalidDataException("Fragment vertices contain non-finite float attributes.");
            // SliceMeshPrecision prepares positions at float32 before export. This
            // invariant makes exact CutPoint deduplication in the picker a function
            // of the same values hashed here, including its first-vertex ordering.
            foreach (ref readonly var face in faces.AsSpan())
                if (!Exact(face.A.Position) || !Exact(face.B.Position) || !Exact(face.C.Position))
                    throw new InvalidDataException("Fragment positions must be prepared at float32 precision.");
            Flush();
            _hash.AppendData(MemoryMarshal.AsBytes(floats));
            static bool Exact(CutPoint p) => p.X == (float)p.X && p.Y == (float)p.Y && p.Z == (float)p.Z;
        }

        private void Single(float value)
        {
            Ensure(sizeof(float));
            BinaryPrimitives.WriteSingleLittleEndian(_buffer.AsSpan(_used), value);
            _used += sizeof(float);
        }

        internal string Complete(float mass, double3 inertia)
        {
            if (!float.IsFinite(mass) || !double.IsFinite(inertia.X) || !double.IsFinite(inertia.Y) || !double.IsFinite(inertia.Z))
                throw new InvalidDataException("Fragment mass and inertia must be finite.");
            Single(mass);
            Double(inertia.X); Double(inertia.Y); Double(inertia.Z);
            Flush();
            return Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
        }

        private void Double(double value)
        {
            Ensure(sizeof(double));
            BinaryPrimitives.WriteDoubleLittleEndian(_buffer.AsSpan(_used), value);
            _used += sizeof(double);
        }

        private void Ensure(int bytes)
        {
            if (_buffer.Length - _used < bytes) Flush();
        }

        private void Flush()
        {
            _cancel.ThrowIfCancellationRequested();
            _hash.AppendData(_buffer.AsSpan(0, _used));
            _used = 0;
        }

        public void Dispose() => _hash.Dispose();
    }
}
