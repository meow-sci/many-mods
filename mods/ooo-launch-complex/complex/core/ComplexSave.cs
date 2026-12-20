using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>
/// The launch complex's part of <c>ooo-launch-complex.json</c> beside a save (docs/complex/integration.md, "Saving"): section
/// <c>launchComplex</c>, <c>"schema": 1</c>. Other sections of the file belong to other systems and are kept as they are; a
/// section of a newer schema is neither read nor overwritten. Game-free.
/// </summary>
public sealed class ComplexSave
{
    public const int Schema = 1;
    public const string FileName = "ooo-launch-complex.json";
    public const string Section = "launchComplex";

    /// <summary>Rail metres from the VAB, where it was going, and its state (<see cref="RunState"/> name).</summary>
    public double PlatformDistance { get; set; }
    public double PlatformTarget { get; set; }
    public string PlatformState { get; set; } = nameof(RunState.AtVab);

    /// <summary>The craft it held (vehicle id), or null.</summary>
    public string? Craft { get; set; }

    public double DishAzimuth { get; set; }
    public double DishZenith { get; set; }
    public double DishTargetAzimuth { get; set; }
    public double DishTargetZenith { get; set; }
    public bool DishTracking { get; set; }

    /// <summary>The system's switches by name (draw, shader, shadows, lights, collide, kittensOnVehicles, editorRoom, buildHorizontal, ...).</summary>
    public Dictionary<string, bool> Options { get; } = new(StringComparer.Ordinal);

    /// <summary>The scene's carts already made as vehicles in this world (their data ids): never made again.</summary>
    public List<string> CartsPlaced { get; } = [];

    /// <summary>Writes this section into <paramref name="existing"/> (the file's text, or null) and returns the whole file.</summary>
    public string WriteInto(string? existing)
    {
        JsonObject root = Parse(existing) ?? new JsonObject { ["schema"] = 1 };
        if (root[Section] is JsonObject old && old["schema"] is JsonValue v && v.TryGetValue(out double s) && s > Schema)
            return root.ToJsonString(Indented);
        var options = new JsonObject();
        foreach (var (k, b) in Options) options[k] = b;
        root[Section] = new JsonObject
        {
            ["schema"] = Schema,
            ["platform"] = new JsonObject
            {
                ["distance"] = PlatformDistance,
                ["target"] = PlatformTarget,
                ["state"] = PlatformState,
                ["craft"] = Craft,
            },
            ["dish"] = new JsonObject
            {
                ["azimuth"] = DishAzimuth,
                ["zenith"] = DishZenith,
                ["targetAzimuth"] = DishTargetAzimuth,
                ["targetZenith"] = DishTargetZenith,
                ["tracking"] = DishTracking,
            },
            ["options"] = options,
            ["carts"] = new JsonObject { ["placed"] = new JsonArray([.. CartsPlaced.ConvertAll(id => (JsonNode?)JsonValue.Create(id))]) },
        };
        return root.ToJsonString(Indented);
    }

    /// <summary>
    /// The section of a file's text: null when there is none, or (with <paramref name="note"/>) when it is of a newer schema.
    /// Throws <see cref="SiteDataException"/> naming the bad value.
    /// </summary>
    public static ComplexSave? Read(string text, out string? note)
    {
        note = null;
        var root = Parse(text) ?? throw new SiteDataException(FileName, "", "not a JSON object");
        if (root[Section] is not JsonObject section) return null;
        double schema = Number(section, "schema", Section);
        if (schema > Schema)
        {
            note = $"{FileName}: {Section} has schema {schema}, this build reads {Schema}: left as it is";
            return null;
        }
        if (schema != Schema) throw new SiteDataException(FileName, Section + ".schema", $"{schema} is not a schema this build knows");
        var save = new ComplexSave();
        if (section["platform"] is JsonObject p)
        {
            save.PlatformDistance = Number(p, "distance", Section + ".platform");
            save.PlatformTarget = Number(p, "target", Section + ".platform");
            string state = p["state"]?.GetValue<string>() ?? nameof(RunState.AtVab);
            if (!Enum.TryParse<RunState>(state, out _)) throw new SiteDataException(FileName, Section + ".platform.state", $"\"{state}\" is not a state");
            save.PlatformState = state;
            save.Craft = p["craft"]?.GetValue<string>();
        }
        if (section["dish"] is JsonObject d)
        {
            save.DishAzimuth = Number(d, "azimuth", Section + ".dish");
            save.DishZenith = Number(d, "zenith", Section + ".dish");
            save.DishTargetAzimuth = d["targetAzimuth"] is null ? save.DishAzimuth : Number(d, "targetAzimuth", Section + ".dish");
            save.DishTargetZenith = d["targetZenith"] is null ? save.DishZenith : Number(d, "targetZenith", Section + ".dish");
            save.DishTracking = d["tracking"]?.GetValue<bool>() ?? false;
        }
        if (section["options"] is JsonObject o)
            foreach (var (k, v) in o)
                if (v is JsonValue jv && jv.TryGetValue(out bool b)) save.Options[k] = b;
        if (section["carts"] is JsonObject c && c["placed"] is JsonArray placed)
            foreach (var item in placed)
                if (item is JsonValue iv && iv.TryGetValue(out string? id) && id != null) save.CartsPlaced.Add(id);
        return save;
    }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException ex)
        {
            throw new SiteDataException(FileName, "", ex.Message);
        }
    }

    private static double Number(JsonObject o, string name, string path)
    {
        if (o[name] is JsonValue v && v.TryGetValue(out double d) && double.IsFinite(d)) return d;
        throw new SiteDataException(FileName, path + "." + name, "expected a number");
    }
}
