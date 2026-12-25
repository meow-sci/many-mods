using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MeowSci.Home2.Core;

/// <summary>A place in or at the drum.</summary>
/// <param name="X">Along the axis from the middle of the drum, m; end A at -X, end B at +X.</param>
/// <param name="Radius">Of the body's centre from the axis, m; null: it stands on the floor.</param>
/// <param name="Corotate">Moving with the drum there; otherwise with its centre, not turning.</param>
/// <param name="AheadOfKitten">Not a fixed place but this many metres in front of a kitten, on the floor: the one under control, else the
/// one nearest to the camera.</param>
internal sealed record SpawnAnchor(string Id, string Label, double X, double? Radius, double AngleDeg, bool Corotate, double? AheadOfKitten = null)
{
    /// <summary>Turned about its up axis: a rover looks with the spin at 0 and at end B at 90.</summary>
    public double HeadingDeg { get; init; }
}

internal enum SpawnKind { Kitten, Part, Design }

/// <summary>Something that can be put there.</summary>
/// <param name="Source">Part id, or name of a saved or stock design, or path of a design file from the folder that holds the mods; null for a kitten.</param>
/// <param name="Up">The body axis that points at the drum's axis when it stands.</param>
/// <param name="BallRadius">Of a ball, m: it rolls, and it is one of the set that can be put in a row. Null for everything else.</param>
internal sealed record SpawnItem(string Id, string Label, SpawnKind Kind, string? Source, Vec3 Up, double? BallRadius = null)
{
    /// <summary>How far it reaches below its bounding box, m. The game does not count the wheels of a rover, which its own solver carries.</summary>
    public double WheelsBelow { get; init; }

    /// <summary>It is not put at a place but docked to the sled at the hub of an end.</summary>
    public bool DocksAtHub { get; init; }
}

/// <summary>
/// The places and the things of <c>home2-spawn.json</c>. One more entry in the file is all it takes to add one.
/// </summary>
internal sealed record SpawnList(IReadOnlyList<SpawnAnchor> Anchors, IReadOnlyList<SpawnItem> Items)
{
    private sealed record AnchorEntry(string? Id, string? Label, double? X, double? FromSpokes, double? FromEndB, JsonElement Radius, double? AngleDeg, string? Motion, double? AheadOfKitten);

    private sealed record ItemEntry(string? Id, string? Label, string? Kind, string? Part, string? Design, string? Up, double? BallRadius, double? WheelsBelow, string? Dock);

    private sealed record FileData(List<AnchorEntry>? Anchors, List<ItemEntry>? Spawnables);

    /// <summary>The place in front of a kitten, null when the file has none.</summary>
    public SpawnAnchor? BesideKitten => Anchors.FirstOrDefault(a => a.AheadOfKitten != null);

    /// <summary>The balls, in the file's order: the set.</summary>
    public IReadOnlyList<SpawnItem> Balls { get; } = Items.Where(i => i.BallRadius != null).ToList();

    public SpawnAnchor Anchor(string id) => Anchors.FirstOrDefault(a => a.Id == id)
        ?? throw new ArgumentException($"no place '{id}': {string.Join(", ", Anchors.Select(a => a.Id))}");

    public SpawnItem Item(string id) => Items.FirstOrDefault(i => i.Id == id)
        ?? throw new ArgumentException($"nothing called '{id}': {string.Join(", ", Items.Select(i => i.Id))}");

    public static SpawnList Parse(string json, DrumDims dims)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        };
        FileData data = JsonSerializer.Deserialize<FileData>(json, options) ?? throw new FormatException("the spawn list is empty");
        var anchors = (data.Anchors ?? []).Select(e => ReadAnchor(e, dims)).ToList();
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

    private static SpawnAnchor ReadAnchor(AnchorEntry e, DrumDims dims)
    {
        string id = e.Id ?? throw new FormatException("spawn list: an anchor has no id");
        if (e.AheadOfKitten is { } ahead)
        {
            if (!(ahead > 0.0)) throw new FormatException($"spawn list: anchor '{id}': aheadOfKitten is metres over 0");
            return new SpawnAnchor(id, e.Label ?? id, 0.0, null, 0.0, true, ahead);
        }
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
        double x = (e.X, e.FromSpokes, e.FromEndB) switch
        {
            ({ } middle, null, null) => middle,
            (null, { } spokes, null) => -dims.SpokeInnerX + spokes,
            (null, null, { } open) => dims.LengthM / 2.0 - open,
            _ => throw new FormatException($"spawn list: anchor '{id}' needs one of x, fromSpokes and fromEndB"),
        };
        return new SpawnAnchor(id, e.Label ?? id, x, radius, e.AngleDeg ?? 0.0, corotate);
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
        if (e.BallRadius is { } ball && !(ball > 0.0 && kind == SpawnKind.Part)) throw new FormatException($"spawn list: '{id}': only a part has a ballRadius, over 0");
        if (e.WheelsBelow is { } below && !(below >= 0.0)) throw new FormatException($"spawn list: '{id}': wheelsBelow is metres, not negative");
        if (e.Dock is not (null or "hub") || (e.Dock != null && kind != SpawnKind.Design)) throw new FormatException($"spawn list: '{id}': only a design has a dock, and that is \"hub\"");
        return new SpawnItem(id, e.Label ?? id, kind, source, up, e.BallRadius) { WheelsBelow = e.WheelsBelow ?? 0.0, DocksAtHub = e.Dock != null };
    }
}
