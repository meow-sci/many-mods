using System;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.SaveYourselfLib;

public sealed partial class SaveYourselfSubmod
{
    private readonly ImInputString _prefixInput = new(AutoSaveSettings.MaxPrefixLength + 1);
    private string _syncedPrefix = string.Empty;

    private void RenderAutoSavePanel()
    {
        var settings = Controller.Settings;
        SyncPrefixInput(settings.Prefix);

        ConsoleUi.Section("Auto save", first: true);
        bool enabled = settings.Enabled;
        if (ConsoleUi.CheckboxRow("Auto save", "yourself-enabled", ref enabled,
                "Makes a new game save each time. Kept for every game, not in the save."))
            ApplySettings(settings with { Enabled = enabled });
        int interval = settings.IntervalSeconds;
        if (ConsoleUi.DragIntRow("Every", "yourself-interval", ref interval, AutoSaveSettings.MinIntervalSeconds,
                AutoSaveSettings.MaxIntervalSeconds, 1f, " s"))
            ApplySettings(settings with { IntervalSeconds = interval });
        if (ConsoleUi.TextRow("Name starts with", "yourself-prefix", _prefixInput, "Letters, digits, underscores and hyphens.", hint: "autosave_"))
        {
            string sanitized = AutoSaveSettings.SanitizePrefix(_prefixInput.ToString());
            _prefixInput.SetValue(sanitized.AsSpan());
            _syncedPrefix = sanitized;
            ApplySettings(settings with { Prefix = sanitized });
        }
        ConsoleUi.Readout("Next name", Controller.PreviewName());

        ConsoleUi.Gap();
        if (ConsoleUi.Button("SAVE NOW", ConsoleUi.FullWidth, ConsoleButton.Primary, "yourself-save",
                MeowSci.KsaAbstractions.GameSaveProvider.CanSaveNow, "The countdown goes on as it was."))
            Controller.SaveNow();
        ConsoleUi.Gap();
        RenderStatus();
    }

    private void RenderStatus()
    {
        if (!Controller.Settings.Enabled) ConsoleUi.Hint("Auto save is off.");
        else if (Controller.IsWaitingForGame) ConsoleUi.Warning("Waiting for a loaded game, outside the vehicle editor.");
        else ConsoleUi.Hint($"Next auto save in {Math.Ceiling(Controller.SecondsUntilNextSave):0} s.");

        if (Controller.LastSaveName != null) ConsoleUi.Success($"Last save: {Controller.LastSaveName} ({Controller.SaveCount} this scene)");
        if (!string.IsNullOrEmpty(Controller.LastError)) ConsoleUi.Error(Controller.LastError);
    }

    /// <summary>Mirrors restored/reset settings into the text box without fighting live typing.</summary>
    private void SyncPrefixInput(string prefix)
    {
        if (string.Equals(prefix, _syncedPrefix, StringComparison.Ordinal)) return;
        _prefixInput.SetValue(prefix.AsSpan());
        _syncedPrefix = prefix;
    }
}
