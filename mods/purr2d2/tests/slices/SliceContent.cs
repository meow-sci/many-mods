using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml.Linq;
using Brutal.Numerics;
using Purr2D2.Cutting;
using Purr2D2.Slicing;

/// <summary>Reads the meshes of a GLB file, each the first time it is asked for.</summary>
internal sealed class GlbFile
{
    private readonly byte[] _bytes; private readonly JsonElement _gltf; private readonly int _binary;
    internal readonly Dictionary<string, JsonElement> Meshes = new(StringComparer.Ordinal);

    internal GlbFile(byte[] bytes)
    {
        _bytes = bytes; int length = BitConverter.ToInt32(bytes, 12); _binary = 28 + length;
        _gltf = JsonDocument.Parse(bytes.AsMemory(20, length)).RootElement;
        foreach (var mesh in _gltf.GetProperty("meshes").EnumerateArray()) Meshes[mesh.GetProperty("name").GetString()!] = mesh;
    }

    /// <param name="material">From the glTF material index of a primitive to the one used here.</param>
    internal IEnumerable<SlicePrimitive> Read(string mesh, Func<int, int> material)
    {
        foreach (var primitive in Meshes[mesh].GetProperty("primitives").EnumerateArray())
        {
            var attributes = primitive.GetProperty("attributes");
            yield return new(Vectors<float3>("POSITION"), Vectors<float3>("NORMAL"), Vectors<float2>("TEXCOORD_0"),
                Indices(primitive.GetProperty("indices").GetInt32()), material(primitive.TryGetProperty("material", out var m) ? m.GetInt32() : 0));

            T[] Vectors<T>(string name) where T : unmanaged => attributes.TryGetProperty(name, out var accessor) ? Data<T>(accessor.GetInt32()) : [];
        }
    }

    private int[] Indices(int accessor) => _gltf.GetProperty("accessors")[accessor].GetProperty("componentType").GetInt32() switch
    {
        5121 => Array.ConvertAll(Data<byte>(accessor), i => (int)i),
        5123 => Array.ConvertAll(Data<ushort>(accessor), i => (int)i),
        _ => Data<int>(accessor),
    };

    private T[] Data<T>(int index) where T : unmanaged
    {
        var accessor = _gltf.GetProperty("accessors")[index]; var view = _gltf.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        int size = Marshal.SizeOf<T>(), start = _binary + Number(view, "byteOffset") + Number(accessor, "byteOffset"), stride = Math.Max(size, Number(view, "byteStride"));
        var result = new T[accessor.GetProperty("count").GetInt32()];
        for (int i = 0; i < result.Length; i++) result[i] = MemoryMarshal.Read<T>(_bytes.AsSpan(start + i * stride));
        return result;
        static int Number(JsonElement element, string name) => element.TryGetProperty(name, out var value) ? value.GetInt32() : 0;
    }
}

/// <param name="Tree">Solid wood, as the game's trees are cut.</param>
internal sealed record SliceModel(string Name, SliceSource[] Groups, SliceSource? Foliage, Dictionary<int, SliceMaterialData> Materials, bool Tree)
{
    internal int Faces => Groups.Sum(g => g.FaceCount) + (Foliage?.FaceCount ?? 0);
    internal SliceInput Input(SlicePlane plane) => new(Groups, plane, Materials, 100) { Foliage = Foliage, SolidWood = Tree, CutKind = Tree ? SliceCutKind.Wood : SliceCutKind.Metal };
}

/// <summary>The parts, trees and rocks of a mod or of the game, assembled from its XML like the game does.</summary>
internal static class SliceContent
{
    internal static IEnumerable<SliceModel> Load(string root)
    {
        // Only Core has thousands of meshes in large files: find them by name and read them when they are used.
        var files = Directory.Exists(Path.Combine(root, "Meshes"))
            ? Directory.EnumerateFiles(Path.Combine(root, "Meshes"), "*.glb", SearchOption.AllDirectories).Select(f => new GlbFile(File.ReadAllBytes(f))).ToArray() : [];
        var meshes = new Dictionary<string, GlbFile>(StringComparer.Ordinal);
        foreach (var file in files) foreach (string mesh in file.Meshes.Keys) meshes[mesh] = file;
        var definitions = Directory.EnumerateFiles(root, "*Assets.xml").Order(StringComparer.Ordinal).SelectMany(f => XDocument.Load(f).Root!.Elements())
            .Where(e => e.Name.LocalName is "Part" or "SubPart" && e.Attribute("Id") != null).GroupBy(e => (string)e.Attribute("Id")!).ToDictionary(g => g.Key, g => g.Last());
        foreach (var (id, part) in definitions)
            if (Assemble(id, part, definitions, meshes) is { Groups.Length: > 0 } model) yield return model;
        string clutter = Path.Combine(root, "GroundClutter");
        if (Directory.Exists(clutter))
            foreach (string file in Directory.EnumerateFiles(clutter, "*.xml").Order(StringComparer.Ordinal))
                foreach (var model in Clutter(root, XDocument.Load(file).Root!)) yield return model;
    }

    private static SliceModel Assemble(string id, XElement part, Dictionary<string, XElement> definitions, Dictionary<string, GlbFile> meshes)
    {
        var groups = new List<SliceSource>(); var materials = new Dictionary<SliceMaterialData, int>();
        Visit(part, double4x4.Identity, 0);
        return new(id, groups.ToArray(), null, materials.ToDictionary(m => m.Value, m => m.Key), false);

        void Visit(XElement node, double4x4 transform, int depth)
        {
            if (Reference(node, "Ref", "InstanceOf") is { } reference && !definitions.TryGetValue(reference, out node!) || depth > 16) return;
            var primitives = new List<SlicePrimitive>();
            foreach (var model in node.Elements().Concat(node.Elements("Components").Elements()))
            {
                if (model.Name.LocalName is not ("PartModel" or "PartModelDynamic" or "PartModelGlass")) continue;
                if (Reference(model.Element("Mesh"), "Ref", "Id") is not { } mesh || !meshes.TryGetValue(mesh, out var file)) continue;
                var data = new SliceMaterialData(Reference(model.Element("Material"), "Ref", "Id") ?? "None", model.Name == "PartModelGlass");
                if (!materials.TryGetValue(data, out int material)) materials.Add(data, material = materials.Count);
                primitives.AddRange(file.Read(mesh, _ => material));
            }
            if (primitives.Count > 0) groups.Add(new(primitives.ToArray(), transform));
            foreach (var child in node.Elements("SubPart").Concat(node.Elements("SubParts").Elements("SubPart"))) Visit(child, Transform(child) * transform, depth + 1);
        }
    }

    private static IEnumerable<SliceModel> Clutter(string root, XElement assets)
    {
        if ((string?)assets.Element("MeshAtlas")?.Attribute("Path") is not { } path || !File.Exists(Path.Combine(root, path))) yield break;
        var file = new GlbFile(File.ReadAllBytes(Path.Combine(root, path)));
        var definitions = assets.Elements("GroundClutterMaterial").ToDictionary(m => (string)m.Attribute("Id")!);
        foreach (var plant in assets.Elements("ClutterObject"))
        {
            if (plant.Element("LODs")?.Element("LOD") is not { } lod) continue;
            string[] names = Names(lod, "Meshes", "Mesh"), order = Names(lod, "Materials", "Material");
            if (names.Length == 0 || names.Any(n => !file.Meshes.ContainsKey(n))) continue;
            var indices = names.SelectMany(n => file.Read(n, i => i)).Select(p => p.Material).Distinct().Order().ToArray();
            if (indices.Length > order.Length) continue;
            var materials = new Dictionary<int, SliceMaterialData>();
            for (int i = 0; i < indices.Length; i++)
            {
                var definition = definitions[order[i]];
                materials.Add(indices[i], new(order[i], false, (917u << 22) | (301u << 12) | (72u << 2), Purr2D2.Rendering.ClutterSurfaceTint.Luminosity(.21763764f),
                    definition.Element("Opacity") != null || definition.Element("Thickness") != null || definition.Element("DoubleSided") != null,
                    On(definition, "DoubleSided"), On(definition, "KeepBackfaceNormals")));
            }
            var all = names.Select(n => file.Read(n, i => i).ToArray()).ToArray();
            var groups = all.Select(m => m.Where(p => !materials[p.Material].Foliage).ToArray()).Where(m => m.Length > 0).Select(m => new SliceSource(m, double4x4.Identity)).ToArray();
            var leaves = all.SelectMany(m => m).Where(p => materials[p.Material].Foliage).ToArray();
            if (groups.Length > 0)
                yield return new((string)plant.Attribute("Id")!, groups, leaves.Length > 0 ? new(leaves, double4x4.Identity) : null, materials, leaves.Length > 0);
        }
        static string[] Names(XElement lod, string list, string item) => lod.Elements(list).Elements(item).Concat(lod.Elements(item)).Select(e => Reference(e, "Ref", "Id")).OfType<string>().ToArray();
        static bool On(XElement definition, string name) => ((string?)definition.Element(name)?.Attribute("Value"))?.ToLowerInvariant() == "true";
    }

    private static string? Reference(XElement? element, string first, string second) => (string?)element?.Attribute(first) ?? (string?)element?.Attribute(second);

    /// <summary>Scale, then rotation about X, Y and Z, then position.</summary>
    private static double4x4 Transform(XElement instance)
    {
        if (instance.Element("Transform") is not { } t) return double4x4.Identity;
        var scale = Vector(t.Element("Scale"), 1); var angles = Vector(t.Element("Rotation"), 0);
        return double4x4.CreateScale(scale.X, scale.Y, scale.Z) * Turn(double3.UnitX, angles.X) * Turn(double3.UnitY, angles.Y) * Turn(double3.UnitZ, angles.Z)
            * double4x4.CreateTranslation(Vector(t.Element("Position"), 0));
        static double4x4 Turn(double3 axis, double angle) => double4x4.CreateFromQuaternion(doubleQuat.CreateFromAxisAngle(axis, angle));
        static double3 Vector(XElement? element, double missing) => new(Number(element, "X", missing), Number(element, "Y", missing), Number(element, "Z", missing));
        static double Number(XElement? element, string name, double missing) => element?.Attribute(name) is { } a ? double.Parse(a.Value, CultureInfo.InvariantCulture) : missing;
    }
}
