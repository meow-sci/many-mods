using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace MeowSci.Ui;

/// <summary>
/// Where the window's controls are, for a test harness that works the real ones with a pointer and keys: every
/// <see cref="ConsoleUi"/> control by its id (a segment of <see cref="ConsoleUi.Tabs"/> as <c>id-index</c>, a fold as
/// <c>fold-id</c>, a repeated id as <c>id#2</c>) and every <see cref="ConsoleFilterCombo"/> with what its open popup
/// shows. Records only while <see cref="Enabled"/>; off, it costs one check a control. Rectangles are ImGui coordinates.
/// </summary>
internal static class ConsoleTrace
{
    internal readonly record struct Control(float2 Min, float2 Max, bool Visible, int Frame);

    public static bool Enabled { get; set; }

    /// <summary>The controls of the last frames (look at <see cref="Control.Frame"/>: one no longer drawn stays).</summary>
    public static Dictionary<string, Control> Controls { get; } = new();

    public static Dictionary<string, ConsoleComboTrace> Combos { get; } = new();

    /// <summary>The id of a control to scroll to the middle of its window the next time it is drawn.</summary>
    public static string? ScrollTo { get; set; }

    internal static void Record(string id, float2 min, float2 max)
    {
        int frame = ImGui.GetFrameCount();
        string key = id;
        for (int copy = 2; Controls.TryGetValue(key, out var drawn) && drawn.Frame == frame; copy++) key = id + "#" + copy;
        Controls[key] = new Control(min, max, ImGui.IsRectVisible(min, max), frame);
        if (ScrollTo != key) return;
        ScrollTo = null;
        ImGui.SetScrollFromPosY((min.Y + max.Y) * 0.5f - ImGui.GetWindowPos().Y, 0.5f);
    }

    internal static ConsoleComboTrace? BeginCombo(string id, float2 min, float2 max, string preview, bool open)
    {
        if (!Enabled) return null;
        if (!Combos.TryGetValue(id, out var trace)) Combos[id] = trace = new ConsoleComboTrace();
        trace.Begin(min, max, preview, open);
        return trace;
    }
}

/// <summary>One <see cref="ConsoleFilterCombo"/> as last drawn; see <see cref="ConsoleTrace"/>.</summary>
internal sealed class ConsoleComboTrace
{
    public int Frame, Total, Matches;
    public bool Open, FilterActive;
    public string Preview = "", FilterText = "", Highlight = "";
    public (float2 Min, float2 Max) Control, PopupRect, FilterRect, ListRect;
    public readonly List<(string Label, float2 Min, float2 Max)> Rows = new();

    internal void Begin(float2 min, float2 max, string preview, bool open)
    {
        Frame = ImGui.GetFrameCount();
        Control = (min, max);
        Preview = preview;
        Open = open;
        Rows.Clear();
    }

    internal void Filter((float2, float2) rect, bool active) => (FilterRect, FilterActive) = (rect, active);
    internal void Row(string label, float2 min, float2 max) => Rows.Add((label, min, max));
    internal void List(float2 min, float2 max) => ListRect = (min, max);

    internal void Popup(float2 min, float2 max, string filter, int total, int matches, string highlight) =>
        (PopupRect, FilterText, Total, Matches, Highlight) = ((min, max), filter, total, matches, highlight);
}
