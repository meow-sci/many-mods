using System;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.Ui;

namespace MeowSci.Unscience;

internal static partial class AgentCommands
{
    [AgentCommand("unscience.ui",
        Summary = "The controls the suite's windows drew in the last frames (shared/ConsoleUi's ConsoleTrace), for ui.pointer and ui.keys to work the real ones. controls: by id, x and y (the middle, in ui.pointer coordinates) and visible (inside its window's clip). combos: every filterable dropdown by id with x, y, preview, open and, open, its filter (x, y, text, active: the keyboard is in it), total, matches, highlight, rows (label, x, y, visible), popup and list rectangles (x, y, width, height), inside (the popup is wholly inside the main viewport) and covers (the popup is at least as wide as its box). Recording starts with the first call, so call it once, wait two frames, and call it again.",
        Params = ["find:string - only ids containing this", "scrollTo:string - scroll this control to the middle of its window when next drawn",
            "off:bool - stop recording"])]
    internal static string Ui(string parameters)
    {
        var args = Parse(parameters);
        ConsoleTrace.Enabled = Bool(args, "off") != true;
        if (Text(args, "scrollTo") is { } scrollTo) ConsoleTrace.ScrollTo = scrollTo;
        string find = Text(args, "find") ?? "";
        int frame = ImGui.GetFrameCount();
        var viewport = ImGui.GetMainViewport();
        float2 origin = viewport.Pos;
        bool Recent(int drawn) => drawn >= frame - 2;
        bool Wanted(string id) => id.Contains(find, StringComparison.OrdinalIgnoreCase);

        JsonObject Point((float2 Min, float2 Max) r) => new()
        {
            ["x"] = Math.Round((r.Min.X + r.Max.X) * 0.5f - origin.X, 1),
            ["y"] = Math.Round((r.Min.Y + r.Max.Y) * 0.5f - origin.Y, 1),
        };
        JsonObject Box((float2 Min, float2 Max) r) => new()
        {
            ["x"] = Math.Round(r.Min.X - origin.X, 1),
            ["y"] = Math.Round(r.Min.Y - origin.Y, 1),
            ["width"] = Math.Round(r.Max.X - r.Min.X, 1),
            ["height"] = Math.Round(r.Max.Y - r.Min.Y, 1),
        };

        var controls = new JsonObject();
        foreach (var (id, control) in ConsoleTrace.Controls)
        {
            if (!Recent(control.Frame) || !Wanted(id)) continue;
            var point = Point((control.Min, control.Max));
            point["visible"] = control.Visible;
            controls[id] = point;
        }

        var combos = new JsonObject();
        foreach (var (id, combo) in ConsoleTrace.Combos)
        {
            if (!Recent(combo.Frame) || !Wanted(id)) continue;
            var entry = Point(combo.Control);
            entry["preview"] = combo.Preview;
            entry["open"] = combo.Open;
            if (combo.Open)
            {
                var filter = Point(combo.FilterRect);
                filter["text"] = combo.FilterText;
                filter["active"] = combo.FilterActive;
                entry["filter"] = filter;
                entry["total"] = combo.Total;
                entry["matches"] = combo.Matches;
                entry["highlight"] = combo.Highlight;
                entry["popup"] = Box(combo.PopupRect);
                entry["list"] = Box(combo.ListRect);
                var (min, max) = combo.PopupRect;
                entry["inside"] = min.X >= viewport.Pos.X - 1f && min.Y >= viewport.Pos.Y - 1f
                    && max.X <= viewport.Pos.X + viewport.Size.X + 1f && max.Y <= viewport.Pos.Y + viewport.Size.Y + 1f;
                entry["covers"] = max.X - min.X >= combo.Control.Max.X - combo.Control.Min.X - 1f;
                entry["rows"] = new JsonArray(combo.Rows.Select(row =>
                {
                    var item = Point((row.Min, row.Max));
                    item["label"] = row.Label;
                    float middle = (row.Min.Y + row.Max.Y) * 0.5f;
                    item["visible"] = middle > combo.ListRect.Min.Y && middle < combo.ListRect.Max.Y;
                    return (JsonNode)item;
                }).ToArray());
            }
            combos[id] = entry;
        }

        return new JsonObject { ["recording"] = ConsoleTrace.Enabled, ["controls"] = controls, ["combos"] = combos }.ToJsonString();
    }
}
