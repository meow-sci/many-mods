using System;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.PebblesLib;
using MeowSci.Ui;

namespace MeowSci.SphinxLib;

public sealed partial class SphinxSubmod
{
    private static readonly string[] TabNames = { "NEW", "PLACED" };
    private static readonly string[] CollisionNames = { "Automatic", "Mesh, keeps openings", "Fitted box", "Off" };
    private static readonly string[] Uv = { "U", "V" };

    private readonly LibraryFileBrowser _glbBrowser = new(GlbLibrary.Files, "sphinx", "IMPORT GLB") { ConsoleSignature = SubmodWindow.Signature };
    private readonly PngFileBrowser _pngBrowser = new("sphinx", "Import PNG");
    private readonly ConsoleFilterCombo _glbCombo = new("sphinx-glb"), _pngCombo = new("sphinx-png");
    private int _tab;
    private string[] _glbs = [], _pngs = [];
    private string? _file, _png;
    private float3 _scale = new(1), _rotation, _offset;
    private CollisionMode _collision = CollisionMode.Auto;
    private TextureMapping _mapping = TextureMapping.Identity;
    private bool _align = true, _uniform = true, _armed;
    private float _range = 5000, _besideDistance = 50;

    public void RenderContent()
    {
        ConsoleUi.Tabs("sphinx-tabs", TabNames, ref _tab);
        ConsoleUi.Gap();
        if (_tab == 0) RenderNew();
        else RenderPlaced();
        ConsoleUi.Message(_status, _statusIsError);
    }

    private void RenderNew()
    {
        int glb = Array.IndexOf(_glbs, _file);
        if (_glbCombo.Row("Model", _glbs, glb, out int picked, "Choose a GLB file...")) _file = _glbs[picked];
        TextureRow(_pngCombo, ref _png);
        float column = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("IMPORT GLB...", column, id: "sphinx-import-glb", tip: "Copies a model into " + GlbLibrary.Files.DirectoryPath)) _glbBrowser.Open();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("IMPORT PNG...", column, id: "sphinx-import-png")) _pngBrowser.Open();

        ConsoleUi.Section("Shape");
        TransformFields("sphinx-new", ref _scale, ref _rotation, ref _offset, ref _align, ref _uniform);
        CollisionRow("sphinx-new-collision", ref _collision, null);
        if (ConsoleUi.Fold("Texture mapping", "sphinx-new-uv", note: _mapping == TextureMapping.Identity ? "As modelled" : "Changed"))
            TextureFields("sphinx-new-uv", ref _mapping);

        ConsoleUi.Section("Place");
        ConsoleUi.DragRow("Click range", "sphinx-range", ref _range, 10f, 100000f, 10f, 0, " m", "How far away a click on the ground still counts.");
        ConsoleUi.DragRow("Distance to vessel", "sphinx-beside", ref _besideDistance, 1f, 100000f, 1f, 0, " m", "For placing beside your vessel.");
        ConsoleUi.Gap();
        bool canPlace = !Program.EditorFlag && glb >= 0 && SphinxPatches.Ready;
        if (ConsoleUi.Button(_armed ? "CANCEL PLACEMENT" : "CLICK ON GROUND", column, _armed ? ConsoleButton.Normal : ConsoleButton.Primary, "sphinx-place", canPlace))
        {
            _armed = !_armed;
            Say("");
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("BESIDE MY VESSEL", column, id: "sphinx-place-beside", enabled: canPlace)) Attempt(() =>
        {
            double clearance = float.IsFinite(_besideDistance) ? Math.Clamp(_besideDistance, 1, 100000) : 50;
            QueuePlacement(GroundPlacement.BesideControlled(clearance));
        });
        if (Program.EditorFlag) ConsoleUi.Hint("Leave the editor to place statics.");
        else if (!SphinxPatches.Ready) ConsoleUi.Warning("Sphinx does not work with this KSA build. The log says why.");
        else if (_armed) ConsoleUi.Hint("Click the ground in the game view. Esc cancels.");
    }

    private static bool CollisionRow(string id, ref CollisionMode mode, string? description)
    {
        int index = (int)mode;
        bool changed = ConsoleUi.ComboRow("Collision", id, CollisionNames, ref index,
            "Automatic finds closed boxes and uses the mesh for the rest. Above 100,000 triangles it is a box.");
        mode = (CollisionMode)index;
        if (description != null) ConsoleUi.Readout("Collider", description);
        return changed;
    }

    private bool TextureRow(ConsoleFilterCombo combo, ref string? selected)
    {
        if (!combo.Row("Texture", _pngs, selected == null ? -1 : Array.IndexOf(_pngs, selected), out int picked, selected, "From the model",
                "A PNG replaces colour and transparency on the whole model.")) return false;
        string? previous = selected;
        selected = picked < 0 ? null : _pngs[picked];
        return selected != previous;
    }

    private static bool TransformFields(string id, ref float3 scale, ref float3 rotation, ref float3 offset, ref bool align, ref bool uniform)
    {
        bool changed = ConsoleUi.CheckboxRow("Follow the slope", id + "-align", ref align, "Tilts the model with the terrain.");
        if (ConsoleUi.CheckboxRow("Same scale on all axes", id + "-uniform", ref uniform) && uniform)
        { scale = new float3(scale.X); changed = true; }
        if (uniform)
        {
            float value = scale.X;
            if (ConsoleUi.DragRow("Scale", id + "-scale", ref value, .01f, 1000f, .01f, 2, " x"))
            { scale = new float3(value); changed = true; }
        }
        else changed |= ConsoleUi.Drag3Row("Scale", id + "-scale3", ref scale, .01f, 1000f, .01f);
        changed |= ConsoleUi.Drag3Row("Rotation", id + "-rotation", ref rotation, -360f, 360f, .5f, 1, "°", "Y turns the model on the spot.");
        changed |= ConsoleUi.Drag3Row("Offset", id + "-offset", ref offset, 0f, 0f, .1f, 2, " m", "Y is up. X and Z move along the ground.");
        return changed;
    }

    private static bool TextureFields(string id, ref TextureMapping mapping)
    {
        float scaleU = mapping.Scale.X, scaleV = mapping.Scale.Y, offsetU = mapping.Offset.X, offsetV = mapping.Offset.Y;
        bool changed = UvRow("Repeat", id + "-scale", ref scaleU, ref scaleV, .01f, 1000f, "Above 1 repeats the image more often, below 1 makes it larger.");
        changed |= UvRow("Shift", id + "-offset", ref offsetU, ref offsetV, 0f, 0f, "1 is a whole repeat.");
        if (changed) mapping = new(new(scaleU, scaleV), new(offsetU, offsetV));
        if (mapping != TextureMapping.Identity && ConsoleUi.Button("RESET MAPPING", ConsoleUi.ButtonColumn(2), id: id + "-reset"))
        { mapping = TextureMapping.Identity; changed = true; }
        return changed;
    }

    private static bool UvRow(string label, string id, ref float u, ref float v, float min, float max, string tip)
    {
        ConsoleUi.BeginWideRow(label);
        float width = (ConsoleUi.FullWidth - ImGui.GetStyle().ItemSpacing.X) * 0.5f;
        bool changed = ConsoleUi.DragCell(id + "-u", ref u, min, max, .01f, 3, "", Uv[0], width);
        ConsoleUi.SameLine();
        changed |= ConsoleUi.DragCell(id + "-v", ref v, min, max, .01f, 3, "", Uv[1], width);
        ConsoleUi.EndWideRow(tip);
        return changed;
    }

    public void RenderFloatingWindows()
    {
        _glbBrowser.Render(name => { _file = name; RefreshLibrary(); Say($"Imported {name}."); });
        _pngBrowser.Render(name => { _png = name; RefreshLibrary(); Say($"Imported {name}."); });
        if (!_armed) return;
        if (Program.EditorFlag || Universe.CurrentSystem == null || ImGui.IsKeyPressed(ImGuiKey.Escape))
        { _armed = false; return; }
        var drawList = ImGui.GetForegroundDrawList();
        var hintPosition = ImGui.GetMousePos() + new float2(18, 18);
        ImString hint = $"Click the ground to place {_file ?? "the model"}. Esc cancels.";
        drawList.AddText(hintPosition + new float2(1, 1), ImColor8.Black, hint);
        drawList.AddText(hintPosition, ImColor8.White, hint);
        if (!ImGui.GetIO().WantCaptureMouse && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) Attempt(() =>
        {
            double range = float.IsFinite(_range) ? Math.Clamp(_range,10,100000) : 5000;
            if (GroundPlacement.TryCursor(range, out var anchor)) { QueuePlacement(anchor); _armed = false; }
            else Fail("No ground within range. Click again or press Esc.");
        });
    }
}
