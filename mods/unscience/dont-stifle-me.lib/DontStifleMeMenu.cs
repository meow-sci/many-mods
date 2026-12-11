using Brutal.ImGuiApi;

namespace MeowSci.DontStifleMeLib;

/// <summary>
/// The entries of the "Don't Stifle Me" submenu in StarMap's Mods menu: <c>Mods &gt; Unscience &gt; Don't Stifle Me</c>
/// inside unscience (through <see cref="DontStifleMeSubmod"/>), <c>Mods &gt; Don't Stifle Me</c> from the standalone
/// development host. The caller begins and ends the submenu.
/// </summary>
public static class DontStifleMeMenu
{
    /// <summary>The submenu's label.</summary>
    public const string Label = "Don't Stifle Me";

    public static void DrawEntries()
    {
        ImGui.MenuItem("Enabled", "", ref EditorScaleSettings.Enabled);
        ImGui.SetItemTooltip("Lift the 0.5x-2x part scale clamp and scale per axis (X/Y/Z) with the gizmo.\nOff = stock editor.");

        ImGui.BeginDisabled(!EditorScaleSettings.Enabled);
        ImGui.MenuItem("Snap scaling", "", ref EditorScaleSettings.Snap);
        ImGui.SetItemTooltip("Snap scale drags to 0.25 m diameter increments (game default).\nOff = free, continuous scaling.");
        ImGui.EndDisabled();

        if (ImGui.MenuItem("jpl said no clamps", "", ref EditorLimitSettings.JplSaidNoClamps) &&
            !EditorLimitSettings.JplSaidNoClamps)
        {
            EditorValueLimitPatches.RestoreTrackedBounds();
        }
        ImGui.SetItemTooltip("Expand selected vehicle-editor value ranges.\nCurrently: parachute diameter 2-1000 m.");

        if (!EditorScalePatches.IsApplied || !EditorValueLimitPatches.IsApplied)
        {
            ImGui.Separator();
            ImGui.TextColored(new Brutal.Numerics.float4(1f, 0.3f, 0.3f, 1f), "Patches not applied - check log");
        }
    }
}
