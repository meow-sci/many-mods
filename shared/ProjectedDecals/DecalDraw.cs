using Brutal.Numerics;

namespace MeowSci.ProjectedDecals;

/// <summary>
/// One projected decal as the render pass draws it this frame: the decal box in ego space, the
/// bindless image slot and how to shade it. Built on the game thread (see <see cref="DecalFrame"/>)
/// and read by <see cref="DecalRenderer.RecordPass"/> on the same thread.
/// </summary>
internal struct DecalDraw
{
    /// <summary>Decal unit cube → ego, row-vector convention (<c>v * M</c>).</summary>
    public float4x4 DecalToEgo;

    /// <summary>The exact inverse of <see cref="DecalToEgo"/>, computed in double before packing.</summary>
    public float4x4 EgoToDecal;

    /// <summary>The bindless slot of the image (from <see cref="DecalTextureCache"/>).</summary>
    public uint TextureId;

    /// <summary>Opacity in [0, 1], multiplied into the sampled alpha.</summary>
    public float Alpha;

    /// <summary>Gain on the lighting term, (0, 8].</summary>
    public float Brightness;

    /// <summary>
    /// Image-space scale: (1, 1) as authored, -1 on an axis mirrors the image on that axis. The
    /// box itself is never mirrored (a negative determinant would flip the cube's winding and
    /// break the front-face cull the pass relies on), only the lookup.
    /// </summary>
    public float2 UvScale;

    /// <summary>
    /// The part of the image drawn, in texture coordinates (v down): x, y = top-left, z, w = size. A zero size (the
    /// default) is the whole image. One frame of an animation strip, for example.
    /// </summary>
    public float4 UvRect { get; set; }

    /// <summary>A colour laid over the decal after lighting: rgb, and w = how much (0 = none, the default).</summary>
    public float4 Tint { get; set; }

    /// <summary>Distance from the camera to the decal origin, metres (for the caller's cull).</summary>
    public double DistanceEgo;
}
