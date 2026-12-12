using System;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.WarPaintLib;

public sealed partial class WarPaintSubmod
{
    private void RenderPresetColors()
    {
        ConsoleUi.Section("Colours");
        if (_editor.SelectedName == null)
        {
            ConsoleUi.Hint("Pick a preset, or make a new one, to change its colours.");
            return;
        }
        ConsoleUi.Color4Row("All materials", "wp-brush", ref _brushColor);
        if (ConsoleUi.Button("APPLY TO ALL MATERIALS", ConsoleUi.ButtonColumn(2), id: "wp-brush-apply"))
        {
            _editor.Draft.Tint = _brushColor;
            foreach (var material in _editor.Draft.Materials) material.Color = _brushColor;
            PreviewChanges();
        }
        ConsoleUi.Gap();

        var materials = _editor.Draft.Materials;
        if (materials.Count == 0)
        {
            ConsoleUi.Hint("The single materials show when a kitten is on EVA.");
            return;
        }
        ConsoleUi.TextField("wp-material-filter", _materialFilter, hint: "Filter materials...");
        ConsoleUi.Gap();
        string filter = _materialFilter.ToString().Trim();
        bool any = false;
        for (int i = 0; i < materials.Count; i++)
        {
            var material = materials[i];
            if (!material.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                && !material.Source.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            any = true;
            ImGui.PushID(i);
            var color = material.Color;
            if (ConsoleUi.Color4Row(material.Name, "wp-color", ref color, $"{material.Name}\n{material.Source}, material {material.Slot + 1}"))
            {
                material.Color = color;
                PreviewChanges();
            }
            ImGui.PopID();
        }
        if (!any) ConsoleUi.Hint("No matches");
    }

    private void RenderActivePaints()
    {
        var paints = _service.GetActivePaints();
        ConsoleUi.Section($"Painted kittens ({paints.Count})");
        if (paints.Count == 0) ConsoleUi.Hint("No kitten is painted.");
        foreach (var paint in paints)
        {
            ImGui.PushID(paint.VehicleId);
            if (ConsoleUi.ActionRow(paint.VehicleId, paint.PresetName, "wp-paint", RemoveButton, danger: true) == 0)
            {
                if (_service.Unset(paint.Kitten)) LogStatus($"Removed paint from '{paint.VehicleId}'.");
                else LogStatus(_service.LastError ?? "Could not remove kitten paint.", true);
            }
            ImGui.PopID();
        }
    }

    private static readonly string[] RemoveButton = { "REMOVE" };
}
