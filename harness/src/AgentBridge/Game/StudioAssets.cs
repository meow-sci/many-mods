using System.Text.Json.Nodes;
using AgentBridge.Core;
using Brutal;
using Brutal.GltfApi;
using Brutal.Numerics;
using Brutal.Render.Mesh;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HarmonyLib;
using KSA;
using RenderCore;
using static AgentBridge.Game.GameAccess;
using Pool = KSA.DeviceMeshInterleaved.Shared;

namespace AgentBridge.Game;

/// <summary>One scene owns only the files it opened. Existing Core materials always remain KSA's.</summary>
internal sealed class StudioAssets(int bank) : IDisposable
{
    // KSA builds one shared, non-growable pair of buffers at startup. Leave the first part untouched.
    // Each bank has room for 524288 vertices and 2097152 indices. Reload into the inactive bank.
    private const uint VertexBytes = 16 << 20, IndexBytes = 8 << 20;
    private static uint _vertices, _indices;
    private static readonly Action<TextureReference> ReadTexture =
        AccessTools.Method(typeof(TextureReference), "ReadAsset").CreateDelegate<Action<TextureReference>>();
    private readonly Dictionary<string, TextureReference> _textures = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, string?, int), MeshReference> _meshes = [];
    private readonly Dictionary<string, KeyframeAnimationData> _clips = new(StringComparer.Ordinal);
    internal enum RenderKind { Part, Glass, Static }
    internal sealed record Draw(PartModelModule.Template Template, RenderKind Kind, StudioMotion Motion);
    internal readonly List<Draw> Draws = [];
    internal readonly List<StudioLight> Lights = [];
    internal Celestial? StaticFallback { get; private set; }
    internal int ClipCount => _clips.Count;
    private double3 _min = new(double.MaxValue), _max = new(double.MinValue);
    internal double3 Center => (_max + _min) * 0.5;
    internal double Radius => (_max - _min).Length() * 0.5;
    internal int Bank => bank;
    internal int Vertices { get; private set; }
    internal int Indices { get; private set; }
    internal int TextureCount => _textures.Count;

    internal static void Reserve()
    {
        if (_vertices != 0) return; // A renderer rebuild reuses the sizes.
        checked
        {
            uint vertexStart = (Pool.RunningVertexBufferSize + 31) & ~31u;
            uint indexStart = (Pool.RunningIndexBufferSize + 3) & ~3u;
            uint end = vertexStart + VertexBytes * 2;
            uint indexEnd = indexStart + IndexBytes * 2;
            _vertices = vertexStart;
            _indices = indexStart;
            Pool.RunningVertexBufferSize = end;
            Pool.RunningIndexBufferSize = indexEnd;
        }
    }

    internal static bool Ready => _vertices != 0 && Pool.IsBuilt &&
        (ulong)Pool.VertexAllocation.BufferSize >= _vertices + VertexBytes * 2 &&
        (ulong)Pool.IndexAllocation.BufferSize >= _indices + IndexBytes * 2;

    public void Dispose()
    {
        foreach (var mesh in _meshes.Values) mesh.Dispose();
        foreach (var texture in _textures.Values) texture.Dispose(Program.GetRenderer().Device);
        _meshes.Clear();
        _textures.Clear();
        _clips.Clear();
    }

    internal void Load(string directory, JsonArray models, JsonArray? lights)
    {
        if (models.Count is < 1 or > 256)
            throw CommandContext.Invalid("models", "1 to 256 model instances");
        foreach (var entry in models)
        {
            var m = new CommandContext("studio.load", entry as JsonObject ?? throw CommandContext.Invalid("models", "an array of objects"));
            MeshReference mesh;
            if (m.Str("coreMesh") is { } coreMesh)
            {
                mesh = ModLibrary.Get<MeshReference>(coreMesh);
                if (mesh?.DeviceMeshesInterleaved is not { Length: > 0 } ||
                    (ulong)mesh.DeviceMeshInterleaved.VertexStride != 32)
                    throw new InvalidDataException($"Expected a loaded interleaved mesh for {coreMesh}.");
            }
            else
            {
                string path = Path.GetFullPath(m.RequireStr("glb"), directory);
                string? meshName = m.Str("mesh");
                int primitive = m.Int("primitive", 0);
                if (!_meshes.TryGetValue((path, meshName, primitive), out var existing))
                {
                    existing = new MeshReference { Id = meshName ?? Path.GetFileNameWithoutExtension(path) };
                    _meshes.Add((path, meshName, primitive), existing);
                    PrepareMesh(existing, path, meshName, primitive);
                }
                mesh = existing;
            }
            var mat = Material(m, directory);
            var kind = m.Str("renderer", mat.AlphaMap == null ? "part" : "static") switch
            {
                "part" => RenderKind.Part,
                "glass" => RenderKind.Glass,
                "static" => RenderKind.Static,
                _ => throw CommandContext.Invalid("renderer", "part, glass or static")
            };
            var motion = new StudioMotion(m, directory, _clips);
            if (kind == RenderKind.Static)
                StaticFallback ??= BodyFor(new CommandContext("studio.load", new JsonObject { ["body"] = "Luna" }), "body", null);
            var transform = motion.Sample(0, 0);
            if (m.Flag("focus", true))
            {
                foreach (var point in mesh.DeviceMeshInterleaved.HostMesh.GetVertexSpan<float3>(MeshAttribute.Position))
                {
                    var p = double3.Transform(double3.Unpack(point), transform);
                    _min = double3.Min(_min, p);
                    _max = double3.Max(_max, p);
                }
            }
            Draws.Add(new Draw(new PartModelModule.Template
            {
                Key = $"AgentBridge.Studio.{Draws.Count}",
                Mesh = new() { Value = mesh },
                Material = new() { Value = mat },
                ShadowCaster = m.Flag("shadowCaster", true)
            }, kind, motion));
        }
        if (lights is { Count: > 128 }) throw CommandContext.Invalid("lights", "at most 128 emitters");
        if (lights != null)
            foreach (var light in lights)
                Lights.Add(new StudioLight(light?.AsObject() ?? throw CommandContext.Invalid("lights", "an array of objects"), directory, _clips));
        if (!(Radius > 0 && Radius < 1e6)) throw new InvalidDataException("Invalid or empty model bounds.");
        var renderer = Program.GetRenderer();
        // Bind only after checking every input. Both native paths submit and wait on staging-pool disposal.
        renderer.Device.WaitIdle();
        foreach (var mesh in _meshes.Values) mesh.DeviceMeshInterleaved.Bind();
        foreach (var texture in _textures.Values)
        {
            using var staging = renderer.Allocator.CreateStagingPool(renderer.Graphics, 1);
            texture.Bind(renderer, staging);
        }
    }

    private PbrMaterialReference Material(CommandContext m, string directory)
    {
        if (m.Str("material") is { } id)
        {
            if (!ModLibrary.TryGet<PbrMaterialReference>(id, out var stock) ||
                stock?.DiffuseReference?.Value?.IsBound != true || stock.NormalReference?.Value?.IsBound != true ||
                stock.PBRMap?.Value?.IsBound != true)
                throw new InvalidDataException($"Material '{id}' is not loaded and bound.");
            return stock;
        }
        return new PbrMaterialReference
        {
            DiffuseReference = Map("diffuse", true), NormalReference = Map("normal", true),
            PBRMap = Map("orm", true), EmissiveMap = Map("emissive", false), ThinFilmMap = Map("thinFilm", false),
            AlphaMap = Map("alpha", false)
        };

        DataReference<TextureReference>? Map(string name, bool required)
        {
            if (!required && !m.Has(name)) return null;
            string path = Path.GetFullPath(m.RequireStr(name), directory);
            if (!_textures.TryGetValue(path, out var texture))
            {
                texture = new TextureReference { LocalPath = Path.GetFileName(path), Category = TextureCategory.Vessel };
                texture.OnDataLoad(new KSA.Mod { DirectoryPath = Path.GetDirectoryName(path)! });
                _textures.Add(path, texture);
                // TextureReference.Load also registers a permanent startup binder. Use just its reader.
                ReadTexture(texture);
            }
            return new() { Value = texture };
        }
    }

    private void PrepareMesh(MeshReference mesh, string path, string? name, int primitive)
    {
        using var loader = new GltfLoader(path);
        var meshes = loader.GltfJson.Meshes;
        int index = name == null ? 0 : Array.FindIndex(meshes, x => x.Name == name);
        if (index < 0 || (name == null && meshes.Length != 1) || (uint)primitive >= meshes[index].Primitives.Length)
            throw new InvalidDataException($"Choose a mesh name and valid primitive index for {path}. Meshes: {string.Join(", ", meshes.Select(x => x.Name))}");
        var prim = meshes[index].Primitives[primitive];
        CheckLayout(loader, prim);
        // KSA's MeshReference always draws the first primitive. Select just the requested one before import.
        meshes[index].Primitives = [prim];
        mesh.Load(loader, index, createDeviceMesh: false);
        var host = mesh.HostMesh;
        var positions = host.GetVertexSpan<float3>(MeshAttribute.Position);
        var normals = host.GetVertexSpan<float3>(MeshAttribute.Normal);
        var uv = host.GetVertexSpan<float2>(MeshAttribute.Uv0);
        var indexBuffer = host.IndexBuffer ?? throw new InvalidDataException("KSA produced no index buffer.");
        var indices = indexBuffer.AsSpan<uint>();
        if (positions.IsEmpty || normals.Length != positions.Length || uv.Length != positions.Length ||
            (ulong)indexBuffer.Stride != 4 || indices.IsEmpty || indices.Length % 3 != 0)
            throw new InvalidDataException("Expected indexed triangles with float3 positions, float3 normals and float2 UVs.");
        foreach (var i in indices)
            if (i >= positions.Length) throw new InvalidDataException("Out-of-range index.");
        for (int i = 0; i < positions.Length; i++)
            if (!float.IsFinite(positions[i].Length()) || !float.IsFinite(uv[i].Length()) ||
                !(normals[i].Length() is > 0 and < float.PositiveInfinity))
                throw new InvalidDataException($"Invalid position, normal or UV at vertex {i}.");

        // The native constructor claims offsets from the shared startup counters. Redirect them for this
        // main-thread construction only, after the startup binder has finished. Never register this mesh.
        uint savedV = Pool.RunningVertexBufferSize, savedI = Pool.RunningIndexBufferSize;
        try
        {
            Pool.RunningVertexBufferSize = _vertices + (uint)bank * VertexBytes + (uint)Vertices * 32;
            Pool.RunningIndexBufferSize = _indices + (uint)bank * IndexBytes + (uint)Indices * 4;
            var device = new DeviceMeshInterleaved(host);
            if ((ulong)device.VertexStride != 32 || (ulong)device.IndicesStride != 4 || device.IndexType != VkIndexType.UInt32 ||
                (ulong)device.VerticesSize != (ulong)positions.Length * 32 || (ulong)device.IndicesSize != (ulong)indices.Length * 4)
                throw new InvalidDataException("Unexpected KSA device mesh layout.");
            mesh.DeviceMeshesInterleaved = [device];
            Vertices += positions.Length;
            Indices += indices.Length;
        }
        finally
        {
            Pool.RunningVertexBufferSize = savedV;
            Pool.RunningIndexBufferSize = savedI;
        }
    }

    private void CheckLayout(GltfLoader loader, MeshPrimitive primitive)
    {
        if (primitive.Mode != MeshPrimitive.ModeEnum.Triangles || primitive.Indices is not int index)
            throw new InvalidDataException("Expected indexed GLB triangles.");
        var accessors = loader.GltfJson.Accessors;
        int count = Attribute("POSITION", Accessor.TypeEnum.Vec3, 12);
        var idx = accessors[index];
        if (count != Attribute("NORMAL", Accessor.TypeEnum.Vec3, 12) || count != Attribute("TEXCOORD_0", Accessor.TypeEnum.Vec2, 8) ||
            idx.Type != Accessor.TypeEnum.Scalar || idx.Count % 3 != 0 ||
            idx.ComponentType is not (Accessor.ComponentTypeEnum.UnsignedInt or Accessor.ComponentTypeEnum.UnsignedShort))
            throw new InvalidDataException("Expected matching vertices and triangle indices (unsigned 16 or 32 bit).");
        CheckRange(idx, idx.ComponentType == Accessor.ComponentTypeEnum.UnsignedShort ? 2 : 4);
        if (count > VertexBytes / 32 - Vertices || idx.Count > IndexBytes / 4 - Indices)
            throw new InvalidDataException("Scene exceeds 524288 distinct mesh vertices or 2097152 indices.");

        int Attribute(string key, Accessor.TypeEnum type, int bytes)
        {
            if (!primitive.Attributes.TryGetValue(key, out int i) || accessors[i].Type != type ||
                accessors[i].ComponentType != Accessor.ComponentTypeEnum.Float)
                throw new InvalidDataException($"Expected float {type} {key}.");
            CheckRange(accessors[i], bytes);
            return accessors[i].Count;
        }

        void CheckRange(Accessor a, int size)
        {
            if (a.Sparse != null || a.BufferView is not int view || a.Count <= 0 ||
                (loader.GltfJson.BufferViews[view].ByteStride ?? size) != size ||
                a.ByteOffset + (long)a.Count * size > loader.GetBufferView(view).Length)
                throw new InvalidDataException("Expected a complete, tightly packed, non-sparse accessor.");
        }
    }
}
