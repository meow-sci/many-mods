using System.Collections.Generic;
using MeowSci.Ui;

namespace MeowSci.WarPaintLib;

public sealed partial class WarPaintSubmod
{
    private void RenderPresets()
    {
        ConsoleUi.Section("Preset", first: true);
        var names = _service.Presets.Names;
        bool selected = _editor.SelectedName != null;
        if (_presetPicker.Row("Preset", names, CurrentPreset(names), out int picked, none: "None"))
            SelectPreset(picked < 0 ? null : names[picked]);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("NEW...", width, id: "wp-new")) AskNewPreset();
        ConsoleUi.SameLine();
        // Lit only while there is something to save.
        if (ConsoleUi.Button("SAVE CHANGES", width, _editor.HasChanges ? ConsoleButton.Primary : ConsoleButton.Normal, "wp-save", _editor.HasChanges))
        {
            if (_editor.Save()) LogStatus($"Saved '{_editor.SelectedName}'.");
            else LogStatus(_editor.LastError ?? "Could not save all preset changes.", true);
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DELETE...", width, ConsoleButton.Danger, "wp-delete", selected)) AskDeletePreset();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("APPLY TO KITTENS...", ConsoleUi.FullWidth, ConsoleButton.Primary, "wp-apply", selected)) AskApply();
    }

    private int CurrentPreset(IReadOnlyList<string> names)
    {
        for (int i = 0; i < names.Count; i++)
            if (names[i] == _editor.SelectedName) return i;
        return -1;
    }
}
