using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.PreGame;

internal static partial class QuickVesselSwitch
{
    [AgentCommand("pregame.quickSwitch",
        Summary = "Quick Vessel Switch window state and live control positions. Can send the native bracket key events.",
        Params = ["open:bool - show or hide the window", "key:string - left or right bracket in KSA's input path"])]
    internal static string Inspect(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var input = document.RootElement;
        if (input.TryGetProperty("open", out var open) && (open.ValueKind == JsonValueKind.True || open.ValueKind == JsonValueKind.False))
        {
            _open = _dispatch != null && open.GetBoolean();
            ConsoleTrace.Enabled = _open;
        }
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
        var rows = new JsonArray();
        for (int i = 0; i < Entries.Count; i++)
        {
            var entry = Entries[i];
            rows.Add(new JsonObject
            {
                ["id"] = entry.Vehicle.Id,
                ["included"] = entry.Included,
                ["label"] = ControlPoint($"quick-vessel-switch-focus-{i}"),
                ["checkbox"] = ControlPoint($"quick-vessel-switch-entry-{i}"),
                ["remove"] = ControlPoint($"quick-vessel-switch-remove-{i}"),
            });
        }
        var result = new JsonObject
        {
            ["available"] = _dispatch != null,
            ["open"] = _open,
            ["enabled"] = _enabled,
            ["entryCount"] = Entries.Count,
            ["entries"] = rows,
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["following"] = Program.IsLoaded && Program.HoveredViewport.BaseCamera.Following is Vehicle vessel ? vessel.Id : null,
            ["toggle"] = ControlPoint(ToggleId),
        };
        if (_open && ConsoleTrace.Combos.TryGetValue(PickerId, out var picker))
        {
            result["picker"] = Centre(picker.Control.Min, picker.Control.Max);
            result["filterActive"] = picker.Open && picker.FilterActive;
            result["matches"] = picker.Open ? picker.Matches : null;
        }
        return result.ToJsonString();
    }

    private static JsonArray? ControlPoint(string id) =>
        _open && ConsoleTrace.Controls.TryGetValue(id, out var rect) && rect.Visible && rect.Frame >= ImGui.GetFrameCount() - 2
            ? Centre(rect.Min, rect.Max) : null;

    private static JsonArray Centre(float2 min, float2 max)
    {
        var location = (min + max) * 0.5f - ImGui.GetMainViewport().Pos;
        return new JsonArray(location.X, location.Y);
    }
}
