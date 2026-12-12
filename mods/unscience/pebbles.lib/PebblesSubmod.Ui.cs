using System;
using System.Linq;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.PebblesLib;

public sealed partial class PebblesSubmod
{
    private readonly ConsoleFilterCombo _meshCombo = new("pebbles-mesh"), _partCombo = new("pebbles-part"), _planetCombo = new("pebbles-planet");
    private ObjectRecipe _replacement = new() { Collision = CollisionPolicy.None };
    private List<string> _targetTypes = [];
    private bool _allTypes;
    private string _recipeBody = "";

    private string Mesh => _replacement.Lods[0].MeshIds.FirstOrDefault() ?? "";

    public void RenderContent()
    {
        if (_workshop.IsOpen)
        {
            ConsoleUi.Warning("Finish or cancel the collider workshop to go on here.");
            ConsoleUi.Gap();
        }
        ImGui.BeginDisabled(_workshop.IsOpen);
        RenderMesh();
        RenderPlanet();
        ImGui.EndDisabled();
        RenderAppliedClutter();

        ConsoleUi.Message(_message, _messageIsError);
        if (_controller.Status != "Ready" && _controller.Status != _message)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint(_controller.Status);
        }
        foreach (var fault in _controller.Faults) ConsoleUi.Error(fault);
    }

    private void RenderMesh()
    {
        ConsoleUi.Section("New clutter", first: true);
        string mesh = Mesh;
        if (_meshCombo.Row("Mesh", _assets.MeshIds, ClutterAssets.MeshLabel, Array.IndexOf(_assets.MeshIds, mesh), out int picked,
                mesh.Length == 0 ? "Choose a mesh..." : ClutterAssets.MeshLabel(mesh)))
            Try(() => SelectMesh(_assets.MeshIds[picked]));
        ImportControls();
        ConsoleUi.Gap();

        float scale = _replacement.Transform.Scale.X;
        if (ConsoleUi.DragRow("Scale", "pebbles-scale", ref scale, 0.001f, 10000f, 0.01f, 3, " x", "Resizes the colliders too."))
            Try(() => ClutterAuthoring.SetScale(_replacement, scale));
        int colliders = _replacement.Collision == CollisionPolicy.Custom ? _replacement.Colliders.Count(c => c.Enabled) : 0;
        ConsoleUi.Readout("Colliders", colliders == 0 ? "None, not solid" : colliders.ToString());
        if (ConsoleUi.Button("PREVIEW AND COLLIDERS...", ConsoleUi.ButtonColumn(2), id: "pebbles-workshop", enabled: Mesh.Length > 0))
            _workshop.Open(_replacement, CompleteWorkshop);
    }

    private void RenderPlanet()
    {
        ConsoleUi.Section("Replace on");
        if (_planetCombo.Row("Planet", _controller.BodyIds, Array.IndexOf(_controller.BodyIds, _bodyId), out int picked, "Choose a planet...")
            && _controller.BodyIds[picked] != _bodyId)
        {
            _bodyId = _controller.BodyIds[picked]; _targetTypes.Clear(); _allTypes = false;
            Try(RefreshTargets);
        }
        bool resolved = _recipeBody == _bodyId && _recipe.Ecotypes.Count > 0;
        if (resolved)
        {
            ConsoleUi.CheckboxRow("All clutter types", "pebbles-all", ref _allTypes);
            ImGui.BeginDisabled(_allTypes);
            foreach (var type in _recipe.Ecotypes)
            {
                bool selected = _allTypes || _targetTypes.Contains(type.Name);
                ImGui.PushID(type.Name);
                if (ConsoleUi.CheckboxRow(type.Name, "pebbles-type", ref selected))
                { if (selected) _targetTypes.Add(type.Name); else _targetTypes.Remove(type.Name); }
                ImGui.PopID();
            }
            ImGui.EndDisabled();
            _targetTypes.RemoveAll(name => _recipe.Ecotypes.All(e => e.Name != name));
        }
        else if (_bodyId.Length > 0) ConsoleUi.Hint("No clutter found here yet. Go closer to the planet, then refresh.");

        ConsoleUi.Gap();
        float column = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("APPLY TO PLANET", column, ConsoleButton.Primary, "pebbles-apply",
                resolved && Mesh.Length > 0 && (_allTypes || _targetTypes.Count > 0))) Try(Apply);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("REFRESH TYPES", column, id: "pebbles-refresh", enabled: _bodyId.Length > 0)) Try(RefreshTargets);
    }

    private void Apply()
    {
        var current = _controller.Capture(_bodyId);
        IEnumerable<string> targets = _allTypes ? _recipe.Ecotypes.Select(e => e.Name) : _targetTypes;
        foreach (string name in targets)
            if (current.Ecotypes.Find(e => e.Name == name)?.Signature != _recipe.Ecotypes.Find(e => e.Name == name)?.Signature)
                throw new InvalidOperationException("Clutter targets changed. Refresh target types before applying.");
        _controller.QueueApply(_bodyId, ClutterAuthoring.Replace(current, _replacement, targets));
    }

    /// <summary>The panel's planet, mesh and "Apply to planet" in one call (harness <c>unscience.pebbles</c>):
    /// selects <paramref name="mesh"/> as the replacement (a stock mesh gets the panel's source-color material),
    /// then queues it over <paramref name="targets"/> (every clutter type when empty) exactly as the button does.</summary>
    internal void ReplaceFromAgent(string bodyId, string mesh, IReadOnlyCollection<string> targets)
    {
        _bodyId = bodyId;
        RefreshTargets();
        SelectMesh(mesh);
        var current = _controller.Capture(bodyId);
        IEnumerable<string> names = targets.Count != 0 ? targets : current.Ecotypes.Select(e => e.Name);
        _controller.QueueApply(bodyId, ClutterAuthoring.Replace(current, _replacement, names));
    }

    private void RefreshTargets()
    {
        _controller.Refresh();
        var recipe = _controller.Capture(_bodyId);
        _recipe = recipe; _recipeBody = _bodyId;
    }

    private void SelectMesh(string mesh)
    {
        mesh = _assets.ResolveSelection(mesh);
        var materials = mesh.StartsWith(GlbIdentity.Prefix, StringComparison.Ordinal)
            ? _assets.GlbMaterials(mesh) : new List<MaterialRecipe> { new() { SourceColors = true } };
        ClutterAuthoring.AssignMesh(_replacement, mesh, materials);
        _glbStatus = mesh.StartsWith(GlbIdentity.Prefix, StringComparison.Ordinal)
            ? string.Join(" ", _assets.GlbWarnings(mesh)) : "";
        if (mesh.StartsWith(GlbIdentity.Prefix, StringComparison.Ordinal))
        {
            _glbOptions = _assets.GlbOptions(mesh);
            _glbSelected = mesh;
        }
        _releaseImports = false;
    }
}
