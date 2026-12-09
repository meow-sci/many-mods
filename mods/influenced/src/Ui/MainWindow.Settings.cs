using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.Influenced.Core;

namespace MeowSci.Influenced.Ui;

/// <summary>The Settings tab: brand, auto apply, placing by hand, and the place-mode keys.</summary>
internal sealed partial class MainWindow
{
    private const double MinPlaceSize = 0.05;
    private const double MaxPlaceSize = 100.0;

    private void DrawSettingsTab()
    {
        var settings = _runtime.Settings;
        var changed = false;

        BrandRow("influenced_settings_brand");

        ImGui.Spacing();
        ConsoleWidgets.RegionHeader("On Launch");
        ConsoleWidgets.BeginRow("Auto Apply");
        var enabled = settings.AutoApplyEnabled;
        if (ConsoleWidgets.Checkbox("influenced_auto", ref enabled, pending: false))
        {
            settings.AutoApplyEnabled = enabled;
            changed = true;
        }
        ConsoleWidgets.ItemTooltip("Brand every vessel you launch with the selected brand.");
        ConsoleWidgets.EndRow();
        if (!enabled) ImGui.BeginDisabled();
        ConsoleWidgets.BeginRow("Amount");
        var level = (int)settings.AutoApplyLevel;
        if (LevelCombo("influenced_auto_amount", ref level))
        {
            settings.AutoApplyLevel = (BrandingLevel)level;
            changed = true;
        }
        ConsoleWidgets.EndRow();
        if (!enabled) ImGui.EndDisabled();

        ImGui.Spacing();
        ConsoleWidgets.RegionHeader("Placing by Hand");
        // Logo size spans 5 cm to 100 m, so the slider moves along a log scale: even steps at every size.
        ConsoleWidgets.BeginRow("Logo Size");
        var logSize = (float)Math.Log10(settings.PlaceSizeMetres);
        Span<char> value = stackalloc char[16];
        var metres = settings.PlaceSizeMetres;
        var length = ValueText(value, metres, metres < 10 ? "F2" : "F1", " m");
        if (ConsoleWidgets.SliderFloat("influenced_size", ref logSize, (float)Math.Log10(MinPlaceSize),
                (float)Math.Log10(MaxPlaceSize), value[..length], WidestValue, pending: false))
            settings.PlaceSizeMetres = Math.Clamp(Math.Round(Math.Pow(10, logSize), 2), MinPlaceSize, MaxPlaceSize);
        changed |= ImGui.IsItemDeactivated();
        ConsoleWidgets.ItemTooltip("The size a logo starts at when placed by hand (Q / E change it while placing).");
        ConsoleWidgets.EndRow();

        ConsoleWidgets.BeginRow("Preview Opacity");
        var alpha = (float)settings.PreviewAlpha;
        length = ValueText(value, alpha * 100.0, "F0", "%");
        if (ConsoleWidgets.SliderFloat("influenced_preview_alpha", ref alpha, 0.1f, 1f, value[..length], WidestValue,
                pending: false))
            settings.PreviewAlpha = Math.Round(alpha, 2);
        changed |= ImGui.IsItemDeactivated();
        ConsoleWidgets.EndRow();

        ConsoleWidgets.BeginRow("Keep Placing");
        var stay = settings.StayInPlaceMode;
        if (ConsoleWidgets.Checkbox("influenced_stay", ref stay, pending: false))
        {
            settings.StayInPlaceMode = stay;
            changed = true;
        }
        ConsoleWidgets.ItemTooltip("Keep placing the same logo after each click; Esc stops.");
        ConsoleWidgets.EndRow();

        ConsoleWidgets.BeginRow("Debug Boxes");
        ConsoleWidgets.Checkbox("influenced_debug", ref _runtime.Layer.DebugBoxes, pending: false);
        ConsoleWidgets.ItemTooltip("Draw each logo's projection box (not saved).");
        ConsoleWidgets.EndRow();

        ImGui.Spacing();
        ConsoleWidgets.RegionHeader("Place Mode Keys");
        foreach (var (keys, action) in PlacementPose.KeyHints)
            ConsoleWidgets.Readout(action, keys);
        ConsoleWidgets.Readout("Stop placing", "Esc");

        if (changed)
            _runtime.SaveSettings();
    }
}
