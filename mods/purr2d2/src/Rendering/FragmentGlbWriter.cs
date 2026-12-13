using System.Runtime.InteropServices;
using System.Text.Json;

namespace Purr2D2.Rendering;

/// <summary>The two chunks of a GLB file. A cut hands them to the game's loader as they are; only a save needs the file.</summary>
internal readonly record struct GlbParts(byte[] Json, byte[] Binary)
{
    internal static readonly GlbParts Empty = new([], []);

    internal byte[] ToFile()
    {
        if (Json.Length == 0) return [];
        int jsonSize = (Json.Length + 3) & ~3, total = checked(28 + jsonSize + Binary.Length);
        var output = new byte[total]; var header = MemoryMarshal.Cast<byte, uint>(output.AsSpan(0, 20));
        header[0] = 0x46546c67u; header[1] = 2u; header[2] = (uint)total; header[3] = (uint)jsonSize; header[4] = 0x4e4f534au;
        Json.CopyTo(output, 20); output.AsSpan(20 + Json.Length, jsonSize - Json.Length).Fill((byte)' ');
        MemoryMarshal.Write(output.AsSpan(20 + jsonSize), Binary.Length); MemoryMarshal.Write(output.AsSpan(24 + jsonSize), 0x004e4942u);
        Binary.CopyTo(output, 28 + jsonSize);
        return output;
    }
}

/// <summary>
/// Self-contained KSA mesh atlas. The surfaces' vertices lie one after the other, so the picking mesh, which covers
/// all of them, only adds indices.
/// </summary>
internal static class FragmentGlbWriter
{
    /// <summary>Position, normal and UV: the vertex the game's renderer uses.</summary>
    internal const int VertexFloats = 8, VertexBytes = VertexFloats * 4;
    internal readonly record struct Mesh(string Name, float[] Vertices, int[] Indices);

    /// <param name="picker">Indices into all surfaces' vertices together.</param>
    internal static GlbParts Write(IReadOnlyList<CpuMeshUpload> surfaces, string pickerName, int[] picker, Mesh collision)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("GLB export needs a little-endian machine.");
        int surfaceVertices = surfaces.Sum(s => s.VertexBytes / VertexBytes), vertices = surfaceVertices + collision.Vertices.Length / VertexFloats;
        int indices = surfaces.Sum(s => s.IndexBytes / 4) + picker.Length + collision.Indices.Length;
        int payload = checked(vertices * VertexBytes + indices * 4), indicesAt = vertices * VertexBytes;
        var bytes = new byte[payload]; var words = MemoryMarshal.Cast<byte, float>(bytes);
        var meshes = new List<Placed>(); int vertex = 0, index = 0;
        foreach (var surface in surfaces)
        {
            int count = surface.VertexBytes / VertexBytes, length = surface.IndexBytes / 4;
            Deinterleave(MemoryMarshal.Cast<byte, float>(surface.Bytes.AsSpan(0, surface.VertexBytes)), words, vertex, vertices);
            surface.Bytes.AsSpan(surface.VertexBytes, surface.IndexBytes).CopyTo(bytes.AsSpan(indicesAt + index * 4));
            meshes.Add(new(surface.Name, vertex, count, index, length)); vertex += count; index += length;
        }
        MemoryMarshal.AsBytes(picker.AsSpan()).CopyTo(bytes.AsSpan(indicesAt + index * 4));
        meshes.Add(new(pickerName, 0, surfaceVertices, index, picker.Length)); index += picker.Length;
        Deinterleave(collision.Vertices, words, vertex, vertices);
        MemoryMarshal.AsBytes(collision.Indices.AsSpan()).CopyTo(bytes.AsSpan(indicesAt + index * 4));
        meshes.Add(new(collision.Name, vertex, collision.Vertices.Length / VertexFloats, index, collision.Indices.Length));
        return Assemble(bytes, vertices, meshes);
    }

    /// <summary>The same file from finished meshes. One that repeats the vertices before it, as the picking mesh does, shares them.</summary>
    internal static GlbParts Write(IReadOnlyList<Mesh> source)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("GLB export needs a little-endian machine.");
        var stored = new List<float>(); var meshes = new List<Placed>(); int index = 0;
        foreach (var mesh in source)
        {
            bool repeats = mesh.Vertices.Length <= stored.Count && MemoryMarshal.AsBytes(mesh.Vertices.AsSpan())
                .SequenceEqual(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(stored)[..mesh.Vertices.Length]));
            meshes.Add(new(mesh.Name, repeats ? 0 : stored.Count / VertexFloats, mesh.Vertices.Length / VertexFloats, index, mesh.Indices.Length));
            if (!repeats) stored.AddRange(mesh.Vertices);
            index += mesh.Indices.Length;
        }
        int vertices = stored.Count / VertexFloats;
        var bytes = new byte[checked(vertices * VertexBytes + index * 4)];
        Deinterleave(CollectionsMarshal.AsSpan(stored), MemoryMarshal.Cast<byte, float>(bytes), 0, vertices);
        for (int i = 0; i < source.Count; i++)
            MemoryMarshal.AsBytes(source[i].Indices.AsSpan()).CopyTo(bytes.AsSpan(vertices * VertexBytes + meshes[i].Index * 4));
        return Assemble(bytes, vertices, meshes);
    }

    private readonly record struct Placed(string Name, int First, int Count, int Index, int Indices);

    private static GlbParts Assemble(byte[] bytes, int vertices, List<Placed> meshes)
    {
        int payload = bytes.Length, normalsAt = vertices * 12, uvsAt = vertices * 24, indicesAt = vertices * VertexBytes;
        var words = MemoryMarshal.Cast<byte, float>(bytes);
        var json = new MemoryStream();
        using (var w = new Utf8JsonWriter(json))
        {
            w.WriteStartObject();
            w.WriteStartObject("asset"); w.WriteString("version", "2.0"); w.WriteString("generator", "Purr2D2 plane slicer"); w.WriteEndObject();
            w.WriteNumber("scene", 0);
            w.WriteStartArray("scenes"); w.WriteStartObject(); w.WriteStartArray("nodes");
            for (int i = 0; i < meshes.Count; i++) w.WriteNumberValue(i);
            w.WriteEndArray(); w.WriteEndObject(); w.WriteEndArray();
            w.WriteStartArray("nodes");
            for (int i = 0; i < meshes.Count; i++) { w.WriteStartObject(); w.WriteString("name", meshes[i].Name); w.WriteNumber("mesh", i); w.WriteEndObject(); }
            w.WriteEndArray();
            w.WriteStartArray("meshes");
            for (int i = 0; i < meshes.Count; i++)
            {
                w.WriteStartObject(); w.WriteString("name", meshes[i].Name); w.WriteStartArray("primitives"); w.WriteStartObject();
                w.WriteStartObject("attributes"); w.WriteNumber("POSITION", i * 4); w.WriteNumber("NORMAL", i * 4 + 1); w.WriteNumber("TEXCOORD_0", i * 4 + 2); w.WriteEndObject();
                w.WriteNumber("indices", i * 4 + 3); w.WriteNumber("material", 0); w.WriteNumber("mode", 4);
                w.WriteEndObject(); w.WriteEndArray(); w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("materials"); w.WriteStartObject(); w.WriteString("name", "NativeXmlMaterial"); w.WriteEndObject(); w.WriteEndArray();
            w.WriteStartArray("buffers"); w.WriteStartObject(); w.WriteNumber("byteLength", payload); w.WriteEndObject(); w.WriteEndArray();
            w.WriteStartArray("bufferViews");
            foreach (var mesh in meshes)
            {
                View(mesh.First * 12, mesh.Count * 12, 34962); View(normalsAt + mesh.First * 12, mesh.Count * 12, 34962);
                View(uvsAt + mesh.First * 8, mesh.Count * 8, 34962); View(indicesAt + mesh.Index * 4, mesh.Indices * 4, 34963);
            }
            w.WriteEndArray();
            w.WriteStartArray("accessors");
            for (int i = 0; i < meshes.Count; i++)
            {
                Accessor(i * 4, 5126, meshes[i].Count, "VEC3", words.Slice(meshes[i].First * 3, meshes[i].Count * 3));
                Accessor(i * 4 + 1, 5126, meshes[i].Count, "VEC3"); Accessor(i * 4 + 2, 5126, meshes[i].Count, "VEC2");
                Accessor(i * 4 + 3, 5125, meshes[i].Indices, "SCALAR");
            }
            w.WriteEndArray();
            w.WriteEndObject();

            void View(int offset, int length, int target)
            {
                w.WriteStartObject(); w.WriteNumber("buffer", 0); w.WriteNumber("byteOffset", offset); w.WriteNumber("byteLength", length);
                w.WriteNumber("target", target); w.WriteEndObject();
            }
            void Accessor(int view, int component, int count, string type, ReadOnlySpan<float> bounds = default)
            {
                w.WriteStartObject(); w.WriteNumber("bufferView", view); w.WriteNumber("componentType", component);
                w.WriteNumber("count", count); w.WriteString("type", type);
                if (bounds.Length > 0)
                {
                    Span<float> low = [float.MaxValue, float.MaxValue, float.MaxValue], high = [float.MinValue, float.MinValue, float.MinValue];
                    for (int i = 0; i < bounds.Length; i++) { low[i % 3] = Math.Min(low[i % 3], bounds[i]); high[i % 3] = Math.Max(high[i % 3], bounds[i]); }
                    Numbers("min", low); Numbers("max", high);
                }
                w.WriteEndObject();
            }
            void Numbers(string name, ReadOnlySpan<float> values)
            { w.WriteStartArray(name); foreach (float value in values) w.WriteNumberValue(value); w.WriteEndArray(); }
        }
        return new(json.ToArray(), bytes);
    }

    /// <summary>All positions of the file come first, then all normals, then all UVs.</summary>
    private static void Deinterleave(ReadOnlySpan<float> source, Span<float> target, int first, int total)
    {
        int count = source.Length / VertexFloats;
        var positions = target.Slice(first * 3, count * 3); var normals = target.Slice(total * 3 + first * 3, count * 3);
        var uvs = target.Slice(total * 6 + first * 2, count * 2);
        for (int i = 0; i < count; i++)
        {
            var v = source.Slice(i * VertexFloats, VertexFloats);
            v[..3].CopyTo(positions[(i * 3)..]); v.Slice(3, 3).CopyTo(normals[(i * 3)..]); v.Slice(6, 2).CopyTo(uvs[(i * 2)..]);
        }
    }
}
