using Brutal.ImGuiApi;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.DontStifleMeLib;

/// <summary>
/// ImGui surface for dont-stifle-me's scale and editor value-limit controls: the panel in the Unscience Toolbox and
/// the <c>Mods &gt; Unscience &gt; Don't Stifle Me</c> submenu (<see cref="DontStifleMeMenu"/>).
/// </summary>
public sealed partial class DontStifleMeSubmod : ISubmod, IModsMenuEntries
{
    public string Name => "Don't Stifle Me - Editor Limits";
    public string Tooltip => "Removes restrictive vehicle-editor scale and configurable-value limits.";

    public string MenuLabel => DontStifleMeMenu.Label;
    public void DrawMenuEntries() => DontStifleMeMenu.DrawEntries();

    public void Initialize() { }
    public void Update(double dt) { }
    public void Dispose() { }

    public void RenderContent()
    {
        ConsoleUi.Section("Part scale", first: true);
        ConsoleUi.CheckboxRow("No scale limits", "stifle-enabled", ref EditorScaleSettings.Enabled,
            "Scales parts past 0.5x to 2x, and per axis with the gizmo. Off is the stock editor.");
        ImGui.BeginDisabled(!EditorScaleSettings.Enabled);
        ConsoleUi.CheckboxRow("Snap", "stifle-snap", ref EditorScaleSettings.Snap, "Drags stop every 0.25 m of diameter, as in the stock editor.");
        ImGui.EndDisabled();

        ConsoleUi.Section("Part values");
        if (ConsoleUi.CheckboxRow("jpl said no clamps", "stifle-no-clamps", ref EditorLimitSettings.JplSaidNoClamps,
                "Wider ranges for values in the editor. Now: parachute diameter from 2 to 1000 m.") &&
            !EditorLimitSettings.JplSaidNoClamps)
            EditorValueLimitPatches.RestoreTrackedBounds();

        if (!EditorScalePatches.IsApplied || !EditorValueLimitPatches.IsApplied)
        {
            ConsoleUi.Gap();
            ConsoleUi.Error("The editor patches did not load. See the game log.");
        }
    }
}
