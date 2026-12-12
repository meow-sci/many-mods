using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using KSA;
using MeowSci.KsaAbstractions;
using MeowSci.KsaAbstractions.Persistence;
using MeowSci.Ui;

namespace MeowSci.Unscience;

/// <summary>Host wiring only; storage and feature ownership live in the shared/feature libraries.</summary>
internal sealed class UnscienceSaves : IDisposable
{
    private readonly SceneSaveCoordinator _coordinator;
    private readonly ConditionalWeakTable<GameSave, SaveDocument> _captures = new();

    public UnscienceSaves(IEnumerable<ISubmod> submods)
    {
        var participants = submods.SelectMany(submod => submod is ISaveParticipantSource source
            ? source.SaveParticipants : submod is ISaveParticipant participant ? new[] { participant } : Array.Empty<ISaveParticipant>());
        _coordinator = new(participants);
        NativeSaveHooks.Capturing = Capture;
        NativeSaveHooks.Written = Write;
        NativeSaveHooks.WriteFailed = WriteFailed;
        NativeSaveHooks.Loading = Load;
        NativeSaveHooks.Resetting = _coordinator.ResetWorld;
        NativeSaveHooks.Restoring = Restore;
        NativeSaveHooks.LoadFinished = _coordinator.FinishLoad;
        NativeSaveHooks.LoadFailed = error => _coordinator.MarkFailure($"Load failed: {error.Message}");
        NativeSaveHooks.LoadWarning = _coordinator.Report;
    }

    private void Capture(GameSave save)
    {
        _captures.Remove(save);
        using var identities = SavedPartReference.BeginOperation();
        _captures.Add(save, _coordinator.Capture());
    }

    private void Restore()
    {
        using var identities = SavedPartReference.BeginOperation();
        _coordinator.RestoreWorld();
    }

    private void Write(UncompressedSave save)
    {
        if (!_captures.TryGetValue(save, out var document))
        {
            _coordinator.Report("Native save had no matching state capture; Unscience state was not written.");
            return;
        }
        try
        {
            SaveStorage.Write(save.Directory.FullName, document);
            _coordinator.MarkWritten(save.Id);
        }
        catch (Exception ex) { _coordinator.MarkFailure($"KSA saved '{save.Id}', but Unscience state could not be written: {ex.Message}"); }
        finally { _captures.Remove(save); }
    }

    private void WriteFailed(UncompressedSave save)
    {
        _captures.Remove(save);
        _coordinator.MarkFailure($"KSA could not write save '{save.Id}'; Unscience state was not written.");
    }

    private void Load(UncompressedSave save)
    {
        try { _coordinator.PrepareLoad(SaveStorage.Read(save.Directory.FullName)); }
        catch (Exception ex)
        {
            _coordinator.PrepareLoad(null);
            _coordinator.Report($"Loading native save without Unscience state: {ex.Message}");
        }
    }

    /// <summary>What the footer warns about, or null.</summary>
    public string? Problem => !NativeSaveHooks.IsApplied ? "Scene saving unavailable; see the game log."
        : _coordinator.Messages.Count > 0 ? $"{_coordinator.Messages.Count} scene save warnings; see the Toolbox page."
        : null;

    public string Status => _coordinator.Status;

    /// <summary>The Toolbox page's section on scene saves.</summary>
    public void RenderDetails()
    {
        if (!NativeSaveHooks.IsApplied)
        {
            ConsoleUi.Error("Scene saving unavailable; see the game log.");
            return;
        }
        ConsoleUi.Hint("KSA's own Save and Load carry every feature's setup. Keep imported PNG, GLB and sound files installed, and copy them along with a save. Sounds and camera sequences come back stopped.");
        ConsoleUi.Gap();
        ConsoleUi.Readout("Features saved", _coordinator.ParticipantCount.ToString());
        ConsoleUi.Readout("Records not restored", _coordinator.RetainedCount.ToString());
        ConsoleUi.Gap();
        ConsoleUi.Hint(_coordinator.Status);
        if (_coordinator.RetainedCount > 0)
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning("Records that could not be restored stay in future saves.");
            ConsoleUi.Gap();
            if (ConsoleUi.Button("SAVE ONLY THE CURRENT SETUP", ConsoleUi.FullWidth, ConsoleButton.Danger, "unscience-use-current",
                    tip: "Drops those records from the next save on. Save files already written stay as they are until you overwrite them."))
                _coordinator.UseCurrentSetup();
        }
        foreach (string message in _coordinator.Messages)
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning(message);
        }
    }

    public void Dispose()
    {
        NativeSaveHooks.Capturing = null;
        NativeSaveHooks.Written = null;
        NativeSaveHooks.WriteFailed = null;
        NativeSaveHooks.Loading = null;
        NativeSaveHooks.Resetting = null;
        NativeSaveHooks.Restoring = null;
        NativeSaveHooks.LoadFinished = null;
        NativeSaveHooks.LoadFailed = null;
        NativeSaveHooks.LoadWarning = null;
        _coordinator.FinishLoad();
        _captures.Clear();
    }
}
