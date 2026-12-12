using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.WarPaintLib;

public sealed partial class WarPaintSubmod
{
    private void AskNewPreset()
    {
        _presetName.Clear();
        _dialog.Open("NEW WAR PAINT PRESET", "CREATE", () => _dialog.NameField(_presetName), () =>
        {
            string name = _presetName.ToString().Trim();
            if (name.Length == 0) return "Give it a name.";
            if (name.Length > 128) return "Use at most 128 characters.";
            if (_service.Presets.Names.Contains(name)) return "That name is already used.";
            if (!_editor.Create(name)) return _editor.LastError ?? "Could not create the preset.";
            _brushColor = _editor.Draft.Tint;
            _nextMaterialDiscoveryAt = 0;
            _materialFilter.Clear();
            _lastPreviewError = null;
            LogStatus($"Created '{name}'.");
            return null;
        });
    }

    private void AskDeletePreset()
    {
        string? name = _editor.SelectedName;
        _dialog.Open("DELETE WAR PAINT PRESET", "DELETE", () =>
        {
            int count = _service.GetActivePaints().Count(p => p.PresetName == name);
            ImGui.TextWrapped($"Delete '{name ?? ""}'?");
            if (count > 0) ConsoleUi.Hint(count == 1 ? "The kitten wearing it loses its paint." : $"The {count} kittens wearing it lose their paint.");
        }, () =>
        {
            if (!_editor.Delete()) return _editor.LastError ?? "Could not delete the preset.";
            _lastPreviewError = null;
            LogStatus($"Deleted '{name}' and removed its kitten paint.");
            return null;
        }, ConsoleButton.Danger);
    }

    private void AskApply()
    {
        _applySelection.Clear();
        _dialog.Open("APPLY TO KITTENS", "APPLY", () =>
        {
            var kittens = WarPaintService.VehicleKittens().ToArray();
            _applySelection.IntersectWith(kittens);
            if (kittens.Length == 0)
            {
                ConsoleUi.Hint("No kitten is on EVA.");
                return;
            }
            foreach (var kitten in kittens)
            {
                ImGui.PushID(kitten.Id);
                bool selected = _applySelection.Contains(kitten);
                if (ConsoleUi.CheckboxRow(kitten.Id, "wp-kitten", ref selected))
                {
                    if (selected) _applySelection.Add(kitten);
                    else _applySelection.Remove(kitten);
                }
                ImGui.PopID();
            }
            ConsoleUi.Gap();
            if (ConsoleUi.Button("SELECT ALL", ConsoleUi.ButtonColumn(2), id: "wp-select-all")) _applySelection.UnionWith(kittens);
        }, () =>
        {
            var errors = new List<string>();
            int applied = 0;
            foreach (var kitten in _applySelection.ToArray())
            {
                if (_service.Apply(kitten, _editor.Draft, _editor.SelectedName) == null) errors.Add($"{kitten.Id}: {_service.LastError}");
                else { applied++; _applySelection.Remove(kitten); }
            }
            if (errors.Count > 0) return string.Join("\n", errors);
            LogStatus($"Applied '{_editor.SelectedName}' to {applied} kitten(s).");
            return null;
        }, ready: () => _editor.SelectedName != null && _applySelection.Count > 0);
    }
}
