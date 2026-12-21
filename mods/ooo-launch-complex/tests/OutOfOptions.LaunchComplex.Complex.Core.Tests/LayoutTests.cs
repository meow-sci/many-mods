using System;
using System.Text.Json.Nodes;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class LayoutTests
{
    public static void Layout_loads_the_numbers_of_the_file()
    {
        var layout = ModFiles.Layout;
        Check.Near(-0.15, layout.TerrainZ, 0, "terrainZ");
        Check.Near(8.0, layout.DeckZ, 0, "deckZ");
        Check.Equal(new SitePoint(-150, -190), layout.Flatten.Centre, "flatten.centre");
        Check.Near(640, layout.Flatten.Radius, 0, "flatten.radius");
        Check.Near(416, layout.Flatten.FlatRadius, 1e-9, "flat core: radius x (1 - smooth)");
        Check.Near(430, layout.Flatten.ClearRadius, 0, "flatten.clearRadius");
        Check.Near(60, layout.Rail.Tangent, 0, "rail.tangent");
        Check.Near(8, layout.Rail.Axis, 0, "rail.axis");
        Check.Equal(new SitePoint(-340, -20), layout.Rail.Vab, "rail.vab");
        Check.Near(-8, layout.Platform.BogieBack, 0, "platform.bogieX[0]");
        Check.Near(8, layout.Platform.BogieFront, 0, "platform.bogieX[1]");
        Check.Near(2, layout.Platform.Speed, 0, "platform.speed");
        Check.Near(0.15, layout.Platform.Acceleration, 0, "platform.acceleration");
        Check.Near(150, layout.Vab.TopZ, 0, "vab.topZ");
        Check.Near(30, layout.Vab.Door.Width, 0, "vab.door.width");
        Check.Equal(3, layout.Domes.Count, "domes");
        Check.Equal("Mission Control", layout.Domes["admin"].Title, "domes.admin.title");
        Check.Near(14.75, layout.Domes["admin"].Axis, 0, "domes.admin.axis");
        Check.Near(48, layout.Pad.Radius, 0, "pad.radius");
        Check.Near(-64, layout.Pad.Bay.West, 0, "pad.bay.west");
        Check.Equal(new SitePoint(-85, -192), layout.Dish.Centre, "dish.centre");
        Check.Equal(7, layout.Parking.Rows.Count, "parking.rows");
        Check.Equal("pad", layout.Parking.Rows[2].Id, "parking.rows[2].id");
        Check.Equal(17, layout.Paths.Loop.Count, "paths.loop");
        Check.Equal(13, layout.Plaza.Count, "plaza");
        Check.Equal(new SitePoint(-319, -50), layout.Plaza[0], "plaza north apron join");
        Check.Equal(new SitePoint(-255, -130), layout.Plaza[7], "plaza science apron join");
        Check.Equal(new SitePoint(-300, -345), layout.Proving!.Area.Centre, "proving.centre");
        Check.Equal(new SitePoint(130, 95), layout.Proving.Area.Semi, "proving.semi");
        Check.Equal(25, layout.Proving.Main.Count, "proving.main");
        Check.Equal(5, layout.Proving.Link.Count, "proving.link");
        Check.Equal(6, layout.Proving.Inner.Count, "proving.inner");
        Check.Equal(7, layout.Proving.Outer.Count, "proving.outer");
        Check.Equal(new SitePoint(50, -385), layout.EngineTest!.Centre, "engineTest.centre");
        Check.Equal(new SitePoint(115, 85), layout.EngineTest.Semi, "engineTest.semi");

        var older = JsonNode.Parse(ModFiles.LayoutJson)!.AsObject();
        older.Remove("proving");
        older.Remove("engineTest");
        var original = SiteLayout.Load(older.ToJsonString());
        Check.That(original.Proving == null && original.EngineTest == null, "layouts without outdoor test areas still load");
    }

    public static void Every_bad_value_names_its_path()
    {
        (Action<JsonObject> Change, string Path)[] cases =
        [
            (j => j["schema"] = 2, "schema"),
            (j => Obj(j, "rail").Remove("tangent"), "rail.tangent"),
            (j => Obj(j, "rail")["axis"] = 95, "rail.axis"),
            (j => Obj(j, "rail")["axis"] = 0, "rail.axis"),
            (j => Obj(j, "rail")["tangent"] = 500, "rail.tangent"),
            (j => Obj(j, "rail")["vab"] = new JsonArray(-340, 20), "rail.vab"),
            (j => Obj(j, "platform")["speed"] = -1, "platform.speed"),
            (j => Obj(j, "platform")["acceleration"] = "fast", "platform.acceleration"),
            (j => Obj(j, "platform")["bogieX"] = new JsonArray(8, -8), "platform.bogieX"),
            (j => Obj(j, "vab")["centre"] = new JsonArray(1), "vab.centre"),
            (j => Obj(Obj(j, "vab"), "door")["width"] = 0, "vab.door.width"),
            (j => Obj(j, "flatten")["radius"] = "abc", "flatten.radius"),
            (j => Obj(j, "flatten")["smooth"] = 2, "flatten.smooth"),
            (j => Obj(j, "flatten")["clearRadius"] = 300, "flatten.clearRadius"),
            (j => Obj(j, "engineTest")["semi"] = new JsonArray(90), "engineTest.semi"),
            (j => Obj(j, "proving")["main"] = new JsonArray(9), "proving.main[0]"),
            (j => Obj(j, "flatten")["clearRadius"] = 700, "flatten.clearRadius"),
            (j => Obj(Obj(j, "domes"), "admin")["radius"] = 0, "domes.admin.radius"),
            (j => ((JsonObject)Obj(j, "parking")["rows"]![2]!)["carts"] = 9, "parking.rows[2].carts"),
            (j => ((JsonObject)Obj(j, "parking")["rows"]![1]!)["id"] = "admin", "parking.rows[1].id"),
            (j => ((JsonArray)Obj(j, "paths")["loop"]!)[3] = new JsonArray(1, double.NaN.ToString()), "paths.loop[3]"),
            (j => j.Remove("pad"), "pad"),
        ];
        foreach (var (change, path) in cases)
        {
            var json = JsonNode.Parse(ModFiles.LayoutJson)!.AsObject();
            change(json);
            var ex = Check.Throws<SiteDataException>(() => SiteLayout.Load(json.ToJsonString()), path);
            Check.Equal(path, ex.Path, "the path of the bad value");
            Check.That(ex.Message.StartsWith("layout.json: " + path + ": ", StringComparison.Ordinal), "message names file and path: " + ex.Message);
        }
        var broken = Check.Throws<SiteDataException>(() => SiteLayout.Load("{ \"schema\": 1, "), "broken JSON");
        Check.That(broken.Message.Contains("layout.json", StringComparison.Ordinal), "broken JSON names the file: " + broken.Message);
    }

    private static JsonObject Obj(JsonObject parent, string name) => parent[name]!.AsObject();
}
