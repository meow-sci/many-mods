using KSA;

namespace Purr2D2.Rendering;

/// <summary>Finds generated pieces in a save's data before the game builds its vehicles from it.</summary>
internal static class SavedPieceData
{
    internal static bool IsGenerated(string? id) => id != null && (id.StartsWith(FragmentAssetWriter.Prefix, StringComparison.Ordinal)
        || id.StartsWith(AuthoredDebrisAssets.Prefix, StringComparison.Ordinal));

    internal static string[] Referenced(UniverseData? data)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var vehicle in Vehicles(data)) Collect(vehicle.RootPartInstance);
        return ids.ToArray();

        void Collect(PartInstance? part)
        {
            if (part == null) return;
            if (IsGenerated(part.InstanceOf)) ids.Add(part.InstanceOf);
            foreach (var child in part.Children ?? []) Collect(child);
        }
    }

    /// <summary>
    /// Takes pieces the game does not have out of the incoming data, so everything else loads as if they had never been
    /// there. The game itself would refuse each such vessel with its own red message. The save file is not touched.
    /// </summary>
    internal static (int Vessels, int Parts) Prune(UniverseData? data, Func<string, bool> available)
    {
        int vessels = 0, parts = 0;
        foreach (var system in data?.CelestialSystems ?? [])
            vessels += system?.Vehicles?.RemoveAll(vehicle => vehicle?.RootPartInstance is { } root && Missing(root)) ?? 0;
        foreach (var vehicle in Vehicles(data)) if (vehicle.RootPartInstance is { } root) PruneChildren(root);
        return (vessels, parts);

        bool Missing(PartInstance part) => IsGenerated(part.InstanceOf) && !available(part.InstanceOf);
        void PruneChildren(PartInstance part)
        {
            if (part.Children == null) return;
            parts += part.Children.RemoveAll(Missing);
            foreach (var child in part.Children) PruneChildren(child);
        }
    }

    private static IEnumerable<VehicleData> Vehicles(UniverseData? data) => (data?.CelestialSystems ?? [])
        .SelectMany(system => system?.Vehicles ?? []).Where(vehicle => vehicle != null);
}
