using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.GraffitiLib;

/// <summary>Main panel: decal library + import, placement settings, arm button, placed-decals list.</summary>
public sealed partial class GraffitiSubmod
{
    private string[] _libraryNames = Array.Empty<string>();
    private int _selectedLibraryIndex = -1;
    private readonly ConsoleFilterCombo _decalPicker = new("graffiti-picture");
    private string _lastError = "";

    // Placement settings applied to the next placed decal.
    private float _width = 1f;
    private float _height = 1f;
    private float _depth; // 0 = auto (scales with the decal's larger side)
    private float _rollDeg;
    private float _range = 2000f;
    private float _alpha = 1f;
    private float _brightness = 1f;
    // Global render setting mirrored into MaxViewDistanceMetres on change.
    private float _maxDrawDistance = 50_000f;

    // Placed-list multi-select state.
    private readonly HashSet<int> _selectedIds = new();
    private int _lastClickedRow = -1;

    public void RenderContent()
    {
        RenderDecalSection();
        RenderSettings();
        RenderPlacedList();
    }

    private void RenderDecalSection()
    {
        ConsoleUi.Section("Place a decal", first: true);
        if (_decalPicker.Row("Picture", _libraryNames, _selectedLibraryIndex, out int picked,
                _libraryNames.Length == 0 ? "Import a PNG first" : "Select a picture..."))
            _selectedLibraryIndex = picked;
        ConsoleUi.DragRow("Width", "graffiti-width", ref _width, 0.01f, 1000f, 0.01f, 2, " m");
        ConsoleUi.DragRow("Height", "graffiti-height", ref _height, 0.01f, 1000f, 0.01f, 2, " m");
        ConsoleUi.DragRow("Roll", "graffiti-roll", ref _rollDeg, -180f, 180f, 0.25f, 1, " deg");
        ConsoleUi.Gap();

        bool hasSelection = _selectedLibraryIndex >= 0 && _selectedLibraryIndex < _libraryNames.Length;
        if (_armed)
        {
            ConsoleUi.Warning($"Click in the world to place '{_armedDecalName}'.");
            ConsoleUi.Gap();
            if (ConsoleUi.Button("CANCEL", ConsoleUi.FullWidth, ConsoleButton.Danger, "graffiti-cancel", tip: "Esc does the same."))
                Disarm("Placement cancelled.");
        }
        else if (ConsoleUi.Button("PLACE WHERE I CLICK", ConsoleUi.FullWidth, ConsoleButton.Primary, "graffiti-place",
                     hasSelection && !Program.EditorFlag && !_gpuFailed, "On a vessel, a parachute or the ground."))
            Arm(_libraryNames[_selectedLibraryIndex]);

        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("IMPORT PNG...", width, id: "graffiti-import")) _fileBrowser.Open();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RESCAN PNGS", width, id: "graffiti-rescan", tip: PngLibrary.PngsDir)) RefreshLibrary();
        if (Program.EditorFlag)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint("Leave the vehicle editor to place decals.");
        }
        ConsoleUi.Message(_placeStatus, _placeStatusIsError);
        ConsoleUi.Message(_lastError, true);
    }

    private void RenderSettings()
    {
        if (!ConsoleUi.Fold("More settings", "graffiti-settings")) return;
        ConsoleUi.PercentRow("Opacity", "graffiti-alpha", ref _alpha);
        ConsoleUi.DragRow("Brightness", "graffiti-brightness", ref _brightness, 0.01f, 8f, 0.01f, 2, " x");
        ConsoleUi.DragFloatRow("Depth", "graffiti-depth", ref _depth, 0f, 100f, 0.01f, "%.2f",
            _depth > 0f ? ConsoleUi.Number(_depth, 2, " m") : "auto",
            "How far the picture goes through the surface. 0 is half its larger side. Raise it when a big decal is cropped, lower it when it shows on the far side.");
        ConsoleUi.DragRow("Place within", "graffiti-range", ref _range, 10f, 100000f, 10f, 0, " m");
        ConsoleUi.Gap();
        ConsoleUi.Hint("For every decal:");
        ConsoleUi.Gap();
        if (ConsoleUi.DragRow("Draw distance", "graffiti-draw-distance", ref _maxDrawDistance, 1000f, 10_000_000f, 500f, 0, " m"))
            MaxViewDistanceMetres = _maxDrawDistance;
        ConsoleUi.CheckboxRow("Show their boxes", "graffiti-debug", ref DebugBox, "A magenta checker instead of the picture.");
    }

    // ---- placed list ----

    private void RenderPlacedList()
    {
        // Drop selections whose decals are gone (e.g. removed via the public API).
        _selectedIds.RemoveWhere(id => _decals.All(d => d.Id != id));
        ConsoleUi.Section("Placed decals");
        if (_decals.Count == 0)
        {
            ConsoleUi.Hint("None yet.");
            return;
        }

        float rowH = ImGui.GetTextLineHeightWithSpacing();
        float listH = rowH * Math.Min(_decals.Count, 10) + ImGui.GetStyle().FramePadding.Y * 2f;
        if (ImGui.BeginListBox("##graffiti-list", new float2(ConsoleUi.FullWidth, listH)))
        {
            for (int i = 0; i < _decals.Count; i++)
                RenderListRow(i, _decals[i]);
            ImGui.EndListBox();
        }
        ConsoleUi.Hint("Ctrl+click selects more, Shift+click selects a range.");

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button($"DELETE SELECTED ({_selectedIds.Count})", width, ConsoleButton.Danger, "graffiti-delete", _selectedIds.Count > 0))
        {
            RemoveDecals(_decals.Where(d => _selectedIds.Contains(d.Id)).ToList());
            _selectedIds.Clear();
            _lastClickedRow = -1;
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("DELETE ALL", width, ConsoleButton.Danger, "graffiti-clear"))
        {
            ClearDecals();
            _selectedIds.Clear();
            _lastClickedRow = -1;
        }
    }

    private void RenderListRow(int row, DecalEntry entry)
    {
        string suffix = entry.Live
            ? ""
            : entry.TextureState != DecalTextureState.Ready
                ? ", picture missing"
                : ", its surface is gone";
        string label = $"#{entry.Id}  {entry.ImageName} on {DescribeTarget(entry)}{suffix}"
                       + $"##graffiti_row_{entry.Id}";

        bool selected = _selectedIds.Contains(entry.Id);
        if (!ImGui.Selectable(label, selected))
            return;

        var io = ImGui.GetIO();
        if (io.KeyCtrl || io.KeySuper)
        {
            // Toggle just this row.
            if (!_selectedIds.Add(entry.Id))
                _selectedIds.Remove(entry.Id);
        }
        else if (io.KeyShift && _lastClickedRow >= 0 && _lastClickedRow < _decals.Count)
        {
            // Select the contiguous range from the last plain click to here.
            _selectedIds.Clear();
            var (from, to) = row < _lastClickedRow ? (row, _lastClickedRow) : (_lastClickedRow, row);
            for (int i = from; i <= to; i++)
                _selectedIds.Add(_decals[i].Id);
            return; // keep _lastClickedRow as the range pivot
        }
        else
        {
            _selectedIds.Clear();
            _selectedIds.Add(entry.Id);
        }
        _lastClickedRow = row;
    }
}
