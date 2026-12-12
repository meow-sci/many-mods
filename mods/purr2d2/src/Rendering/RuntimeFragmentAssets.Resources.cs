namespace Purr2D2.Rendering;

internal readonly record struct SliceResourceUsage(uint VertexBytesUsed, uint VertexBytesCapacity,
    uint IndexBytesUsed, uint IndexBytesCapacity, int RuntimeTemplateCount, int PreparedCacheCount,
    int FailedPreparationCount, int HotCapCount, int ActiveUploadJobs, uint ReclaimableVertexBytes, uint ReclaimableIndexBytes,
    long ReclaimedVertexBytes, long ReclaimedIndexBytes,
    bool GrowthEnabled = true, uint VertexBytesMaximum = 0, uint IndexBytesMaximum = 0,
    ulong GlobalVertexBufferBytes = 0, ulong GlobalIndexBufferBytes = 0,
    int GrowthCount = 0, bool GrowthPending = false, string GrowthStatus = "Not initialized");

internal static partial class RuntimeFragmentAssets
{
    private static int _registeredTemplates, _activeUploadJobs;
    private static readonly List<string> ExpiredHeat = [];
    private static double _lastHeatPrune;

    internal static bool IsGeneratedTemplate(string id) => id.StartsWith(Prefix, StringComparison.Ordinal);

    internal static SliceResourceUsage GetUsage() => new(_arena?.VertexUsed ?? 0, _arena?.VertexCapacity ?? 0,
        _arena?.IndexUsed ?? 0, _arena?.IndexCapacity ?? 0, _registeredTemplates, Prepared.Count,
        FailedPreparations.Count, HotCaps.Count, _activeUploadJobs,
        _arena?.ReclaimableVertexBytes ?? 0, _arena?.ReclaimableIndexBytes ?? 0,
        _arena?.ReclaimedVertexBytes ?? 0, _arena?.ReclaimedIndexBytes ?? 0,
        _growthEnabled, _maximumVertexBytes, _maximumIndexBytes,
        _globalVertexBytes, _globalIndexBytes, _growthCount, _growthPending, _growthStatus);

    /// <summary>Settled maintenance; registered meshes remain pinned.</summary>
    internal static string ClearUnusedCaches()
    {
        if (_activeUploadJobs != 0) return "Slice uploads are still active; finish or cancel the slice before clearing unused caches.";
        int records = Prepared.Count;
        Prepared.Clear();
        PruneExpiredHeat();
        long before = (_arena?.ReclaimedVertexBytes ?? 0) + (_arena?.ReclaimedIndexBytes ?? 0);
        int allocations = _arena?.ReclaimRetired() ?? 0;
        long reclaimed = (_arena?.ReclaimedVertexBytes ?? 0) + (_arena?.ReclaimedIndexBytes ?? 0) - before;
        return $"Cleared {records} preparation cache record(s) and {allocations} unused upload allocation(s) ({reclaimed / 1048576.0:0.##} MiB). Registered meshes are retained.";
    }

    private static void PruneExpiredHeat()
    {
        ExpiredHeat.Clear();
        foreach (var entry in HotCaps)
            if (_now - entry.Value >= 18) ExpiredHeat.Add(entry.Key);
        foreach (string id in ExpiredHeat) HotCaps.Remove(id);
        ExpiredHeat.Clear();
    }
}
