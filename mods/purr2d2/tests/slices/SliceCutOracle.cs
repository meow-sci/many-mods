using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Brutal.Numerics;
using Purr2D2.Cutting;
using Purr2D2.Rendering;
using Purr2D2.Slicing;

/// <summary>
/// What has to be true of every cut, whatever was cut. It looks only at the exported fragments, the way the game does,
/// so it needs no knowledge of how the slicer works.
/// </summary>
internal static class SliceCutOracle
{
    internal sealed record Piece(CpuFragmentAsset Asset, CutPoint[] Points, int[] Faces, double Volume, double CapArea);

    /// <summary>Cuts and checks. Throws when the cut is refused or breaks a rule.</summary>
    /// <param name="solid">Whether the shape has a volume that its mass can follow.</param>
    /// <param name="recut">The faces of earlier cuts share the material of the new one, but not its plane.</param>
    internal static (CpuSlice Slice, Piece[] Pieces) Cut(SliceInput input, bool recut = false, bool solid = true)
    {
        var slice = SliceGeometryWork.Calculate(input, default, _ => { });
        double length = input.Plane.Normal.Length; var normal = input.Plane.Normal / length;
        Require((slice.Plane.Normal - normal).Length < 1e-12, "the cut has another direction than was asked for");
        double moved = Math.Abs(slice.Plane.Offset - input.Plane.Offset / length);
        Require(Math.Abs(moved - slice.MovedMetres) < 1e-9, $"the plane moved {moved} m but reports {slice.MovedMetres} m");
        Require(slice.Fragments.Length == 2 && slice.Fragments[0].PositiveSide && !slice.Fragments[1].PositiveSide, "a cut makes one fragment on each side");
        double mass = slice.Fragments.Sum(f => (double)f.MassKg);
        Require(Math.Abs(mass - input.MassKg) <= Math.Max(.0005, input.MassKg * 1e-5), $"masses add up to {mass} instead of {input.MassKg}");
        var pieces = slice.Fragments.Select(f => Check(f, slice.Plane, recut)).ToArray();
        double volume = pieces.Sum(p => p.Volume);
        foreach (var piece in pieces)
            if (solid && volume > 0 && pieces.All(p => p.Volume > volume * .001) && piece.Asset.MassKg > input.MassKg * .001)
                Require(Math.Abs(piece.Asset.MassKg / input.MassKg - piece.Volume / volume) < .02 || Math.Min(pieces[0].Volume, pieces[1].Volume) < volume * .01,
                    $"a fragment with {piece.Volume / volume:P1} of the volume has {piece.Asset.MassKg / input.MassKg:P1} of the mass");
        return (slice, pieces);
    }

    internal static SliceInput Restore(CpuFragmentAsset asset, SlicePlane plane) => Restore(asset.Xml, asset.Glb, plane, asset.MassKg);

    /// <summary>A saved fragment as a later cut captures it from the game.</summary>
    internal static SliceInput Restore(byte[] savedXml, byte[] glb, SlicePlane plane, float massKg)
    {
        var xml = XDocument.Parse(Encoding.UTF8.GetString(savedXml)); var topology = FragmentTopology.Read(xml); var file = new GlbFile(glb);
        var materials = new Dictionary<int, SliceMaterialData>(); var solid = new List<SlicePrimitive>(); var foliage = new List<SlicePrimitive>();
        foreach (var model in xml.Root!.Elements("SubPart").Elements().Where(e => e.Name.LocalName is "PartModel" or "PartModelGlass"))
        {
            string mesh = (string)model.Element("Mesh")!.Attribute("Id")!; int index = materials.Count; FragmentFoliageRun run = default;
            bool leaf = topology != null && topology.TryFoliage(mesh, out run); ClutterSurfaceTint.TryRead(mesh, out uint color, out uint luminosity);
            materials.Add(index, new((string)model.Element("Material")!.Attribute("Id")!, model.Name == "PartModelGlass", color, luminosity, leaf, run.DoubleSided, run.KeepBackfaceNormals));
            var primitive = file.Read(mesh, _ => index).Single();
            // The other half of a two-sided leaf repeats the first.
            (leaf ? foliage : solid).Add(leaf ? primitive with { Indices = primitive.Indices[..(run.Triangles * 3)] } : primitive);
        }
        return new([new(solid.ToArray(), double4x4.Identity)], plane, materials, massKg)
        { CutKind = topology?.CutKind ?? SliceCutKind.Metal, Foliage = foliage.Count > 0 ? new(foliage.ToArray(), double4x4.Identity) : null };
    }

    internal static (float3[] Positions, float3[] Normals, float2[] Uvs, int[] Indices) Decode(CpuMeshUpload upload)
    {
        var floats = MemoryMarshal.Cast<byte, float>(upload.Bytes.AsSpan(0, upload.VertexBytes)); int count = upload.VertexBytes / 32;
        var positions = new float3[count]; var normals = new float3[count]; var uvs = new float2[count];
        for (int i = 0; i < count; i++)
        {
            var v = floats.Slice(i * 8, 8);
            positions[i] = new(v[0], v[1], v[2]); normals[i] = new(v[3], v[4], v[5]); uvs[i] = new(v[6], v[7]);
        }
        return (positions, normals, uvs, MemoryMarshal.Cast<byte, int>(upload.Bytes.AsSpan(upload.VertexBytes, upload.IndexBytes)).ToArray());
    }

    private static Piece Check(CpuFragmentAsset asset, SlicePlane plane, bool recut)
    {
        Require(asset.MassKg > 1e-4f && float.IsFinite(asset.MassKg), $"a fragment weighs {asset.MassKg} kg");
        var moments = asset.Frame.PrincipalSpecificInertia;
        Require(moments.X > 0 && moments.Y > 0 && moments.Z > 0 && moments.Z <= (moments.X + moments.Y) * (1 + 1e-9) && moments.Y >= moments.X * (1 - 1e-9) && moments.Z >= moments.Y * (1 - 1e-9),
            $"no body has the moments of inertia {moments}");
        var extents = asset.Extents; double size = Math.Max(extents.X, Math.Max(extents.Y, extents.Z));
        Require(extents.X > 0 && extents.Y > 0 && extents.Z > 0 && double.IsFinite(size), $"a fragment measures {extents}");
        var xml = XDocument.Parse(Encoding.UTF8.GetString(asset.Xml)); var topology = FragmentTopology.Read(xml) ?? throw new Exception("the saved fragment has no topology");

        var points = new List<CutPoint>(); var ids = new Dictionary<float3, int>(); var faces = new List<int>(); var edges = new Dictionary<(int, int), int>();
        double volume = 0, capArea = 0, sign = asset.PositiveSide ? 1 : -1, slack = 4e-7 * size + 1e-6 * .5; var all = new List<float3>();
        foreach (var upload in asset.Uploads)
        {
            var (positions, normals, uvs, indices) = Decode(upload);
            bool cap = upload.Name.EndsWith("_cap", StringComparison.Ordinal), foliage = topology.TryFoliage(upload.Name, out _);
            Require(indices.Length > 0 && indices.Length % 3 == 0 && indices.Min() == 0 && indices.Max() == positions.Length - 1, "a surface has loose vertices or bad indices");
            if (!foliage) all.AddRange(positions);
            var distances = new double[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var p = positions[i]; var n = normals[i];
                Require(float.IsFinite(p.X + p.Y + p.Z + n.X + n.Y + n.Z + uvs[i].X + uvs[i].Y), "a vertex is not finite");
                Require(Math.Abs(n.Length() - 1) < .01f, $"a normal has the length {n.Length()}");
                var source = double3.Transform(new double3(p.X, p.Y, p.Z), asset.Frame.FragmentToSource) + new double3(asset.Frame.Centroid.X, asset.Frame.Centroid.Y, asset.Frame.Centroid.Z);
                distances[i] = plane.Distance(new(source.X, source.Y, source.Z));
                Require(distances[i] * sign > -slack, $"a vertex is {-distances[i] * sign} m on the wrong side of a fragment of {size} m");
                if (cap && !recut) Require(Math.Abs(distances[i]) < slack, $"the cut face is {Math.Abs(distances[i])} m off the plane");
            }
            if (foliage) continue;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = Id(positions[indices[i]]), b = Id(positions[indices[i + 1]]), c = Id(positions[indices[i + 2]]);
                faces.Add(a); faces.Add(b); faces.Add(c); Edge(a, b); Edge(b, c); Edge(c, a);
                volume += CutPoint.Dot(points[a], CutPoint.Cross(points[b], points[c])) / 6;
                if (cap) capArea += CutPoint.Cross(points[b] - points[a], points[c] - points[a]).Length / 2;
            }
        }
        int open = edges.Values.Count(v => v != 0);
        Require(open == 0, $"{open} of {edges.Count} edges are open");
        CheckFile(asset, xml, all, size);
        return new(asset, points.ToArray(), faces.ToArray(), volume, capArea);

        int Id(float3 p) { if (!ids.TryGetValue(p, out int id)) { ids.Add(p, id = points.Count); points.Add(new(p.X, p.Y, p.Z)); } return id; }
        void Edge(int a, int b)
        {
            if (a == b) return;
            var key = a < b ? (a, b) : (b, a); edges[key] = edges.GetValueOrDefault(key) + (a < b ? 1 : -1);
        }
    }

    private static void CheckFile(CpuFragmentAsset asset, XDocument xml, List<float3> vertices, double size)
    {
        Require(BitConverter.ToInt32(asset.Glb, 8) == asset.Glb.Length, "the GLB length is wrong"); var file = new GlbFile(asset.Glb);
        Require(file.Meshes.Keys.SequenceEqual(asset.MeshNames), "the GLB and the fragment name different meshes");
        Require(asset.MeshNames.Length == asset.Uploads.Length + 2 && asset.MeshNames[^2] == asset.Id + "_hull" && asset.MeshNames[^1] == asset.Id + "_collision", "the picking or collision mesh is missing");
        foreach (var upload in asset.Uploads)
        {
            var (positions, normals, uvs, indices) = Decode(upload); var saved = file.Read(upload.Name, _ => 0).Single();
            Require(saved.Positions.AsSpan().SequenceEqual(positions) && saved.Normals.AsSpan().SequenceEqual(normals) && saved.Uvs.AsSpan().SequenceEqual(uvs)
                && saved.Indices.AsSpan().SequenceEqual(indices), "the saved mesh differs from the one on the GPU");
        }
        var collision = file.Read(asset.MeshNames[^1], _ => 0).Single(); var hull = collision.Positions; var triangles = collision.Indices;
        Require(hull.Length is >= 4 and <= 512 && triangles.Max() < hull.Length, $"the collision mesh has {hull.Length} vertices");
        // Both must reach equally far in every direction; the faces of a hull can be too narrow to measure against.
        double outside = 0; var random = new Random(5); var corners = vertices.Distinct().ToArray();
        for (int i = 0; i < 60; i++)
        {
            var d = new float3(random.NextSingle() - .5f, random.NextSingle() - .5f, random.NextSingle() - .5f); d /= Math.Max(1e-6f, d.Length()); float shape = float.MinValue, collider = float.MinValue;
            foreach (var p in corners) shape = Math.Max(shape, float3.Dot(p, d));
            foreach (var p in hull) collider = Math.Max(collider, float3.Dot(p, d));
            outside = Math.Max(outside, shape - collider);
        }
        Require(outside < size * .03 + .001, $"the fragment sticks {outside} m out of its collider of {size} m");
        var surfaces = xml.Root!.Elements("SubPart").Single().Elements().Where(e => e.Name.LocalName is "PartModel" or "PartModelGlass").ToArray();
        Require(surfaces.Length == asset.Uploads.Length && surfaces.Zip(asset.Uploads).All(p => (string?)p.First.Element("Mesh")?.Attribute("Id") == p.Second.Name
            && !string.IsNullOrEmpty((string?)p.First.Element("Material")?.Attribute("Id"))), "the XML does not describe the surfaces");
    }

    internal static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
