using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.HumbleArteestLib;

/// <summary>
/// Panel for the vehicle paint feature: arm the patched part shaders, pick a blend mode,
/// and assign colors per part instance, per part type, or to everything at once.
/// </summary>
public sealed partial class VehiclePaintSubmod : ISubmod
{
    private const double RefreshIntervalSeconds = 0.5;

    private static readonly string[] BlendModeNames = { "MULTIPLY", "TINT", "REPLACE" };

    private float3 _brush = new(1f, 0.25f, 0.2f);
    private int _tab;
    private int _groupIndex;

    private List<PaintTargets.Group> _groups = new();
    private double _timeSinceRefresh = double.MaxValue;

    private readonly ImInputString _partFilter = new(64);
    private readonly ImInputString _typeFilter = new(64);
    private readonly ConsoleFilterCombo _groupCombo = new("vp-group");

    private string? _status;
    private bool _statusIsError;

    public string Name => "Vehicle Paint";

    public string Tooltip => "Paints the parts of vessels, one by one or by type.";

    public void Initialize() { }

    public void Update(double dt)
    {
        if (_timeSinceRefresh < double.MaxValue)
            _timeSinceRefresh += dt;
    }

    public void RenderContent()
    {
        RefreshIfStale();
        RenderShader();
        RenderBrush();
        RenderTargets();
    }

    public void Dispose() => VehiclePaint.Cleanup();

    // ---- Shader and brush ----

    private void RenderShader()
    {
        bool enabled = VehiclePaint.Active;
        if (ConsoleUi.CheckboxRow("Show paint", "vp-enable", ref enabled,
                "Paint shows only while this is on. Switching it, or the blend, rebuilds the renderer: expect a short hitch."))
        {
            if (!enabled)
            {
                VehiclePaint.Disable();
                SetStatus(null, false);
            }
            else if (VehiclePaint.Enable()) SetStatus(null, false);
            else SetStatus(VehiclePaint.LastError ?? "Could not arm the paint shaders.", true);
        }

        if (VehiclePaint.Active && VehiclePaintShaders.LastError != null) ConsoleUi.Error(VehiclePaintShaders.LastError);
        int applied = VehiclePaintPatches.AppliedPatchCount;
        if (applied < VehiclePaintPatches.RequiredPatchCount)
            ConsoleUi.Warning($"Only {applied} of {VehiclePaintPatches.RequiredPatchCount} game hooks attached: this KSA build moved something. The log says which.");
    }

    private void RenderBrush()
    {
        ConsoleUi.Section("Brush");
        ConsoleUi.ColorRow("Colour", "vp-brush", ref _brush, "The colour a part gets when you switch it on below.");
        int blend = (int)VehiclePaint.BlendMode;
        if (ConsoleUi.ChoiceRow("Blend", "vp-blend", BlendModeNames, ref blend,
                "Multiply keeps every texture detail and can only darken.\nTint recolours by brightness and can brighten.\nReplace is a flat colour."))
            VehiclePaint.BlendMode = (PaintBlendMode)blend;

        bool paintAll = VehiclePaint.GlobalEnabled;
        if (ConsoleUi.CheckboxRow("Paint everything else", "vp-all", ref paintAll, "Gives every part that has no paint of its own one colour."))
            VehiclePaint.GlobalEnabled = paintAll;
        if (!paintAll) return;
        var color = VehiclePaint.GlobalColor;
        if (ConsoleUi.ColorRow("Everything else", "vp-all-color", ref color)) VehiclePaint.GlobalColor = color;
    }

    // ---- Target selection ----

    private static readonly string[] TabNames = { "PARTS", "PART TYPES" };

    private void RenderTargets()
    {
        int parts = VehiclePaint.PaintedPartCount, types = VehiclePaint.PaintedTemplates.Count;
        ConsoleUi.Section("Paint");
        ConsoleUi.Tabs("vp-tabs", TabNames, ref _tab);
        ConsoleUi.Gap();
        if (_tab == 0) RenderParts();
        else RenderTypes();

        ConsoleUi.Gap();
        ConsoleUi.Readout("Painted", $"{parts} parts, {types} types");
        if (ConsoleUi.Button("CLEAR ALL PAINT", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "vp-clear", parts + types > 0))
            VehiclePaint.ClearAllPaint();
        if (_statusIsError) ConsoleUi.Message(_status, isError: true);
    }

    private void SetStatus(string? message, bool isError)
    {
        _status = message;
        _statusIsError = isError;
    }

    // ---- Target cache ----

    private void RefreshIfStale()
    {
        if (_timeSinceRefresh >= RefreshIntervalSeconds)
            Refresh();
    }

    private void Refresh()
    {
        _groups = PaintTargets.Enumerate();
        _typeCounts = PaintTargets.CountTemplates(_groups);
        _timeSinceRefresh = 0;

        if (_groupIndex >= _groups.Count)
            _groupIndex = _groups.Count - 1;
        if (_groupIndex < 0 && _groups.Count > 0)
            _groupIndex = 0;

        VehiclePaint.PruneParts(PaintTargets.FlattenParts(_groups));
    }

    private PaintTargets.Group? CurrentGroup =>
        _groupIndex >= 0 && _groupIndex < _groups.Count ? _groups[_groupIndex] : null;
}
