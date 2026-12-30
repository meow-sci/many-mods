using Blasto.Persistence;
using System.Globalization;
using KSA;
using MeowSci.Ui;

namespace Blasto;

public sealed partial class Mod
{
    private string _tuningError = "";

    private void DrawTuning()
    {
        ConsoleUi.Hint("Drag a value, or double-click it to type one beyond the drag range.");

        ConsoleUi.Section("Surface");
        if (DrawTuningControl("Size", "blasto-size", _settings.SizeMultiplier, .05f, .1f, 10f, true,
                "Multiplies each mark's radius. Applies to every mark.", out double size))
            TryApplyTuning(_settings with { SizeMultiplier = size });
        if (DrawTuningControl("Visibility", "blasto-visibility", _settings.Visibility, .1f, 0f, 30f, false,
                "Brings faint marks into view. 0 hides them.", out double visibility))
            TryApplyTuning(_settings with { Visibility = visibility });
        if (DrawTuningControl("Darkness", "blasto-darkness", _settings.Darkness, .05f, 0f, 10f, false,
                "Soil color contrast. Set to 0 to see the relief alone.", out double darkness))
            TryApplyTuning(_settings with { Darkness = darkness });
        if (DrawTuningControl("Streaks", "blasto-streaks", _settings.StreakStrength, .05f, 0f, 8f, false,
                "Depth and contrast of the radial grooves.", out double streak))
            TryApplyTuning(_settings with { StreakStrength = streak });
        if (DrawTuningControl("Centre", "blasto-centre", _settings.CenterStrength, .02f, 0f, 4f, false,
                "Depth and contrast of the scoured centre.", out double center))
            TryApplyTuning(_settings with { CenterStrength = center });
        if (DrawTuningControl("Edge Softness", "blasto-edge", _settings.EdgeSoftness, .02f, .05f, 3f, true,
                "Larger values soften a mark's edge.", out double edge))
            TryApplyTuning(_settings with { EdgeSoftness = edge });

        ConsoleUi.Section("Buildup");
        if (DrawTuningControl("Rate", "blasto-rate", _settings.Intensity, .1f, 0f, 20f, false,
                "How fast exhaust builds marks from now on. Existing marks keep theirs; 0 stops buildup.", out double intensity))
            TryApplyTuning(_settings with { Intensity = intensity });
        if (DrawTuningControl("Threshold", "blasto-threshold", _settings.ErosionThreshold, .5f, 0f, 100f, false,
                "Least exhaust pressure that marks the ground or raises dust, in Pa. 0 takes any.", out double threshold, " Pa"))
            TryApplyTuning(_settings with { ErosionThreshold = threshold });

        ConsoleUi.Section("Dust");
        if (DrawTuningControl("Opacity", "blasto-dust-opacity", _settings.DustOpacity, .02f, 0f, 5f, false,
                "Applies to dust already in the air too.", out double opacity))
            TryApplyTuning(_settings with { DustOpacity = opacity });
        if (DrawTuningControl("Size", "blasto-dust-size", _settings.DustSize, .02f, .1f, 5f, true,
                "Size of newly raised dust.", out double dustSize))
            TryApplyTuning(_settings with { DustSize = dustSize });
        if (DrawTuningControl("Speed", "blasto-dust-speed", _settings.DustSpeed, .02f, 0f, 5f, false,
                "Speed of newly raised dust.", out double speed))
            TryApplyTuning(_settings with { DustSpeed = speed });

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Reset Tuning", ConsoleUi.FullWidth, id: "blasto-reset-tuning")) ResetTuning();
        RecordControl("ResetTuning");
        ConsoleWidgets.ItemTooltip("Every value on this tab back to its default. The switches stay as they are.");
    }

    /// <summary>The "Reset tuning defaults" button: appearance, buildup and dust back to defaults, switches kept.</summary>
    private bool ResetTuning()
    {
        if (!TryApplyTuning(new BlastSettings(Enabled: _settings.Enabled, DustEnabled: _settings.DustEnabled))) return false;
        _message = "Tuning defaults restored.";
        return true;
    }

    private bool TryApplyTuning(BlastSettings settings)
    {
        try
        {
            ApplySettings(settings);
            _tuningError = "";
            return true;
        }
        catch (ArgumentException ex)
        {
            _tuningError = $"Tuning rejected: {ex.Message}";
            return false;
        }
    }

    private bool DrawTuningControl(string label, string id, double current, float speed, float minimum,
        float maximum, bool positive, string tooltip, out double updated, string unit = "x")
    {
        float value = (float)current;
        // Unclamped: a typed value may leave the drag range; it is validated here instead.
        bool changed = ConsoleUi.DragFloatRow(label, id, ref value, minimum, maximum, speed, "%.3g",
            ((float)current).ToString("0.###", CultureInfo.InvariantCulture) + unit, tooltip, clamp: false);
        updated = value;
        if (!changed) return false;
        if (!float.IsFinite(value) || (positive ? value <= 0 : value < 0))
        {
            _tuningError = $"{label}: needs a {(positive ? "positive" : "nonnegative")} number.";
            return false;
        }
        _tuningError = "";
        return true;
    }
}
