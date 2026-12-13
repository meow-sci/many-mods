using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.CompilerServices;
using Brutal.GltfApi;
using Brutal.TextureApi;

namespace Purr2D2.Rendering;

/// <summary>The game's glTF loader on bytes in memory. Its constructor only takes a file, so a cut would have to write one.</summary>
internal static class MemoryGltf
{
    private static readonly FieldInfo? Json = Field("GltfJson", typeof(Gltf)),
        Buffers = Field("LoadedBuffers", typeof(byte[][])), Images = Field("LoadedImages", typeof(ITexture[]));
    internal static bool Supported => Json != null && Buffers != null && Images != null;

    internal static GltfLoader Open(byte[] glb) => Supported ? FromMemory(glb, json => Binary(glb, json)) : FromTemporaryFile(glb);

    internal static GltfLoader Open(GlbParts mesh) => Supported ? FromMemory(mesh.Json, _ => mesh.Binary) : FromTemporaryFile(mesh.ToFile());

    /// <param name="model">A whole GLB file or only its JSON; the game reads both.</param>
    private static GltfLoader FromMemory(byte[] model, Func<Gltf, byte[]> binary)
    {
        Gltf json;
        using (var stream = new MemoryStream(model, writable: false)) json = GltfUtility.LoadModel(stream);
        var loader = (GltfLoader)RuntimeHelpers.GetUninitializedObject(typeof(GltfLoader));
        loader.FilePath = "";
        Json!.SetValue(loader, json);
        Buffers!.SetValue(loader, new[] { binary(json) });
        Images!.SetValue(loader, new ITexture[json.Images?.Length ?? 0]);
        return loader;
    }

    /// <summary>For a game version that changed the loader: the file exists only while it is read.</summary>
    internal static GltfLoader FromTemporaryFile(byte[] glb)
    {
        string path = Path.Combine(Path.GetTempPath(), "purr2d2-" + Guid.NewGuid().ToString("N") + ".glb");
        try
        {
            File.WriteAllBytes(path, glb);
            var loader = new GltfLoader(path);
            for (int i = 0; i < loader.LoadedBuffers.Length; i++) loader.GetOrLoadBuffer(i);
            return loader;
        }
        finally { File.Delete(path); }
    }

    private static byte[] Binary(byte[] glb, Gltf json)
    {
        if (json.Buffers is not { Length: 1 } buffers || glb.Length < 28) throw new InvalidDataException("The piece's mesh file is incomplete.");
        long chunk = 20L + BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan(12));
        if (chunk + 8 > glb.Length || BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan((int)chunk + 4)) != 0x004e4942u)
            throw new InvalidDataException("The piece's mesh file has no geometry.");
        long length = BinaryPrimitives.ReadUInt32LittleEndian(glb.AsSpan((int)chunk));
        if (length < buffers[0].ByteLength || chunk + 8 + length > glb.Length)
            throw new InvalidDataException("The piece's mesh file is cut short.");
        return glb.AsSpan((int)chunk + 8, (int)length).ToArray();
    }

    private static FieldInfo? Field(string property, Type type) =>
        typeof(GltfLoader).GetField($"<{property}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic) is { } field
            && field.FieldType == type ? field : null;
}
