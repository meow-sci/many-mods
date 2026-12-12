using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.HumbleArteestLib;

/// <summary>
/// ISubmod implementation for the Engine Emissive feature.
/// Its panel overrides the Temperature and TFI (thin-film interference) of dynamic engine parts.
/// </summary>
public sealed partial class EngineEmissiveSubmod : ISubmod
{
    public string Name => "Engine Emissive";
    public string Tooltip => "Sets how hot engines look, running or not.";

    // Active toggle
    private bool _active;

    // Global controls
    private float _globalTemp;
    private float _globalTfi;
    private bool _applyToAll = true;

    // Per-engine entries
    private List<EngineEntry> _entries = new();
    private readonly ImInputString _engineFilter = new(64);

    public void Initialize() { }
    public void Update(double dt) { }

    private static readonly string[] ScopeNames = { "ALL ENGINES", "CHOSEN ENGINES" };

    public void RenderContent()
    {
        if (ConsoleUi.CheckboxRow("Override engine glow", "ee-active", ref _active) && !_active)
            EngineEmissive.Cleanup();
        if (!_active)
        {
            ConsoleUi.Hint("Engines glow with their own heat.");
            return;
        }

        RenderControls();
        if (!_applyToAll) RenderEngines();
    }

    public void Dispose()
    {
        EngineEmissive.Cleanup();
    }

    // ---- Controls ----

    private void RenderControls()
    {
        int scope = _applyToAll ? 0 : 1;
        if (ConsoleUi.ChoiceRow("Apply to", "ee-scope", ScopeNames, ref scope)) SetApplyToAll(scope == 0);

        bool changed = ConsoleUi.SliderRow("Temperature", "ee-temp", ref _globalTemp, 0f, 1f, tip: "From cold (0) to white hot (1).");
        changed |= ConsoleUi.SliderRow("Heat tint (TFI)", "ee-tfi", ref _globalTfi, 0f, 1f, tip: "The rainbow stain that heated metal keeps.");
        if (changed && !_applyToAll) PropagateGlobalToEntries();

        // Apply-to-all: continuously sync global state
        if (_applyToAll) SyncGlobal();
    }

    private void SetApplyToAll(bool all)
    {
        _applyToAll = all;
        if (!all)
        {
            EngineEmissive.GlobalEnabled = false;
            if (_entries.Count == 0) ScanEntries();
            return;
        }
        // Clear per-engine overrides so global isn't shadowed by stale table entries
        EngineEmissive.ClearAll();
        foreach (var e in _entries) e.Enabled = false;
        SyncGlobal();
    }

    private void SyncGlobal()
    {
        EngineEmissive.GlobalEnabled = true;
        EngineEmissive.GlobalTemperature = _globalTemp;
        EngineEmissive.GlobalTfi = _globalTfi;
    }

    // ---- One row per engine model ----

    private void RenderEngines()
    {
        ConsoleUi.Section($"Engines ({_entries.Count})");
        float column = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("ALL ON", column, id: "ee-all", enabled: _entries.Count > 0)) SetShown(true);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("ALL OFF", column, id: "ee-none", enabled: _entries.Count > 0)) SetShown(false);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("FIND ENGINES", column, id: "ee-scan", tip: "Look for engines again, after loading or building a vessel.")) ScanEntries();
        ConsoleUi.Gap();

        if (_entries.Count == 0)
        {
            ConsoleUi.Hint("No engine found. Load a vessel, then find engines.");
            return;
        }
        ConsoleUi.TextField("ee-filter", _engineFilter, hint: "Filter engines...");
        ConsoleUi.Gap();

        string filter = _engineFilter.ToString().Trim();
        bool any = false;
        for (int i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (!entry.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            any = true;
            ImGui.PushID(i);
            EngineRow(entry);
            ImGui.PopID();
        }
        if (!any) ConsoleUi.Hint("No matches");
    }

    private static void EngineRow(EngineEntry entry)
    {
        bool changed = ConsoleUi.CheckboxRow(entry.Label, "ee-on", ref entry.Enabled);
        if (entry.Enabled)
        {
            ConsoleUi.BeginWideRow("");
            float width = (ConsoleUi.FullWidth - ImGui.GetStyle().ItemSpacing.X) * 0.5f;
            changed |= ConsoleUi.DragCell("ee-t", ref entry.Temp, 0f, 1f, 0.005f, 2, "", "Temp", width);
            ConsoleUi.SameLine();
            changed |= ConsoleUi.DragCell("ee-f", ref entry.Tfi, 0f, 1f, 0.005f, 2, "", "Tint", width);
            ConsoleUi.EndWideRow();
        }
        if (changed) Apply(entry);
    }

    private static void Apply(EngineEntry entry)
    {
        if (entry.Enabled) EngineEmissive.SetEngine(entry.Model, entry.Temp, entry.Tfi);
        else EngineEmissive.ClearEngine(entry.Model);
    }

    /// <summary>Turns every engine the filter lets through on or off.</summary>
    private void SetShown(bool enabled)
    {
        string filter = _engineFilter.ToString().Trim();
        foreach (var entry in _entries)
        {
            if (!entry.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            entry.Enabled = enabled;
            Apply(entry);
        }
    }

    // ---- Helpers ----

    private void PropagateGlobalToEntries()
    {
        foreach (var e in _entries)
        {
            e.Temp = _globalTemp;
            e.Tfi = _globalTfi;
            if (e.Enabled)
                EngineEmissive.SetEngine(e.Model, e.Temp, e.Tfi);
        }
    }

    private void ScanEntries()
    {
        var scanned = EngineEmissive.ScanAllDynamicParts();
        var existing = new Dictionary<PartModelDynamic, EngineEntry>(ReferenceEqualityComparer.Instance);
        foreach (var e in _entries)
            existing[e.Model] = e;

        var updated = new List<EngineEntry>(scanned.Count);
        foreach (var (label, model) in scanned)
        {
            if (existing.TryGetValue(model, out var prev))
            {
                prev.Label = label;
                updated.Add(prev);
            }
            else
            {
                updated.Add(new EngineEntry(label, model, _globalTemp, _globalTfi));
            }
        }
        _entries = updated;
    }

    // ---- Engine entry ----

    private sealed class EngineEntry
    {
        public string Label;
        public PartModelDynamic Model;
        public bool Enabled;
        public float Temp;
        public float Tfi;

        public EngineEntry(string label, PartModelDynamic model, float defaultTemp, float defaultTfi)
        {
            Label = label;
            Model = model;
            Enabled = false;
            Temp = defaultTemp;
            Tfi = defaultTfi;
        }
    }
}
