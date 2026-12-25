using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;

namespace MeowSci.Home2;

internal static partial class AgentCommands
{
    [AgentCommand("home2.editor", Summary = "The vehicle editor's room round what is being built: how far that reaches, how large the room is, how far the camera is "
        + "from the origin and may back off. scroll turns the wheel, with sprint held it zooms.",
        Params = ["scroll:int - notches, negative is out or down", "sprint:bool", "azimuthDeg:number", "elevationDeg:number", "distance:number - m"])]
    internal static string Editor(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        VehicleEditor editor = Program.Editor ?? throw new InvalidOperationException("the vehicle editor is not open");
        OrbitView view = editor.EditingSpace.OrbitView;
        OrbitController orbit = Program.MainViewport.OrbitController;
        int notches = (int)(Number(e, "scroll") ?? 0.0);
        bool sprint = orbit.SprintFlag;
        orbit.SprintFlag = Flag(e, "sprint") ?? false;
        for (int i = 0; i < Math.Abs(notches); i++) orbit.OnScroll(default!, new double2(0.0, Math.Sign(notches)));
        orbit.SprintFlag = sprint;
        if (Number(e, "azimuthDeg") is { } azimuth) view.Azimuth = azimuth * Math.PI / 180.0;
        if (Number(e, "elevationDeg") is { } elevation) view.Elevation = elevation * Math.PI / 180.0;
        if (Number(e, "distance") is { } distance) view.DistancePower = distance;
        return new JsonObject
        {
            ["reachM"] = Math.Round(EditorRoom.Space.ReachM, 1), ["isGame"] = EditorRoom.Space.IsGame, ["roomM"] = Math.Round(EditorRoom.Space.RoomM, 1),
            ["orbitM"] = Math.Round(view.DistancePower, 1), ["orbitMaxM"] = Math.Round(EditorRoom.Space.OrbitM, 1),
            ["cameraM"] = Math.Round(Program.MainViewport.GetCamera().GetPositionEgo(editor.EditingSpace).Length(), 1),
            ["offsetM"] = Math.Round(editor.CameraOffset.Length(), 1), ["grows"] = EditorRoom.Problem == null, ["problem"] = EditorRoom.Problem,
        }.ToJsonString();
    }
}
