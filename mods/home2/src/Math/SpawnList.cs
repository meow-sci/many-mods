using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MeowSci.Home2.Core;

/// <summary>A place in or at the drum.</summary>
/// <param name="X">Along the axis, m: the open end is at +140, the spokes at -128.</param>
/// <param name="Radius">Of the body's centre from the axis, m; null: it stands on the floor.</param>
/// <param name="Corotate">Moving with the drum there; otherwise with its centre, not turning.</param>
internal sealed record SpawnAnchor(string Id, string Label, double X, double? Radius, double AngleDeg, bool Corotate);

internal enum SpawnKind { Kitten, Part, Design }

/// <summary>Something that can be put there.</summary>
/// <param name="Source">Part id, or name of a saved or stock design, or path of a design file from the folder that holds the mods; null for a kitten.</param>
/// <param name="Up">The body axis that points at the drum's axis when it stands.</param>
internal sealed record SpawnItem(string Id, string Label, SpawnKind Kind, string? Source, Vec3 Up);

/// <summary>
/// The places and the things of <c>home2-spawn.json</c>. One more entry in the file is all it takes to add one.
/// </summary>
internal sealed record SpawnList(IReadOnlyList<SpawnAnchor> Anchors, IReadOnlyList<SpawnItem> Items)
{
    private sealed record AnchorEntry(string? Id, string? Label, double? X, JsonElement Radius, double? AngleDeg, string? Motion);

    private sealed record ItemEntry(string? Id, string? Label, string? Kind, string? Part, string? Design, string? Up);

    private sealed record FileData(List<AnchorEntry>? Anchors, List<ItemEntry>? Spawnables);

    public SpawnAnchor Anchor(string id) => Anchors.FirstOrDefault(a => a.Id == id)
        ?? throw new ArgumentException($"no place '{id}': {string.Join(", ", Anchors.Select(a => a.Id))}");

    public SpawnItem Item(string id) => Items.FirstOrDefault(i => i.Id == id)
        ?? throw new ArgumentException($"nothing called '{id}': {string.Join(", ", Items.Select(i => i.Id))}");

    public static SpawnList Parse(string json)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        };
        FileData data = JsonSerializer.Deserialize<FileData>(json, options) ?? throw new FormatException("the spawn list is empty");
        var anchors = (data.Anchors ?? []).Select(ReadAnchor).ToList();
        var items = (data.Spawnables ?? []).Select(ReadItem).ToList();
        if (anchors.Count == 0 || items.Count == 0) throw new FormatException("the spawn list needs anchors and spawnables");
        Unique(anchors.Select(a => a.Id));
        Unique(items.Select(i => i.Id));
        return new SpawnList(anchors, items);

        static void Unique(IEnumerable<string> ids)
        {
            if (ids.GroupBy(id => id).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new FormatException($"spawn list: '{twice.Key}' is there twice");
        }
    }

    private static SpawnAnchor ReadAnchor(AnchorEntry e)
    {
        string id = e.Id ?? throw new FormatException("spawn list: an anchor has no id");
        double? radius = e.Radius.ValueKind switch
        {
            JsonValueKind.Number => e.Radius.GetDouble(),
            JsonValueKind.String when e.Radius.GetString() == "floor" => null,
            _ => throw new FormatException($"spawn list: anchor '{id}' needs a radius: metres or \"floor\""),
        };
        bool corotate = e.Motion switch
        {
            null or "corotate" => true,
            "inertial" => false,
            _ => throw new FormatException($"spawn list: anchor '{id}': motion is corotate or inertial"),
        };
        return new SpawnAnchor(id, e.Label ?? id, e.X ?? throw new FormatException($"spawn list: anchor '{id}' has no x"), radius, e.AngleDeg ?? 0.0, corotate);
    }

    private static SpawnItem ReadItem(ItemEntry e)
    {
        string id = e.Id ?? throw new FormatException("spawn list: a spawnable has no id");
        (SpawnKind kind, string? source) = e.Kind switch
        {
            "kitten" => (SpawnKind.Kitten, null),
            "part" => (SpawnKind.Part, e.Part),
            "design" => (SpawnKind.Design, e.Design),
            _ => throw new FormatException($"spawn list: '{id}': kind is kitten, part or design"),
        };
        if (kind != SpawnKind.Kitten && string.IsNullOrEmpty(source)) throw new FormatException($"spawn list: '{id}' does not say which {e.Kind}");
        Vec3 up = (e.Up ?? (kind == SpawnKind.Kitten ? "-Z" : "+X")) switch
        {
            "+X" => new Vec3(1, 0, 0), "-X" => new Vec3(-1, 0, 0),
            "+Y" => new Vec3(0, 1, 0), "-Y" => new Vec3(0, -1, 0),
            "+Z" => new Vec3(0, 0, 1), "-Z" => new Vec3(0, 0, -1),
            _ => throw new FormatException($"spawn list: '{id}': up is one of +X -X +Y -Y +Z -Z"),
        };
        return new SpawnItem(id, e.Label ?? id, kind, source, up);
    }
}
