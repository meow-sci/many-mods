using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.KsaAbstractions;

/// <summary>The filterable picker rows several submods share.</summary>
internal static class Pickers
{
    /// <summary>
    /// The vehicles of the current system by id. True when one was picked (<paramref name="picked"/>; null for the
    /// <paramref name="none"/> choice). A selected id that is gone is still shown, so a panel can keep waiting for it.
    /// </summary>
    public static bool VehicleRow(this ConsoleFilterCombo combo, string label, string? selectedId, out Vehicle? picked,
        string? none = null, string? tip = null, string? preview = null)
    {
        picked = null;
        var vehicles = VehicleProvider.GetAllVehicles();
        int current = selectedId == null ? -1 : vehicles.FindIndex(v => v.Id == selectedId);
        if (current < 0) preview = selectedId ?? preview ?? none ?? "Select a vessel...";
        if (!combo.Row(label, vehicles, static v => v.Id, current, out int index, preview, none, tip)) return false;
        picked = index < 0 ? null : vehicles[index];
        return true;
    }

    /// <summary>
    /// An asset id, "" meaning the first choice, <paramref name="none"/>. <paramref name="key"/> tells the rows that
    /// share this combo apart. An id that is not in <paramref name="ids"/> is still shown.
    /// </summary>
    public static bool IdRow(this ConsoleFilterCombo combo, string label, string key, string[] ids, ref string selectedId,
        string none = "Game default", string? tip = null)
    {
        string id = selectedId;
        int current = id.Length == 0 ? -1 : Array.FindIndex(ids, i => string.Equals(i, id, StringComparison.OrdinalIgnoreCase));
        ImGui.PushID(key);
        bool result = combo.Row(label, ids, current, out int index, id.Length > 0 ? id : none, none, tip);
        ImGui.PopID();
        if (result) selectedId = index < 0 ? "" : ids[index];
        return result;
    }

    /// <summary>
    /// A colour: a swatch with a free picker, and the xkcd colours by name beside it. <paramref name="name"/> is the
    /// picked name, cleared when the colour is changed by hand.
    /// </summary>
    public static bool ColorRow(this ConsoleFilterCombo combo, string label, string id, ref float4 color, ref string name,
        bool alpha = false, string? tip = null)
    {
        ConsoleUi.BeginWideRow(label);
        bool changed = ConsoleUi.ColorCell(id, ref color, ConsoleStyle.FrameHeightPx * 2f, alpha);
        if (changed) name = "";
        ConsoleUi.SameLine();
        var colors = XkcdColorHelper.GetAll();
        string selected = name;
        int current = selected.Length == 0 ? -1 : Array.FindIndex(colors, c => c.Name == selected);
        ImGui.PushID(id);
        if (combo.Draw(colors, static c => c.Name, current, out int index, "Pick by name...", swatch: static c => c.Color))
        {
            name = colors[index].Name;
            color = colors[index].Color;
            changed = true;
        }
        ImGui.PopID();
        ConsoleUi.EndWideRow(tip);
        return changed;
    }

    /// <summary>The xkcd colours by name, each with a swatch.</summary>
    public static bool XkcdRow(this ConsoleFilterCombo combo, string label, string? selectedName, out (string Name, float4 Color) picked,
        string preview = "Pick a named colour...", string? tip = null)
    {
        var colors = XkcdColorHelper.GetAll();
        int current = selectedName == null ? -1 : Array.FindIndex(colors, c => c.Name == selectedName);
        bool result = combo.Row(label, colors, static c => c.Name, current, out int index, preview, tip: tip, swatch: static c => c.Color);
        picked = result ? colors[index] : default;
        return result;
    }
}
