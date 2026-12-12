using System.Collections.Generic;
using Brutal.ImGuiApi;
using MeowSci.KsaAbstractions;
using MeowSci.KsaAbstractions.Persistence;
using MeowSci.Ui;

namespace MeowSci.YouDidntSeeAnythingLib;

/// <summary>Controls the optional UI replay while the game HUD is hidden.</summary>
public sealed class YouDidntSeeAnythingSubmod : ISubmod, ISaveParticipantSource
{
    public string Name => "You Didn't See Anything";
    public string Tooltip => "Keeps windows on screen when F2 hides the game's interface.";

    public void Initialize() { }
    public void Update(double dt) { }
    public void Dispose() => VisibilitySettings.Reset();

    public void RenderContent()
    {
        ConsoleUi.Section("When F2 hides the game's UI", first: true);
        ConsoleUi.CheckboxRow("Keep windows visible", "seeing-enabled", ref VisibilitySettings.Enabled,
            "Goes on drawing the game's and the mods' windows. Off is the normal F2.");
        ImGui.BeginDisabled(!VisibilitySettings.Enabled);
        ConsoleUi.CheckboxRow("Detached windows only", "seeing-detached", ref VisibilitySettings.DetachedOnly,
            "Only windows dragged out of the main game window.");
        ConsoleUi.CheckboxRow("Hide stock gauges", "seeing-gauges", ref VisibilitySettings.HideGauges);
        ImGui.EndDisabled();
        if (!HiddenUiVisibilityPatches.IsApplied || !NativeWindowFilter.IsReady)
        {
            ConsoleUi.Gap();
            ConsoleUi.Error("Unavailable: its patches did not load. See the game log.");
        }
    }

    public IEnumerable<ISaveParticipant> SaveParticipants => new[]
    {
        VisibilitySettings.CreateParticipant()
    };
}
