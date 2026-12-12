using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.HumbleArteestLib;

/// <summary>
/// The two paint target lists: individual part instances, and part types (templates).
/// Split from <see cref="VehiclePaintSubmod"/> to keep each file readable.
/// </summary>
public sealed partial class VehiclePaintSubmod
{
    private SortedDictionary<string, int> _typeCounts = new();

    // What the filters let through, rebuilt each frame the list is drawn.
    private readonly List<int> _shownParts = new();
    private readonly List<string> _shownTypes = new();

    // ---- Parts tab: one row per part instance ----

    private void RenderParts()
    {
        if (CurrentGroup == null)
        {
            ConsoleUi.Hint("No vessel or editor part to paint.");
            return;
        }
        if (_groupCombo.Row("Vessel", _groups, static g => g.Label, _groupIndex, out int picked)) _groupIndex = picked;
        var group = CurrentGroup!;

        _shownParts.Clear();
        string filter = _partFilter.ToString().Trim();
        for (int i = 0; i < group.Parts.Count; i++)
            if (group.PartLabels[i].Contains(filter, StringComparison.OrdinalIgnoreCase)) _shownParts.Add(i);

        switch (ListHeader("vp-part", _partFilter, "Filter parts...", _shownParts.Count))
        {
            case 0: foreach (int i in _shownParts) VehiclePaint.SetPart(group.Parts[i], _brush); break;
            case 1: foreach (int i in _shownParts) VehiclePaint.ClearPart(group.Parts[i]); break;
        }

        List(_shownParts.Count, row =>
        {
            var part = group.Parts[_shownParts[row]];
            bool painted = VehiclePaint.TryGetPartColor(part, out var color);
            if (!PaintRow(group.PartLabels[_shownParts[row]], "", ref painted, ref color)) return;
            if (painted) VehiclePaint.SetPart(part, color);
            else VehiclePaint.ClearPart(part);
        });
    }

    // ---- Part types tab: one row per part template, applies to every instance ----

    private void RenderTypes()
    {
        if (_typeCounts.Count == 0)
        {
            ConsoleUi.Hint("No parts in range. Load a vessel or open the editor.");
            return;
        }

        _shownTypes.Clear();
        string filter = _typeFilter.ToString().Trim();
        foreach (string id in _typeCounts.Keys)
            if (id.Contains(filter, StringComparison.OrdinalIgnoreCase)) _shownTypes.Add(id);

        switch (ListHeader("vp-type", _typeFilter, "Filter part types...", _shownTypes.Count))
        {
            case 0: foreach (string id in _shownTypes) VehiclePaint.SetTemplate(id, _brush); break;
            case 1: foreach (string id in _shownTypes) VehiclePaint.ClearTemplate(id); break;
        }

        List(_shownTypes.Count, row =>
        {
            string id = _shownTypes[row];
            bool painted = VehiclePaint.TryGetTemplateColor(id, out var color);
            if (!PaintRow(id, $" ({_typeCounts[id]})", ref painted, ref color)) return;
            if (painted) VehiclePaint.SetTemplate(id, color);
            else VehiclePaint.ClearTemplate(id);
        });
    }

    // ---- Shared by both lists ----

    /// <summary>The filter and the buttons for everything it lets through: 0 paint, 1 clear, -1 neither.</summary>
    private static int ListHeader(string id, ImInputString filter, string hint, int shown)
    {
        int pressed = -1;
        float column = ConsoleUi.ButtonColumn(2);
        ConsoleUi.TextField(id + "-filter", filter, hint: hint);
        if (ConsoleUi.Button($"PAINT SHOWN ({shown})", column, id: id + "-paint", enabled: shown > 0)) pressed = 0;
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("CLEAR SHOWN", column, id: id + "-clear", enabled: shown > 0)) pressed = 1;
        ConsoleUi.Gap();
        if (shown == 0) ConsoleUi.Hint("No matches");
        return pressed;
    }

    /// <summary>Draws only the rows on screen: big vessels have hundreds of parts.</summary>
    private static void List(int count, Action<int> draw)
    {
        ImGuiListClipper clipper = default;
        clipper.Begin(count);
        while (clipper.Step())
            for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                ImGui.PushID(i);
                draw(i);
                ImGui.PopID();
            }
        clipper.End();
    }

    /// <summary>A name with its colour swatch and an ON/OFF switch. Picking a colour switches it on.</summary>
    private bool PaintRow(string name, string note, ref bool painted, ref float3 color)
    {
        if (!painted) color = _brush;
        // The swatch sits just left of the switch, so long part names keep most of the row.
        float gap = ImGui.GetStyle().ItemSpacing.X, swatch = ConsoleStyle.FrameHeightPx * 2f, control = ConsoleStyle.FrameHeightPx * 3f;
        float full = ConsoleUi.FullWidth, left = full - control - gap - swatch;
        float names = left - gap - ConsoleWidgets.RowLabelInsetPx - ImGui.CalcTextSize(note).X;
        var start = ImGui.GetCursorScreenPos();
        ConsoleUi.BeginWideRow(ConsoleUi.Fit(name, names) + note);
        ImGui.SetCursorScreenPos(start + new float2(left, 0f));
        var picked = new float4(color.X, color.Y, color.Z, 1f);
        bool changed = ConsoleUi.ColorCell("vp-color", ref picked, swatch, alpha: false);
        if (changed)
        {
            color = new float3(picked.X, picked.Y, picked.Z);
            painted = true;
        }
        ConsoleUi.SameLine();
        changed |= ConsoleWidgets.Checkbox("vp-on", ref painted, pending: false);
        ConsoleUi.EndWideRow(name);
        return changed;
    }
}
