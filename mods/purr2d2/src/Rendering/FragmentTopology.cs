using System.Collections.Concurrent;
using System.Xml.Linq;
using Purr2D2.Core;
using Purr2D2.Cutting;

namespace Purr2D2.Rendering;

internal readonly record struct FragmentSolidRun(int Solid, int Triangles);
internal readonly record struct FragmentFoliageRun(int Triangles, bool DoubleSided, bool KeepBackfaceNormals);

/// <summary>Durable structural solids and canonical open foliage, independent of render batching.</summary>
internal sealed class FragmentTopology(int solidCount, IReadOnlyDictionary<string, FragmentSolidRun[]> surfaces,
    IReadOnlyDictionary<string, FragmentFoliageRun>? foliage = null, SliceCutKind cutKind = SliceCutKind.Metal)
{
    private const string ElementName = "Purr2D2SliceTopology";
    private static readonly ConcurrentDictionary<string, FragmentTopology> Cache = new(StringComparer.Ordinal);
    internal SliceCutKind CutKind => cutKind;

    /// <summary>Nothing for ordinary parts and the oldest fragments, which have no leaf cards.</summary>
    internal static FragmentTopology? Find(string partId) => Cache.GetValueOrDefault(partId);

    internal bool TryFoliage(string meshId, out FragmentFoliageRun run)
    {
        run = default;
        return foliage != null && foliage.TryGetValue(meshId, out run);
    }

    internal XElement ToXml() => new(ElementName, new XAttribute("Version", cutKind == SliceCutKind.Wood ? 3 : foliage?.Count > 0 ? 2 : 1), new XAttribute("Solids", solidCount),
        cutKind == SliceCutKind.Wood ? new XAttribute("CutKind", "Wood") : null,
        surfaces.Select(surface => new XElement("Surface", new XAttribute("Mesh", surface.Key),
            surface.Value.Select(run => new XElement("Run", new XAttribute("Solid", run.Solid), new XAttribute("Triangles", run.Triangles))))),
        foliage?.Select(surface => new XElement("Foliage", new XAttribute("Mesh", surface.Key),
            new XAttribute("Triangles", surface.Value.Triangles), new XAttribute("DoubleSided", surface.Value.DoubleSided),
            new XAttribute("KeepBackfaceNormals", surface.Value.KeepBackfaceNormals))));

    /// <summary>Called with private worker XML or startup XML, before generated parts can be captured.</summary>
    internal static void Remember(XDocument document)
    {
        var topology = Read(document);
        if (topology == null) return; // Legacy generated parts retain their per-solid SubParts.
        string id = (string?)document.Root?.Element("Part")?.Attribute("Id")
            ?? throw new InvalidDataException("Fragment topology has no owning part.");
        Cache[id] = topology;
    }

    internal static FragmentTopology? Read(XDocument document)
    {
        var element = document.Root?.Element(ElementName);
        if (element == null)
        {
            string? id = (string?)document.Root?.Element("Part")?.Attribute("Id");
            if (id != null && document.Root!.Elements("SubPart").Any(s => (string?)s.Attribute("Id") == id + "_visual"))
                throw new InvalidDataException("Merged fragment is missing its closed-solid topology.");
            return null;
        }
        if (document.Root!.Elements(ElementName).Skip(1).Any())
            throw new InvalidDataException("Fragment contains duplicate closed-solid topology.");
        int version = (int?)element.Attribute("Version") ?? 0;
        if (version is not (1 or 2 or 3)) throw new InvalidDataException("Unsupported fragment topology version.");
        var kind = version == 3 && (string?)element.Attribute("CutKind") == "Wood" ? SliceCutKind.Wood : SliceCutKind.Metal;
        if (version == 3 && kind != SliceCutKind.Wood || version < 3 && element.Attribute("CutKind") != null)
            throw new InvalidDataException("Fragment topology has an unsupported or missing cut kind.");
        int count = (int?)element.Attribute("Solids") ?? 0;
        if (count < 1 || count > SliceResourceLimits.MaximumSavedSolids)
            throw new InvalidDataException($"Fragment topology solid count is outside the geometry budget ({count:N0} / {SliceResourceLimits.MaximumSavedSolids:N0}).");
        var result = new Dictionary<string, FragmentSolidRun[]>(StringComparer.Ordinal);
        var visual = new Dictionary<string, FragmentFoliageRun>(StringComparer.Ordinal);
        var seen = new HashSet<int>();
        int total = 0;
        foreach (var surface in element.Elements("Surface"))
        {
            string mesh = (string?)surface.Attribute("Mesh") ?? "";
            var runs = surface.Elements("Run").Select(run => new FragmentSolidRun(
                (int?)run.Attribute("Solid") ?? -1, (int?)run.Attribute("Triangles") ?? 0)).ToArray();
            if (mesh.Length == 0 || runs.Length == 0 || !result.TryAdd(mesh, runs))
                throw new InvalidDataException("Fragment topology contains missing or duplicate surface ranges.");
            foreach (var run in runs)
            {
                if (run.Solid < 0 || run.Solid >= count || run.Triangles < 1 || run.Triangles > SliceResourceLimits.MaximumSavedTriangles
                    || total > SliceResourceLimits.MaximumSavedTriangles - run.Triangles)
                    throw new InvalidDataException("Fragment topology range is outside the geometry budget.");
                total += run.Triangles;
                seen.Add(run.Solid);
            }
        }
        foreach (var surface in element.Elements("Foliage"))
        {
            string mesh = (string?)surface.Attribute("Mesh") ?? "";
            int triangles = (int?)surface.Attribute("Triangles") ?? 0;
            bool doubleSided = (bool?)surface.Attribute("DoubleSided") ?? false;
            bool keepBackfaceNormals = (bool?)surface.Attribute("KeepBackfaceNormals") ?? false;
            long rendered = (long)triangles * (doubleSided ? 2 : 1);
            if (version < 2 || mesh.Length == 0 || triangles < 1 || rendered > SliceResourceLimits.MaximumSavedTriangles
                || total > SliceResourceLimits.MaximumSavedTriangles - rendered || result.ContainsKey(mesh)
                || !visual.TryAdd(mesh, new(triangles, doubleSided, keepBackfaceNormals)))
                throw new InvalidDataException("Fragment foliage topology is outside the geometry budget or duplicates a surface.");
            total += (int)rendered;
        }
        if (version == 2 && visual.Count == 0)
            throw new InvalidDataException("Fragment foliage topology has no canonical foliage surfaces.");
        var models = document.Root!.Elements("SubPart").SelectMany(p => p.Elements())
            .Where(e => e.Name.LocalName is "PartModel" or "PartModelGlass")
            .Select(e => (string?)e.Element("Mesh")?.Attribute("Id") ?? "").ToHashSet(StringComparer.Ordinal);
        if (result.Count < 1 || result.Count + visual.Count > SliceResourceLimits.MaximumRenderSurfaces || seen.Count != count
            || !models.SetEquals(result.Keys.Concat(visual.Keys)))
            throw new InvalidDataException("Fragment topology does not cover every visual surface and closed solid.");
        return new(count, result, visual, kind);
    }
}
