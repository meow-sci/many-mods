using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

internal static class KittenHudAgentCommands
{
    [AgentCommand("complex.kittenHud",
        Summary = "Kitten HUD visibility, controlled actor, actual native boarding/exit seat and live screen control points.")]
    internal static string Inspect(string parameters)
    {
        bool visible = KittenHud.Visible && Program.DrawUI && !Program.IsEditorOpen;
        return new JsonObject
        {
            ["visible"] = visible,
            ["name"] = visible ? KittenHud.Name : null,
            ["placeId"] = visible ? KittenHud.Place?.Id : null,
            ["place"] = visible ? KittenHud.Place?.Title : null,
            ["host"] = visible ? KittenHud.Host : null,
            ["seat"] = visible ? KittenHud.Seat : null,
            ["seatPart"] = visible ? KittenHud.SeatPart : null,
            ["eligible"] = visible && KittenHud.Eligible,
            ["seated"] = visible && KittenHud.Seated,
            ["board"] = visible ? Point(KittenHud.BoardCentre) : null,
            ["exit"] = visible ? Point(KittenHud.ExitCentre) : null,
            ["info"] = visible ? Point(KittenHud.InfoCentre) : null,
            ["corner"] = visible ? Point(KittenHud.Corner) : null,
            ["size"] = visible ? Point(KittenHud.Size) : null,
            ["scale"] = visible ? KittenHud.DisplayScale : null,
            ["drag"] = visible ? Point(KittenHud.DragCentre) : null,
            ["resize"] = visible ? Point(KittenHud.ResizeCentre) : null,
            ["dragTarget"] = visible && KittenHud.DragCentre is { } drag ? Point(drag + new float2(drag.X > 250 ? -160 : 160, drag.Y > 150 ? -90 : 90)) : null,
            ["resizeTarget"] = visible && KittenHud.ResizeCentre is { } resize ? Point(resize + new float2(110, 45)) : null,
            ["placement"] = ComplexHud.Placement.KittenPanel is { } corner ? Point(new float2(corner.X, corner.Y)) : null,
            ["guideOpen"] = KittenHud.GuideOpen,
            ["boardBinding"] = Input.GetAssignmentString(InputAction.Board),
            ["sprintBinding"] = Input.GetAssignmentString(InputAction.Sprint),
            ["jumpBinding"] = Input.GetAssignmentString(InputAction.CameraUp),
            ["lastResult"] = KittenHud.LastResult,
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["following"] = Program.MainViewport.BaseCamera.Following?.Id,
        }.ToJsonString();
    }

    private static JsonArray? Point(float2? point) => point is { } p ? new JsonArray(p.X, p.Y) : null;
}
