using System.Runtime.InteropServices;
using System.Text.Json;
using Purr2D2.Core;
using Purr2D2.Cutting;

namespace Purr2D2.Rendering;

/// <summary>Self-contained KSA mesh atlas: one primitive per material, plus a complete collider mesh.</summary>
internal static class FragmentGlbWriter
{
    internal readonly record struct Group(string Name, int Material, SliceFace[] Faces);

    /// <summary>One mesh as eight floats per vertex (position, normal, UV) and its triangle indices.</summary>
    internal readonly record struct Mesh(string Name, ReadOnlyMemory<float> Vertices, int[] Indices);
    internal const int VertexFloats = 8;

    internal static byte[] Write(IReadOnlyList<Group> groups, SliceGeometryBudget? geometry = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        CheckGroupCount(groups.Count);
        var meshes = new Mesh[groups.Count];
        for (int i = 0; i < meshes.Length; i++)
        {
            var group = groups[i]; CheckTriangles(group.Faces.Length, geometry);
            // Hull construction consumes only positions. Share equal positions here so it
            // does not receive three copies per triangle from the flat render attributes.
            meshes[i] = group.Material == int.MinValue
                ? Compact(group.Name, Interleave(group.Faces), SlicePoints.FirstSeen(group.Faces))
                : new(group.Name, Interleave(group.Faces), Sequence(group.Faces.Length * 3));
        }
        return Write(meshes, geometry);
    }

    internal static int[] Sequence(int count)
    {
        var indices = new int[count];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        return indices;
    }

    internal static float[] Interleave(SliceFace[] faces)
    {
        var floats = new float[checked(faces.Length * 3 * VertexFloats)];
        Interleave(faces, floats);
        return floats;
    }

    internal static void Interleave(ReadOnlySpan<SliceFace> faces, Span<float> floats)
    {
        int offset = 0;
        foreach (ref readonly var face in faces)
        {
            Add(face.A, floats.Slice(offset, VertexFloats)); Add(face.B, floats.Slice(offset + VertexFloats, VertexFloats));
            Add(face.C, floats.Slice(offset + 2 * VertexFloats, VertexFloats)); offset += 3 * VertexFloats;
        }
        static void Add(SliceVertex v, Span<float> target)
        {
            target[7] = (float)v.V; target[0] = (float)v.Position.X; target[1] = (float)v.Position.Y; target[2] = (float)v.Position.Z;
            target[3] = (float)v.Normal.X; target[4] = (float)v.Normal.Y; target[5] = (float)v.Normal.Z; target[6] = (float)v.U;
        }
    }

    /// <summary>One vertex per distinct position, with the attributes of its first corner.</summary>
    internal static Mesh Compact(string name, ReadOnlySpan<float> interleaved, SlicePoints points)
    {
        var vertices = new float[points.Count * VertexFloats]; int next = 0;
        for (int corner = 0; next < points.Count; corner++)
            if (points.Corners[corner] == next)
                interleaved.Slice(corner * VertexFloats, VertexFloats).CopyTo(vertices.AsSpan(next++ * VertexFloats));
        return new(name, vertices, points.Corners);
    }

    private static void CheckGroupCount(int count)
    {
        if (count == 0 || count > SliceResourceLimits.MaximumRenderSurfaces + 2)
            throw new InvalidDataException($"Fragment material group count is outside 1..{SliceResourceLimits.MaximumRenderSurfaces + 2}.");
    }

    private static void CheckTriangles(int triangles, SliceGeometryBudget geometry)
    {
        if (triangles == 0 || triangles > geometry.FragmentTriangles)
            throw new InvalidDataException($"Fragment group has no triangles or exceeds the triangle limit ({triangles:N0} / {geometry.FragmentTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
    }

    internal static byte[] Write(IReadOnlyList<Mesh> source, SliceGeometryBudget geometry)
    {
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("GLB export needs a little-endian machine.");
        CheckGroupCount(source.Count);
        long payloadSize = 0;
        foreach (var mesh in source)
        {
            CheckTriangles(mesh.Indices.Length / 3, geometry);
            payloadSize += (mesh.Vertices.Length + (long)mesh.Indices.Length) * sizeof(float);
        }
        int payloadLength = checked((int)payloadSize), position = 0;
        var views = new List<object>();
        var accessors = new List<object>();
        var meshes = new List<object>();
        var nodes = new List<object>();
        foreach (var mesh in source)
        {
            int vertexCount = mesh.Vertices.Length / VertexFloats; var vertices = mesh.Vertices.Span;
            var minimum = new[] { float.MaxValue, float.MaxValue, float.MaxValue };
            var maximum = new[] { float.MinValue, float.MinValue, float.MinValue };
            for (int i = 0; i < vertices.Length; i += VertexFloats)
                for (int c = 0; c < VertexFloats; c++)
                {
                    float value = vertices[i + c];
                    if (!float.IsFinite(value)) throw new InvalidDataException("Fragment vertices contain non-finite float attributes.");
                    if (c < 3) { minimum[c] = Math.Min(minimum[c], value); maximum[c] = Math.Max(maximum[c], value); }
                }
            int positions = Attribute("VEC3", 3, bounds: true), normals = Attribute("VEC3", 3), uvs = Attribute("VEC2", 2);
            views.Add(new { buffer = 0, byteOffset = position, byteLength = checked(mesh.Indices.Length * 4), target = 34963 });
            position += mesh.Indices.Length * 4;
            accessors.Add(new { bufferView = views.Count - 1, componentType = 5125, count = mesh.Indices.Length, type = "SCALAR" });
            meshes.Add(new
            {
                name = mesh.Name,
                primitives = new[] { new { attributes = new { POSITION = positions, NORMAL = normals, TEXCOORD_0 = uvs }, indices = accessors.Count - 1, material = 0, mode = 4 } },
            });
            nodes.Add(new { name = mesh.Name, mesh = meshes.Count - 1 });

            int Attribute(string type, int width, bool bounds = false)
            {
                views.Add(new { buffer = 0, byteOffset = position, byteLength = checked(vertexCount * width * 4), target = 34962 });
                position += vertexCount * width * 4;
                if (bounds) accessors.Add(new { bufferView = views.Count - 1, componentType = 5126, count = vertexCount, type, min = minimum, max = maximum });
                else accessors.Add(new { bufferView = views.Count - 1, componentType = 5126, count = vertexCount, type });
                return accessors.Count - 1;
            }
        }
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            asset = new { version = "2.0", generator = "Purr2D2 exact plane slicer" },
            scene = 0,
            scenes = new[] { new { nodes = Enumerable.Range(0, nodes.Count).ToArray() } },
            nodes,
            meshes,
            materials = new[] { new { name = "NativeXmlMaterial", pbrMetallicRoughness = new { baseColorFactor = new[] { 1, 1, 1, 1 }, metallicFactor = 0, roughnessFactor = 1 } } },
            buffers = new[] { new { byteLength = payloadLength } },
            bufferViews = views,
            accessors,
        });
        var jsonSize = checked(json.Length + 3) & ~3;
        var binarySize = checked(payloadLength + 3) & ~3;
        int outputLength = checked(28 + jsonSize + binarySize);
        var output = new byte[outputLength];
        var header = MemoryMarshal.Cast<byte, uint>(output.AsSpan(0, 20));
        header[0] = 0x46546c67u; header[1] = 2u; header[2] = (uint)outputLength; header[3] = (uint)jsonSize; header[4] = 0x4e4f534au;
        json.CopyTo(output.AsSpan(20)); output.AsSpan(20 + json.Length, jsonSize - json.Length).Fill((byte)' ');
        int binary = 20 + jsonSize;
        MemoryMarshal.Write(output.AsSpan(binary), binarySize); MemoryMarshal.Write(output.AsSpan(binary + 4), 0x004e4942u);
        // The same order as the buffer views above: positions, normals, UVs, then indices, per mesh.
        var words = MemoryMarshal.Cast<byte, float>(output.AsSpan(binary + 8, payloadLength)); int next = 0;
        foreach (var mesh in source)
        {
            var vertices = mesh.Vertices.Span; int count = vertices.Length / VertexFloats;
            var positions = words.Slice(next, count * 3); var normals = words.Slice(next + count * 3, count * 3);
            var uvs = words.Slice(next + count * 6, count * 2); next += count * VertexFloats;
            for (int i = 0; i < count; i++)
            {
                var v = vertices.Slice(i * VertexFloats, VertexFloats);
                v[..3].CopyTo(positions[(i * 3)..]); v.Slice(3, 3).CopyTo(normals[(i * 3)..]); v.Slice(6, 2).CopyTo(uvs[(i * 2)..]);
            }
            MemoryMarshal.Cast<int, float>(mesh.Indices).CopyTo(words[next..]); next += mesh.Indices.Length;
        }
        return output;
    }
}
