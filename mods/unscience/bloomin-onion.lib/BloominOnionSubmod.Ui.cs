using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.BloominOnionLib;

public sealed partial class BloominOnionSubmod
{
    private readonly ConsoleFilterCombo _bodyPicker = new("onion-body");
    private readonly ConsoleFilterCombo _presetPicker = new("onion-preset");
    private readonly ConsoleFilterCombo _meshes = new("onion-mesh");
    private readonly ConsoleFilterCombo _textures = new("onion-texture");
    private readonly ImInputString _presetName = new(64);
    private int _selectedBodyIndex;
    private string _selectedPreset = "";
    private string _statusMessage = "";
    private bool _statusIsError;

    public void RenderContent()
    {
        if (_bodies.Count == 0)
        {
            ConsoleUi.Hint("No celestial bodies found. Load a save first.");
            return;
        }

        _selectedBodyIndex = Math.Clamp(_selectedBodyIndex, 0, _bodies.Count - 1);
        RenderBodySection();
        var body = _bodies[_selectedBodyIndex];
        RenderPresetSection(body);
        RenderGeometrySection(body);
        RenderBandSection();
        RenderVolumetricsSection();
        RenderRockFieldSection();
    }

    private void RenderStatusHints()
    {
        string? error = GameSettings.ShowRings() ? null : "Planetary rings are off in the graphics settings, so nothing will show.";
        string? warning = error == null && !GameSettings.ShowRingMeshes()
            ? "Ring meshes are off in the graphics settings, so only the flat band will show." : null;
        string? assets = !_catalogReady ? "Still loading the list of assets..."
            : !_controller.Stock.IsComplete ? "The stock ring assets were not found. Pick every texture and mesh yourself." : null;
        if (error != null) ConsoleUi.Error(error);
        if (warning != null) ConsoleUi.Warning(warning);
        if (assets != null) ConsoleUi.Warning(assets);
        if (error != null || warning != null || assets != null) ConsoleUi.Gap();
    }

    private void RenderBodySection()
    {
        ConsoleUi.Section("Ring", first: true);
        RenderStatusHints();
        if (_bodyPicker.Row("Body", _bodies, BodyLabel, _selectedBodyIndex, out int picked)) _selectedBodyIndex = picked;
        var body = _bodies[_selectedBodyIndex];
        bool applied = _controller.TryGetApplied(body, out _);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button($"APPLY TO {body.Id.ToUpperInvariant()}", width, ConsoleButton.Primary, "onion-apply", _catalogReady,
                _controller.HasStockRings(body)
                    ? "Replaces this body's own ring until you remove it. Rebuilds the renderer: expect a brief hitch."
                    : "Rebuilds the renderer: expect a brief hitch."))
        {
            _editor.Name = _presetName.ToString().Trim().Length > 0 ? _presetName.ToString().Trim() : _editor.Name;
            bool ok = _controller.Apply(body, _editor, out var message);
            SetStatus(message, !ok);
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button($"REMOVE FROM {body.Id.ToUpperInvariant()}", width, ConsoleButton.Danger, "onion-remove", applied))
        {
            bool ok = _controller.Remove(body, out var message);
            SetStatus(message, !ok);
        }
        if (ConsoleUi.Button("RESCAN ASSETS", width, id: "onion-rescan",
                tip: $"{_controller.Catalog.MeshIds.Length} meshes and {_controller.Catalog.TextureIds.Length} textures found."))
        {
            RescanAssets();
            SetStatus("asset catalog rescanned", false);
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REMOVE ALL", width, ConsoleButton.Danger, "onion-remove-all", _controller.Applied.Count > 0))
        {
            bool ok = _controller.RemoveAll(out var message);
            SetStatus(message, !ok);
        }
        ConsoleUi.Message(_statusMessage, _statusIsError);
        RenderAppliedRings();
    }

    private void RenderPresetSection(Celestial body)
    {
        ConsoleUi.Section("Start from");
        int current = Array.FindIndex(_presets.Names, n => string.Equals(n, _selectedPreset, StringComparison.OrdinalIgnoreCase));
        if (_presetPicker.Row("Preset", _presets.Names, current, out int picked, _presets.Names.Length == 0 ? "None saved yet" : "Select a preset..."))
        {
            _selectedPreset = _presets.Names[picked];
            _presetName.Value16 = _selectedPreset;
        }
        ConsoleUi.TextRow("Ring name", "onion-name", _presetName, hint: "name to save as");
        ConsoleUi.Gap();

        string name = _presetName.ToString().Trim();
        bool hasPreset = _selectedPreset.Length > 0 && _presets.Exists(_selectedPreset);
        float width = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("LOAD PRESET", width, id: "onion-load", enabled: hasPreset))
        {
            var loaded = _presets.Get(_selectedPreset);
            if (loaded != null)
            {
                _editor = loaded;
                _presetName.Value16 = loaded.Name;
                SetStatus($"loaded preset '{loaded.Name}' into the editor", false);
            }
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("SAVE PRESET", width, id: "onion-save", enabled: name.Length > 0))
        {
            _editor.Name = name;
            _presets.Save(name, _editor);
            _selectedPreset = name;
            SetStatus($"saved preset '{name}' to {_presets.FilePath}", false);
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DELETE PRESET", width, ConsoleButton.Danger, "onion-delete", hasPreset))
        {
            _presets.Delete(_selectedPreset);
            SetStatus($"deleted preset '{_selectedPreset}'", false);
            _selectedPreset = "";
        }

        if (ConsoleUi.Button("NEW RING", width, id: "onion-new", tip: "Starts over with a painted ring like Saturn's."))
        {
            _editor = RingDefinition.CreateDefault();
            SetStatus("editor reset to a Saturn-like painted ring", false);
        }
        var stock = body.BodyTemplate?.RingsReference;
        bool isApplied = _controller.TryGetApplied(body, out var applied);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("COPY STOCK RING", width, id: "onion-copy", enabled: stock != null && !isApplied,
                tip: $"Starts from {body.Id}'s own ring."))
        {
            _editor = RingDefinitionSerializer.FromReference($"{body.Id} ring", stock!);
            _presetName.Value16 = _editor.Name;
            SetStatus($"editor now mirrors {body.Id}'s stock ring (texture mode)", false);
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("EDIT APPLIED", width, id: "onion-edit-applied", enabled: isApplied,
                tip: $"Starts from the ring {body.Id} has now."))
        {
            _editor = applied!.Definition.Clone();
            _presetName.Value16 = _editor.Name;
            SetStatus($"editor now holds the ring applied to {body.Id}", false);
        }
    }

    private static readonly string[] SelectButton = { "SELECT" };

    private void RenderAppliedRings()
    {
        if (_controller.Applied.Count == 0) return;
        ConsoleUi.Section("Applied rings");
        int row = 0;
        foreach (var applied in _controller.Applied)
        {
            ImGui.PushID(row++);
            if (ConsoleUi.ActionRow(applied.BodyId,
                    $"{applied.Definition.Name}, {applied.Definition.InnerRadiusKm:N0} to {applied.Definition.OuterRadiusKm:N0} km",
                    "onion-applied", SelectButton) == 0)
                _selectedBodyIndex = Math.Max(0, _bodies.FindIndex(b => ReferenceEquals(b, applied.Celestial)));
            ImGui.PopID();
        }
    }

    private string BodyLabel(Celestial body)
    {
        if (_controller.TryGetApplied(body, out var applied)) return $"{body.Id} (custom: {applied.Definition.Name})";
        if (_controller.HasStockRings(body)) return $"{body.Id} (stock rings)";
        return body.Id;
    }

    private void SetStatus(string message, bool isError)
    {
        _statusMessage = message;
        _statusIsError = isError;
    }
}
