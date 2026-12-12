namespace Purr2D2.Core;

/// <summary>Bounded preferences for slice geometry, generated assets and local native physics.</summary>
public static class SliceResourceLimits
{
    public const int DefaultVertexArenaMiB = 128, MinimumVertexArenaMiB = 32, MaximumVertexArenaMiB = 1024;
    public const int DefaultIndexArenaMiB = 64, MinimumIndexArenaMiB = 16, MaximumIndexArenaMiB = 512;
    public const int DefaultVertexMaximumMiB = 512, DefaultIndexMaximumMiB = 256;
    public const int DefaultAssetDiskMiB = 2048, MinimumAssetDiskMiB = 128, MaximumAssetDiskMiB = 16384;
    public const int DefaultAssetEntryLimit = 8192, MinimumAssetEntryLimit = 128, MaximumAssetEntryLimit = 65536;
    public const int DefaultPhysicsVehicleLimit = 128, MinimumPhysicsVehicleLimit = 30, MaximumPhysicsVehicleLimit = 512;
    public const int DefaultTriangleLimit = 120_000, MinimumTriangleLimit = 1_000, MaximumTriangleLimit = 1_000_000;
    // Sanity ceilings for saved fragments, far above anything the slicer writes.
    internal const int MaximumSavedSolids = 16384, MaximumRenderSurfaces = 2046, MaximumSavedTriangles = 16_000_000;
    public const long BytesPerMiB = 1024L * 1024;
}

/// <summary>How much detail a cut keeps. A part with more triangles is simplified, never refused.</summary>
internal static class SliceGeometryBudget
{
    private static int _sourceTriangles = SliceResourceLimits.DefaultTriangleLimit;
    internal static int SourceTriangles => Volatile.Read(ref _sourceTriangles);
    internal static void Configure(int triangles) => Volatile.Write(ref _sourceTriangles,
        Math.Clamp(triangles, SliceResourceLimits.MinimumTriangleLimit, SliceResourceLimits.MaximumTriangleLimit));
}
