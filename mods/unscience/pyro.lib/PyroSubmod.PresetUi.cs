using System;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.PyroLib;

/// <summary>Presets: the create form's picker, and the dialogs that save and delete one.</summary>
public sealed partial class PyroSubmod
{
    private readonly PlumePresetManager _presetManager = new();
    private readonly ConsoleFilterCombo _presetPicker = new("pyro-preset");
    private readonly PresetDialogs _dialogs = new("pyro");

    // The stashed preset carries the fields the create form doesn't show (throttle, nozzle, look) and is applied when
    // the plume is created.
    private string? _presetName;
    private PlumePreset? _pendingPreset;

    private void RenderPresetRow(string[] templates)
    {
        var names = _presetManager.GetPresetNames();
        int current = _presetName == null ? -1 : Array.IndexOf(names, _presetName);
        if (_presetPicker.Row("Preset", names, current, out int index, "Select a preset...",
                tip: "Sets the template and offsets below, and the plume's throttle, nozzle and look. Save one from a plume."))
        {
            _presetName = names[index];
            ApplyPresetToCreateForm(names[index], templates);
        }
        if (current < 0) return;
        if (ConsoleUi.Button("DELETE PRESET", ConsoleUi.ButtonColumn(2), id: "pyro-preset-delete"))
        {
            string name = names[current];
            _dialogs.AskDelete("DELETE PRESET", name, () =>
            {
                _presetManager.DeletePreset(name);
                _presetName = null;
                return null;
            });
        }
    }

    /// <summary>Loads a preset into the create form: template and offsets go into the visible
    /// fields; throttle/nozzle/look ride along in <see cref="_pendingPreset"/> until create.</summary>
    private void ApplyPresetToCreateForm(string name, string[] templates)
    {
        var preset = _presetManager.GetPreset(name);
        if (preset == null) return;

        preset.TemplateId = PlumeTemplates.NormalizeId(preset.TemplateId);
        _pendingPreset = preset;
        _pendingPosition = preset.Position;
        _pendingRotation = preset.Rotation;
        int template = Array.IndexOf(templates, preset.TemplateId);
        if (template >= 0) _pendingTemplateIndex = template;
    }

    private void AskSavePreset(PlumeEntry plume)
    {
        var preset = PlumePreset.FromPlume(plume);
        _dialogs.AskName("SAVE PLUME PRESET", "SAVE", _presetManager.PresetExists,
            name => _presetManager.SavePreset(name, preset) ? null : "Could not save the preset.");
    }
}
