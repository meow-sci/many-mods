using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Editor;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Harness command for the editor inside the VAB and the build direction (docs/game-tests.md, complex-editor).</summary>
internal static class EditorAgentCommands
{
    [AgentCommand("complex.vab",
        Summary = "The vehicle editor in the VAB: room and everywhere switch the room and its stock-site option; horizontal sets the "
            + "build direction as the toolbar does; spawn takes a part by id as the parts list does (the first part of an empty craft "
            + "is placed, later ones are held at the pointer); distance sets the orbit camera's wanted distance (metres). Returns whether "
            + "the room is drawn, the deck origin in assembly and site coordinates, the camera's place in the site frame and whether "
            + "it is inside the hall, camera clamps, the direction, parts turned, every part's +X axis in asmb, the held part's, and "
            + "screen points of the craft's bounding box ends along asmb +Z and +X and its lowest open connector for ui.pointer.",
        Params = ["room:boolean", "everywhere:boolean", "horizontal:boolean", "spawn:string - a part id", "distance:number"])]
    internal static string Vab(string parameters)
    {
        var p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters).RootElement;
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (Flag(p, "room") is bool room) ComplexOptions.EditorRoom = room;
        if (Flag(p, "everywhere") is bool everywhere) ComplexOptions.EditorRoomEverywhere = everywhere;
        if (Flag(p, "horizontal") is bool horizontal) BuildDirection.Horizontal = horizontal;
        var editor = Program.Editor;
        if (p.TryGetProperty("spawn", out var spawn) && spawn.GetString() is { } id)
        {
            if (editor == null) throw new InvalidOperationException("the vehicle editor is not open");
            var template = ModLibrary.Get<PartTemplate>(id) ?? throw new ArgumentException("no part " + id);
            var camera = Program.MainViewport.GetCamera();
            double4x4 m = editor.EditingSpace.GetMatrixAsmb2Ego(camera);
            editor.SpawnPart(template, in m, Program.MainViewport);
        }
        if (p.TryGetProperty("distance", out var distance) && editor != null) editor.EditingSpace.OrbitView.DistancePower = distance.GetDouble();

        var result = new JsonObject
        {
            ["open"] = editor != null,
            ["active"] = VabRoom.Active,
            ["installed"] = VabRoom.Installed && BuildDirection.Installed,
            ["room"] = ComplexOptions.EditorRoom,
            ["everywhere"] = ComplexOptions.EditorRoomEverywhere,
            ["problem"] = VabRoom.Problem ?? BuildDirection.Problem ?? system.EditorProblem,
            ["anchor"] = Vec(VabRoom.Anchor),
            ["deck"] = Vec(VabRoom.Deck),
            ["clamps"] = VabRoom.CameraClamps,
            ["horizontal"] = BuildDirection.Horizontal,
            ["turned"] = BuildDirection.Turned,
        };
        if (editor == null) return result.ToJsonString();
        var cam = Program.MainViewport.GetCamera();
        result["distancePower"] = editor.EditingSpace.OrbitView.DistancePower;
        if (VabRoom.TryFrame(cam, out double3 origin, out double3 east, out double3 north, out double3 up))
        {
            var site = new double3(-double3.Dot(origin, east), -double3.Dot(origin, north), -double3.Dot(origin, up));
            result["cameraSite"] = Vec(site);
            result["cameraInside"] = system.Layout is { } layout && VabRoom.Inside(site, layout);
        }
        var parts = new JsonArray();
        foreach (var part in editor.EditingSpace.AllParts)
            parts.Add(new JsonObject { ["id"] = part.Template?.Id, ["x"] = Vec(double3.UnitX.Transform(part.Asmb2VehicleAsmb)) });
        result["parts"] = parts;
        if (editor.Highlighted is { Grabbed: true } held)
            result["held"] = new JsonObject { ["id"] = held.Template?.Id, ["x"] = Vec(double3.UnitX.Transform(held.GrabbedUserRotation)) };
        if (editor.EditingSpace.Parts is { } tree)
        {
            var (min, max) = tree.ComputeBoundingBoxAsmb();
            double3 c = (min + max) * 0.5;
            double4x4 m = editor.EditingSpace.GetMatrixAsmb2Ego(cam);
            JsonArray Screen(double3 asmb)
            {
                float2 s = cam.EgoToScreen(double3.Transform(asmb, m));
                return new JsonArray(s.X, s.Y);
            }
            result["bounds"] = new JsonArray(Vec(min), Vec(max));
            result["endZ"] = Screen(new double3(c.X, c.Y, max.Z));
            result["endX"] = Screen(new double3(max.X, c.Y, c.Z));
            Part.Connector? lowest = null;
            foreach (var part in tree.Parts)
                foreach (var connector in part.Connectors)
                    if (connector.Connection == null && double3.UnitX.Transform(connector.Asmb2VehicleAsmb).X < -0.9
                        && (lowest == null || connector.PositionVehicleAsmb.X < lowest.PositionVehicleAsmb.X)) lowest = connector;
            if (lowest != null) result["bottomConnector"] = Screen(lowest.PositionVehicleAsmb);
        }
        return result.ToJsonString();
    }

    private static JsonArray Vec(double3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));

    private static bool? Flag(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
}
