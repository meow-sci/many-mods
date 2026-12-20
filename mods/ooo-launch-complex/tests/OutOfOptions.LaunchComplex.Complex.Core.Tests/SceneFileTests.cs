using System;
using System.IO;
using System.Numerics;
using System.Text.Json.Nodes;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class SceneFileTests
{
    public const string Sample = """
    {
      "schema": 1,
      "pieces": [
        { "object": "PreGameComplex_VabShell_N", "zone": "vab", "pos": [-340, -20, 0.6], "yaw": 8, "sphere": [-340, -20, 75, 80], "distance": 60000, "shadow": true },
        { "object": "PreGameComplex_Platform", "zone": "railway", "pos": [-340, -20, 0.6], "yaw": 8, "sphere": 18, "distance": 4000, "shadow": true,
          "moves": "platform", "pivot": [-340, -20, 0.6] }
      ],
      "props": [
        { "object": "PreGameComplex_Chair", "zone": "admin", "distance": 45, "places": [-350, -90, 14.6, 90, 1, -351, -90, 14.6, 180, 1.1] }
      ],
      "lights": [
        { "kind": "spot", "pos": [10, 0, 30], "dir": [0, 0, -1], "range": 60, "outer": 40, "inner": 30, "color": [1, 0.9, 0.8], "intensity": 5000, "when": "night" },
        { "kind": "point", "pos": [-357, -94, 5], "range": 20, "color": [1, 1, 1], "intensity": 800, "when": "always" }
      ],
      "interactables": [
        { "id": "platform", "shape": "box", "pos": [-340, -20, 4.3], "size": [24, 22, 7.4], "yaw": 8 },
        { "id": "dish", "shape": "cylinder", "pos": [-85, -192, 20], "size": [15, 15, 40], "yaw": 0 }
      ],
      "places": [ { "id": "plaza", "title": "Plaza", "pos": [-260, -80, 0], "yaw": 180 } ],
      "colliders": [ { "object": "PreGameComplex_VabCollider", "zone": "vab", "pos": [-340, -20, 0.6], "yaw": 8, "sphere": 80 } ]
    }
    """;

    public static void Scene_loads_every_kind()
    {
        var scene = SceneFile.Load(Sample);
        Check.Equal(2, scene.Pieces.Count, "pieces");
        var shell = scene.Pieces[0];
        Check.Equal("PreGameComplex_VabShell_N", shell.Object, "object");
        Check.Equal("vab", shell.Zone, "zone");
        Check.Equal(new Vector3(-340, -20, 0.6f), shell.Position, "pos");
        Check.Near(8 * Math.PI / 180, shell.Yaw, 1e-6, "yaw in radians");
        Check.Equal(new Vector3(-340, -20, 75), shell.SphereCentre, "sphere centre given");
        Check.Near(80, shell.SphereRadius, 0, "sphere radius");
        Check.That(shell.Shadow, "shadow");
        Check.Equal<string?>(null, shell.Moves, "a still piece");
        var platform = scene.Pieces[1];
        Check.Equal(platform.Position, platform.SphereCentre, "a sphere given as a radius is around pos");
        Check.Equal("platform", platform.Moves, "moves");
        Check.Equal(new Vector3(-340, -20, 0.6f), platform.Pivot, "pivot");
        Check.Equal(2, scene.Props[0].Places.Length, "prop places");
        Check.Near(1.1, scene.Props[0].Places[1].Scale, 1e-6, "second place's scale");
        Check.Near(Math.PI, scene.Props[0].Places[1].Yaw, 1e-6, "second place's yaw");
        Check.Near(1, scene.Props[0].Sphere, 0, "prop sphere defaults to 1 m");
        Check.Equal(SceneLightKind.Spot, scene.Lights[0].Kind, "spot");
        Check.Equal(new Vector3(0, 0, -1), scene.Lights[0].Direction, "spot direction");
        Check.Equal(SceneLightWhen.Night, scene.Lights[0].When, "night light");
        Check.Equal(SceneLightKind.Point, scene.Lights[1].Kind, "point");
        Check.Equal(RayShapeKind.Cylinder, scene.Interactables[1].Shape, "cylinder");
        Check.Equal(new Vector3(24, 22, 7.4f), scene.Interactables[0].Size, "box size");
        Check.Equal("Plaza", scene.Places[0].Title, "place title");
        Check.Near(80, scene.Colliders[0].SphereRadius, 0, "collider sphere");
        var empty = SceneFile.Load("{\"schema\":1}");
        Check.Equal(0, empty.Pieces.Count + empty.Props.Count + empty.Lights.Count + empty.Places.Count, "lists may be left out");
    }

    public static void Every_bad_value_names_its_path()
    {
        (Action<JsonObject> Change, string Path)[] cases =
        [
            (j => j["schema"] = 2, "schema"),
            (j => j.Remove("schema"), "schema"),
            (j => Item(j, "pieces", 0)["pos"] = new JsonArray(1, 2), "pieces[0].pos"),
            (j => Item(j, "pieces", 0).Remove("object"), "pieces[0].object"),
            (j => Item(j, "pieces", 0)["sphere"] = new JsonArray(1, 2), "pieces[0].sphere"),
            (j => Item(j, "pieces", 0)["sphere"] = -1, "pieces[0].sphere"),
            (j => Item(j, "pieces", 1).Remove("pivot"), "pieces[1].pivot"),
            (j => Item(j, "pieces", 0)["shadow"] = "yes", "pieces[0].shadow"),
            (j => Item(j, "props", 0)["places"] = new JsonArray(1, 2, 3, 4, 5, 6, 7), "props[0].places"),
            (j => Item(j, "props", 0)["distance"] = 0, "props[0].distance"),
            (j => Item(j, "lights", 0)["kind"] = "laser", "lights[0].kind"),
            (j => Item(j, "lights", 0).Remove("dir"), "lights[0].dir"),
            (j => Item(j, "lights", 0)["inner"] = 50, "lights[0].inner"),
            (j => Item(j, "lights", 1)["when"] = "sometimes", "lights[1].when"),
            (j => Item(j, "interactables", 1)["id"] = "platform", "interactables[1].id"),
            (j => Item(j, "interactables", 0)["shape"] = "cone", "interactables[0].shape"),
            (j => Item(j, "places", 0).Remove("title"), "places[0].title"),
            (j => Item(j, "colliders", 0)["yaw"] = "north", "colliders[0].yaw"),
            (j => j["pieces"] = new JsonObject(), "pieces"),
        ];
        foreach (var (change, path) in cases)
        {
            var json = JsonNode.Parse(Sample)!.AsObject();
            change(json);
            var ex = Check.Throws<SiteDataException>(() => SceneFile.Load(json.ToJsonString()), path);
            Check.Equal(path, ex.Path, "the path of the bad value");
            Check.That(ex.Message.StartsWith("scene.json: " + path + ": ", StringComparison.Ordinal), "message names file and path: " + ex.Message);
        }
    }

    /// <summary>The art export's scene.json, once there is one, loads with the game's reader.</summary>
    public static void Shipped_scene_loads_if_present()
    {
        string path = ModFiles.Content("scene.json");
        if (!File.Exists(path)) return;
        SceneFile.Load(File.ReadAllText(path));
    }

    private static JsonObject Item(JsonObject json, string list, int index) => json[list]![index]!.AsObject();
}
