using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.RockyMcRockFaceLib;

public sealed partial class RockyMcRockFaceSubmod
{
    private readonly ConsoleFilterCombo _body = new("rocky-body");
    private readonly ConsoleFilterCombo _meshes = new("rocky-mesh");
    private readonly ConsoleFilterCombo _textures = new("rocky-texture");
    private int _selectedBodyIndex;
    private string _statusMessage = "";
    private bool _statusIsError;
    private string _allLodsMeshId = "";

    public void RenderContent()
    {
        if (_controller.Bodies.Count == 0)
        {
            ConsoleUi.Hint("No ringed body in this system. Load a save near one, such as Saturn.");
            return;
        }

        _selectedBodyIndex = Math.Clamp(_selectedBodyIndex, 0, _controller.Bodies.Count - 1);
        RenderRingSection();
        var body = _controller.Bodies[_selectedBodyIndex];
        var selection = GetOrCreateSelection(body.Id);
        RenderMeshSection(body, selection);
        RenderTextureSection(selection);
        RenderFieldSection(selection);
    }

    private void RenderRingSection()
    {
        ConsoleUi.Section("Ring", first: true);
        if (!GameSettings.ShowRings())
        {
            ConsoleUi.Error("Planetary rings are off in the graphics settings, so nothing will show.");
            ConsoleUi.Gap();
        }
        else if (!GameSettings.ShowRingMeshes())
        {
            ConsoleUi.Warning("Ring meshes are off in the graphics settings, so only the flat band will show.");
            ConsoleUi.Gap();
        }

        if (_body.Row("Body", _controller.Bodies, static b => b.Id, _selectedBodyIndex, out int picked)) _selectedBodyIndex = picked;
        var body = _controller.Bodies[_selectedBodyIndex];
        var selection = GetOrCreateSelection(body.Id);

        ConsoleUi.Gap();
        float width = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("APPLY", width, ConsoleButton.Primary, "rocky-apply", tip: "Rebuilds the renderer: expect a brief hitch."))
            ApplySelection(body, selection);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RESTORE DEFAULTS", width, ConsoleButton.Danger, "rocky-restore", tip: "Rebuilds the renderer: expect a brief hitch."))
            RestoreDefaults(body, selection);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("RESCAN ASSETS", width, id: "rocky-rescan",
                tip: $"{_controller.Catalog.MeshIds.Length} meshes and {_controller.Catalog.TextureIds.Length} textures found."))
        {
            _controller.Catalog.Refresh();
            _controller.RefreshBodies();
            SetStatus("asset catalog rescanned", false);
        }
        ConsoleUi.Message(_statusMessage, _statusIsError);
    }

    private void RenderMeshSection(RingedBody body, RingSelection selection)
    {
        if (!ConsoleUi.Fold("Rock meshes", "rocky-meshes", defaultOpen: true)) return;
        ConsoleUi.Hint("Rocks are drawn near the ring only (20 km by default). LOD 0 is the closest.");
        ConsoleUi.Gap();
        if (_meshes.IdRow("All LODs", "all", _controller.Catalog.MeshIds, ref _allLodsMeshId,
                tip: "Any built-in mesh works. One that is off its own centre orbits around it."))
            for (int i = 0; i < body.LodCount; i++) selection.LodMeshIds[i] = _allLodsMeshId;
        ConsoleUi.Gap();
        for (int i = 0; i < body.LodCount; i++)
        {
            float minPixels = body.Rings.RingObjects.Lods[i].MinScreenSizePixels;
            _meshes.IdRow($"LOD {i}, from {minPixels:F0} px", $"lod{i}", _controller.Catalog.MeshIds, ref selection.LodMeshIds[i]);
        }
        RenderMeshCostSummary(body, selection);
    }

    private void RenderMeshCostSummary(RingedBody body, RingSelection selection)
    {
        bool anyShown = false;
        for (int i = 0; i < body.LodCount; i++)
        {
            string id = selection.LodMeshIds[i];
            if (id.Length == 0) continue;
            if (!anyShown) ConsoleUi.Gap();
            anyShown = true;
            int indexCount = _controller.Catalog.GetMeshIndexCount(id);
            if (indexCount == 0) indexCount = _controller.MeshFactory.GetConvertedIndexCount(id);
            RockyUi.MeshCost(i, indexCount);
        }
        if (anyShown) ConsoleUi.Hint("Keep LOD 2 and up light, a few hundred triangles: most rocks use them.");
    }

    private void RenderTextureSection(RingSelection selection)
    {
        if (!ConsoleUi.Fold("Textures", "rocky-textures", defaultOpen: true)) return;
        _textures.IdRow("Rock colour", "diffuse", _controller.Catalog.TextureIds, ref selection.DiffuseId);
        _textures.IdRow("Rock normal", "normal", _controller.Catalog.NormalTextureIds, ref selection.NormalId, tip: "Surface bumps.");
        _textures.IdRow("Rock material", "pbr", _controller.Catalog.TextureIds, ref selection.PbrId,
            tip: "Ambient occlusion, roughness and metal (AoRoughMetal).");
        _textures.IdRow("Ring band", "band", _controller.Catalog.TextureIds, ref selection.BandTextureId,
            tip: "The flat strip seen from afar. It also tints the ring's shadow on the planet.");
    }

    private void RenderFieldSection(RingSelection selection)
    {
        if (!ConsoleUi.Fold("Rock field", "rocky-field")) return;
        ConsoleUi.CheckboxRow("Override the field", "rocky-field-override", ref selection.OverrideFieldSettings,
            "High density with a long draw distance costs a lot of GPU time and memory.");
        ImGui.BeginDisabled(!selection.OverrideFieldSettings);
        ConsoleUi.DragRow("Rock size", "rocky-size", ref selection.SizeM, 0.1, 1000, 0.1f, 2, " m");
        ConsoleUi.DragRow("Density", "rocky-density", ref selection.DensityPerKm3, 1, 100000, 10f, 0, " /km3");
        ConsoleUi.DragRow("Draw distance", "rocky-distance", ref selection.RenderDistanceKm, 1, 500, 0.5f, 1, " km");
        ConsoleUi.DragRow("Thickness", "rocky-thickness", ref selection.ThicknessKm, 0.01, 100, 0.05f, 2, " km");
        ImGui.EndDisabled();
    }

    private void ApplySelection(RingedBody body, RingSelection selection)
    {
        if (!_controller.Apply(body, selection, out var message))
        {
            SetStatus(message, true);
            return;
        }
        bool rebuilt = _controller.RebuildRenderer(out var rebuildMessage);
        if (rebuilt) PruneUnusedMeshClones();
        SetStatus($"{message}; {rebuildMessage}", !rebuilt);
    }

    private void RestoreDefaults(RingedBody body, RingSelection selection)
    {
        selection.Clear();
        _controller.Restore(body);
        bool rebuilt = _controller.RebuildRenderer(out var rebuildMessage);
        if (rebuilt) PruneUnusedMeshClones();
        SetStatus(rebuilt ? $"restored game defaults for {body.Id}" : rebuildMessage, !rebuilt);
    }

    private void SetStatus(string message, bool isError)
    {
        _statusMessage = message;
        _statusIsError = isError;
    }
}
