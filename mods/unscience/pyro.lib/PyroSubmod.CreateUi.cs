using Brutal.Numerics;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.PyroLib;

/// <summary>The "New plume" form: the part it is welded to, its template, and its offsets.</summary>
public sealed partial class PyroSubmod
{
    private readonly AnchorPicker _anchor = new("pyro", subParts: true);
    private readonly ConsoleFilterCombo _templatePicker = new("pyro-template");
    private int _pendingTemplateIndex;
    private float3 _pendingPosition;
    private float3 _pendingRotation;
    private string? _createError;

    private void RenderCreateSection()
    {
        ConsoleUi.Section("New plume", first: true);
        _anchor.Render(partTip: "The plume fires along the part's -X axis, as the game's engines do.");

        var templates = PlumeTemplates.GetTemplateIds();
        if (_pendingTemplateIndex >= templates.Length) _pendingTemplateIndex = templates.Length > 0 ? 0 : -1;
        ConsoleUi.Gap();
        RenderPresetRow(templates);
        if (_templatePicker.Row("Template", templates, _pendingTemplateIndex, out int template)) _pendingTemplateIndex = template;

        ConsoleUi.Gap();
        RenderOffsets("pyro-new", ref _pendingPosition, ref _pendingRotation);

        ConsoleUi.Gap();
        if (ConsoleUi.Button("CREATE PLUME", ConsoleUi.FullWidth, ConsoleButton.Primary, "pyro-create",
                _anchor.Anchor != null && _pendingTemplateIndex >= 0))
            (_, _createError) = CreatePlume(_anchor.Vehicle!, _anchor.Anchor!, templates[_pendingTemplateIndex],
                _pendingPosition, _pendingRotation,
                _pendingPreset?.Nozzle,
                _pendingPreset?.Throttle ?? 1f,
                _pendingPreset?.AbsorptionDensityScale ?? 1f,
                _pendingPreset?.RefractionIntensity ?? 1f);
        ConsoleUi.Message(_createError, true);
    }

    private static void RenderOffsets(string id, ref float3 position, ref float3 rotation)
    {
        ConsoleUi.Drag3Row("Position", id + "-pos", ref position, 0f, 0f, 0.001f, 3, " m");
        ConsoleUi.Drag3Row("Rotation", id + "-rot", ref rotation, -180f, 180f, 0.1f, 1, " deg");
    }
}
