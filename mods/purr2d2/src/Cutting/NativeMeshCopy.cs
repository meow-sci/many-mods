using Brutal.Numerics;
using Brutal.Render.Mesh;
using RenderCore;

namespace Purr2D2.Cutting;

/// <summary>Copies a native primitive's buffers as they are. Everything that needs time happens later on the worker.</summary>
internal static class NativeMeshCopy
{
    internal static int Triangles(MeshAsset primitive) => primitive.IndexBuffer is { } indices && indices.Stride == 4 ? indices.Count / 3 : 0;

    /// <param name="triangles">Only the first triangles, when the rest repeats them.</param>
    /// <returns>Nothing when the primitive has no indexed triangles.</returns>
    internal static SlicePrimitive? Copy(MeshAsset primitive, int material, int triangles = int.MaxValue)
    {
        int count = Math.Min(Triangles(primitive), triangles);
        var positions = primitive.GetVertexSpan<float3>(MeshAttribute.Position);
        if (count == 0 || positions.Length == 0) return null;
        // Missing normals or UVs arrive as empty arrays and are filled in by SliceSource.
        return new(positions.ToArray(), primitive.GetVertexSpan<float3>(MeshAttribute.Normal).ToArray(),
            primitive.GetVertexSpan<float2>(MeshAttribute.Uv0).ToArray(), primitive.IndexBuffer!.ToSpan<int>()[..(count * 3)].ToArray(), material);
    }

    /// <summary>What a cut needs at its peak: the copied buffers, the welded bodies and both exported halves.</summary>
    internal static long EstimatedBytes(long triangles) => Math.Max(4L * 1024 * 1024, checked(triangles * 1024));
}
