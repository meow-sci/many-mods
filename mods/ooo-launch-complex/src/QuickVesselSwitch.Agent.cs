using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex;

internal static partial class QuickVesselSwitch
{
    [AgentCommand("ooo-launch-complex.quickSwitch",
        Summary = "Quick Vessel Switch state and live control positions for either surface. Can send native bracket key events.",
        Params = ["open:bool - show or hide the Mods window", "surface:string - window (default) or hud",
            "key:string - left or right bracket in KSA's input path"])]
    internal static string Inspect(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var input = document.RootElement;
        bool hud = input.TryGetProperty("surface", out var surface) && surface.GetString() == "hud";
        if (input.TryGetProperty("open", out var open) && (open.ValueKind == JsonValueKind.True || open.ValueKind == JsonValueKind.False))
        {
            _open = _dispatch != null && open.GetBoolean();
            ConsoleTrace.Enabled = _open;
        }
        if (hud) ConsoleTrace.Enabled = true;
        if (input.TryGetProperty("key", out var key) && Program.IsLoaded)
        {
            GlfwKey button = key.GetString() switch
            {
                "left" => GlfwKey.LeftBracket,
                "right" => GlfwKey.RightBracket,
                _ => throw new ArgumentException("Use left or right.")
            };
            var window = Program.GetWindow();
            Program.Instance.OnKey(window, button, 0, GlfwKeyAction.Press, default);
            Program.Instance.OnKey(window, button, 0, GlfwKeyAction.Release, default);
        }

        Prune();
        string prefix = hud ? HudPrefix : WindowPrefix;
        bool visible = hud || _open;
        var rows = new JsonArray();
        for (int i = 0; i < Entries.Count; i++)
        {
            var entry = Entries[i];
            rows.Add(new JsonObject
            {
                ["id"] = entry.Vehicle.Id,
                ["included"] = entry.Included,
                ["active"] = ReferenceEquals(entry.Vehicle, Program.ControlledVehicle),
                ["label"] = ControlPoint($"{prefix}-focus-{i}", visible),
                ["checkbox"] = ControlPoint($"{prefix}-entry-{i}", visible),
                ["remove"] = ControlPoint($"{prefix}-remove-{i}", visible),
            });
        }
        var result = new JsonObject
        {
            ["available"] = _dispatch != null,
            ["open"] = _open,
            ["enabled"] = _enabled,
            ["entryCount"] = Entries.Count,
            ["selectedCount"] = CheckedCount,
            ["cyclingPaused"] = _enabled && CheckedCount == 0,
            ["entries"] = rows,
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["following"] = Program.IsLoaded && Program.HoveredViewport.BaseCamera.Following is Vehicle vessel ? vessel.Id : null,
            ["previousBinding"] = Input.GetAssignmentString(InputAction.VesselPrevious),
            ["nextBinding"] = Input.GetAssignmentString(InputAction.VesselNext),
            ["toggle"] = ControlPoint(hud ? HudToggleId : ToggleId, visible),
            ["addCurrent"] = ControlPoint(hud ? HudAddCurrentId : WindowAddCurrentId, visible),
        };
        if (visible && ConsoleTrace.Combos.TryGetValue(hud ? HudPickerId : PickerId, out var picker)
            && picker.Frame >= ImGui.GetFrameCount() - 2)
        {
            result["picker"] = Centre(picker.Control.Min, picker.Control.Max);
            result["filterActive"] = picker.Open && picker.FilterActive;
            result["matches"] = picker.Open ? picker.Matches : null;
        }
        return result.ToJsonString();
    }

    private static JsonArray? ControlPoint(string id, bool visible) =>
        visible && ConsoleTrace.Controls.TryGetValue(id, out var rect) && rect.Visible && rect.Frame >= ImGui.GetFrameCount() - 2
            ? Centre(rect.Min, rect.Max) : null;

    private static JsonArray Centre(float2 min, float2 max)
    {
        var location = (min + max) * 0.5f - ImGui.GetMainViewport().Pos;
        return new JsonArray(location.X, location.Y);
    }
}
