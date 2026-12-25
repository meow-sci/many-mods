using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>What a test run needs to work the window with a pointer; see <see cref="AgentCommands"/>.</summary>
internal static class WindowCommands
{
    [AgentCommand("home2.window", Summary = "Opens or closes the mod's window and sets its pickers, without pressing anything. Returns what it shows and where its "
        + "controls are: controls by id, x and y (the middle, in ui.pointer coordinates) and visible (inside the window's clip). They are recorded from the first call on, so "
        + "call it, wait three frames and call it again before a ui.pointer. last is the outcome of the last button.",
        Params = ["visible:bool - default true", "tab:string - Inside, Docks, Elevators, Lights, Drum, Balance or Warp", "what:string - id from home2.places", "where:string - id from home2.places",
            "end:string - A or B", "angleDeg:number", "floating:bool", "select:string - vehicle id in the list", "popWho:string - one, nearKitten or all", "popHeight:number - m",
            "popSideways:number - m/s", "around:string - body to launch round", "altitudeKm:number", "launchRpm:number", "rpm:number - the new spin", "ramp:number - simulated seconds to get there",
            "testTonnes:number", "testX:number - m", "testAngleDeg:number",
            "scrollTo:string - bring this control into view", "record:bool - default true"])]
    internal static string Window(string parameters)
    {
        using JsonDocument p = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        JsonElement e = p.RootElement;
        Home2Window window = Mod.Window ?? throw new InvalidOperationException("the mod has no window: " + Mod.StartupError);
        ConsoleTrace.Enabled = Flag(e, "record") ?? true;
        if (Text(e, "tab") is { } tab)
            window.Tab = Array.FindIndex(Home2Window.TabNames, t => t.Equals(tab, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i
                ? i : throw new ArgumentException($"tab: one of {string.Join(", ", Home2Window.TabNames)}");
        if (Mod.Spawns is { } list)
        {
            if (Text(e, "what") is { } what) window.What = list.Items.ToList().IndexOf(list.Item(what));
            if (Text(e, "where") is { } where) window.SetPlace(list.Anchors.ToList().IndexOf(list.Anchor(where)));
        }
        if (Text(e, "end") is { } end) window.End = Enum.Parse<EndId>(end, ignoreCase: true);
        window.AngleDeg = Number(e, "angleDeg") ?? window.AngleDeg;
        window.Floating = Flag(e, "floating") ?? window.Floating;
        window.Selected = Text(e, "select") ?? window.Selected;
        if (Text(e, "popWho") is { } who) window.PopWhom = (int)Enum.Parse<PopUpTarget>(who, ignoreCase: true);
        window.PopHeightM = Number(e, "popHeight") ?? window.PopHeightM;
        window.PopSidewaysMps = Number(e, "popSideways") ?? window.PopSidewaysMps;
        window.Around = Text(e, "around") ?? window.Around;
        window.AltitudeKm = Number(e, "altitudeKm") ?? window.AltitudeKm;
        window.LaunchRpm = Number(e, "launchRpm") ?? window.LaunchRpm;
        window.TargetRpm = Number(e, "rpm") ?? window.TargetRpm;
        window.RampSeconds = Number(e, "ramp") ?? window.RampSeconds;
        window.TestTonnes = Number(e, "testTonnes") ?? window.TestTonnes;
        window.TestX = Number(e, "testX") ?? window.TestX;
        window.TestAngleDeg = Number(e, "testAngleDeg") ?? window.TestAngleDeg;
        if (Text(e, "scrollTo") is { } scrollTo) ConsoleTrace.ScrollTo = scrollTo;
        window.Show(Flag(e, "visible") ?? true);

        Status status = StatusFeed.Now;
        return new JsonObject
        {
            ["visible"] = window.Visible,
            ["drawnFrames"] = window.DrawnFrames,
            ["tab"] = Home2Window.TabNames[window.Tab],
            ["end"] = window.End.ToString(),
            ["selected"] = window.Selected,
            ["last"] = WindowActions.Last is { } last ? new JsonObject { ["text"] = last.Text, ["error"] = last.IsError, ["section"] = last.Section, ["flash"] = last.Flash } : null,
            ["drum"] = status.Current?.Id,
            ["drums"] = status.Drums.Count,
            ["spin"] = status.Current?.Spin,
            ["floorG"] = status.Current?.FloorG,
            ["axis"] = status.Current?.Axis,
            ["parked"] = status.Parked,
            ["resting"] = status.Resting,
            ["awake"] = status.Awake,
            ["requested"] = status.Warp.Requested,
            ["achieved"] = status.Warp.Achieved,
            ["limit"] = status.Warp.Limit,
            ["bodies"] = new JsonArray(status.Bodies.Select(b => (JsonNode)new JsonObject { ["id"] = b.Id, ["state"] = b.State, ["feltG"] = b.FeltG, ["slip"] = b.Slip }).ToArray()),
            ["controls"] = Controls(),
        }.ToJsonString();
    }

    private static JsonObject Controls()
    {
        int frame = ImGui.GetFrameCount();
        var origin = ImGui.GetMainViewport().Pos;
        var controls = new JsonObject();
        foreach (var (id, c) in ConsoleTrace.Controls)
            if (c.Frame >= frame - 2)
                controls[id] = new JsonObject
                {
                    ["x"] = Math.Round((c.Min.X + c.Max.X) * 0.5f - origin.X, 1),
                    ["y"] = Math.Round((c.Min.Y + c.Max.Y) * 0.5f - origin.Y, 1),
                    ["visible"] = c.Visible,
                };
        return controls;
    }

    private static string? Text(JsonElement p, string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static float? Number(JsonElement p, string name) => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : null;

    private static bool? Flag(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}
