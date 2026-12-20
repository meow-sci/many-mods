using System;
using System.Text.Json.Nodes;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

/// <summary>Other mods' scene files and the saved section (docs/complex/integration.md, "Extending with data", "Saving").</summary>
internal static class ExtensionAndSaveTests
{
    private const string Extra = """
    {
      "schema": 1,
      "pieces": [ { "object": "TestMod_Hut", "zone": "testmod", "pos": [-200, -150, 0], "yaw": 0, "sphere": 6, "distance": 900 } ],
      "lights": [ { "kind": "point", "pos": [-200, -150, 3], "range": 8, "color": [1, 1, 1], "intensity": 100, "when": "always" } ],
      "interactables": [
        { "id": "testmod-sign", "shape": "box", "pos": [-200, -146, 1], "size": [1, 0.2, 1], "yaw": 0, "action": "sign", "title": "Hut", "text": "Hello" },
        { "id": "dish", "title": "The big dish" },
        { "id": "cart-*", "action": "cart" }
      ],
      "places": [ { "id": "testmod-hut", "title": "Hut", "pos": [-200, -150, 0], "yaw": 0 } ]
    }
    """;

    public static void Extension_adds_and_amends()
    {
        var site = SceneFile.Load(SceneFileTests.Sample);
        var merged = site.Merge(SceneFile.Load(Extra, "testmod/ComplexScenes/hut.json"), "testmod/ComplexScenes/hut.json");
        Check.Equal(site.Pieces.Count + 1, merged.Pieces.Count, "pieces");
        Check.Equal(site.Lights.Count + 1, merged.Lights.Count, "lights");
        Check.Equal(site.Interactables.Count + 1, merged.Interactables.Count, "interactables (amendments add none)");
        Check.Equal(site.Places.Count + 1, merged.Places.Count, "places");
        var sign = merged.Interactables[^1];
        Check.Equal("sign", sign.Action, "action");
        Check.Equal("Hello", sign.Text, "text");
        var dish = merged.Interactables[1];
        Check.Equal("The big dish", dish.Label, "amended title");
        Check.Equal(null, dish.Action, "an amendment leaves what it does not give");
    }

    public static void Clashing_extension_is_refused_by_name()
    {
        var site = SceneFile.Load(SceneFileTests.Sample);
        var clash = SceneFile.Load("""{"schema":1,"interactables":[{"id":"platform","shape":"box","pos":[0,0,0],"size":[1,1,1],"yaw":0}]}""", "x/ComplexScenes/bad.json");
        var ex = Check.Throws<SiteDataException>(() => site.Merge(clash, "x/ComplexScenes/bad.json"), "clash");
        Check.That(ex.Message.StartsWith("x/ComplexScenes/bad.json: interactables[0].id", StringComparison.Ordinal), ex.Message);
        Check.Throws<SiteDataException>(() => SceneFile.Load("{\"schema\":1,\"pieces\":[{\"object\":\"A\"}]}", "x/ComplexScenes/broken.json"), "broken");
    }

    public static void Save_round_trip_keeps_other_sections()
    {
        var save = new ComplexSave
        {
            PlatformDistance = 170.25, PlatformTarget = 341.2, PlatformState = "Rolling", Craft = "Rocket",
            DishAzimuth = 90, DishZenith = 45, DishTargetAzimuth = 90, DishTargetZenith = 45, DishTracking = true,
        };
        save.Options["editorRoom"] = false;
        save.Options["buildHorizontal"] = true;
        string file = save.WriteInto("""{"schema":1,"rovers":{"vehicles":[1,2]}}""");
        var back = ComplexSave.Read(file, out string? note) ?? throw new CheckFailed("nothing read");
        Check.Equal(null, note, "note");
        Check.Equal(170.25, back.PlatformDistance, "distance");
        Check.Equal("Rolling", back.PlatformState, "state");
        Check.Equal("Rocket", back.Craft, "craft");
        Check.Equal(45.0, back.DishZenith, "zenith");
        Check.Equal(true, back.DishTracking, "tracking");
        Check.Equal(false, back.Options["editorRoom"], "option");
        Check.Equal(true, back.Options["buildHorizontal"], "build direction");
        Check.Equal(2, (JsonNode.Parse(file)!["rovers"]!["vehicles"] as JsonArray)!.Count, "rovers section kept");
    }

    public static void Newer_schema_is_left_untouched()
    {
        string newer = """{"schema":1,"launchComplex":{"schema":2,"future":true}}""";
        Check.Equal(null, ComplexSave.Read(newer, out string? note), "not read");
        Check.That(note != null, "a note says why");
        string written = new ComplexSave { PlatformDistance = 5 }.WriteInto(newer);
        Check.Equal(true, JsonNode.Parse(written)!["launchComplex"]!["future"]!.GetValue<bool>(), "kept");
        Check.Equal(null, ComplexSave.Read("""{"schema":1}""", out _), "no section");
        Check.Throws<SiteDataException>(() => ComplexSave.Read("""{"launchComplex":{"schema":1,"platform":{"distance":"x","target":0}}}""", out _), "bad");
    }
}
