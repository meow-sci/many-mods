using System.Text.Json.Nodes;
using KSA;
using Purr2D2.Persistence;
using Purr2D2.Rendering;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    private bool _confirmPieceDeletion;
    private SlicePieceUsage? _savedPieceUsage; // Null until measured again; looking at the disk every frame would cost time.
    private string _savedPieceStatus = "";
    private (int Needed, int Restored, int Missing) _lastPieceLoad;

    /// <summary>After the game wrote a save. A failure leaves a good save without pieces.</summary>
    internal void SavePieces(UniverseData data, string directory)
    {
        if (!_settings.SaveSlicedPieces) return;
        _savedPieceUsage = null;
        try
        {
            var (saved, skipped) = RuntimeFragmentAssets.SavePieces(data, directory);
            if (saved + skipped == 0) return;
            _savedPieceStatus = $"Saved {PieceCountLabel(saved)} with the game." + (skipped > 0 ? $" {skipped} could not be saved." : "");
            Console.WriteLine("[purr2d2] " + _savedPieceStatus);
        }
        catch (Exception error)
        {
            _savedPieceStatus = "The game was saved, but its sliced pieces were not: " + error.Message;
            Console.WriteLine("[purr2d2] " + _savedPieceStatus);
            TimedAlert.CreateWarning("Purr2D2 could not save the sliced pieces", 8.0);
        }
    }

    /// <summary>
    /// Before the game builds the vehicles of a save: loads the pieces it needs and takes out those that are not there,
    /// so the rest loads normally. Never throws.
    /// </summary>
    /// <param name="load">The save, or null when the data did not come from a save file.</param>
    internal void RestorePieces(UniverseData? data, KittenSaveSession.FileLoad? load)
    {
        try
        {
            _lastPieceLoad = default; _savedPieceStatus = "";
            string[] needed = SavedPieceData.Referenced(data);
            if (load is { State: not SaveDataState.Current }) { IgnorePieces(data, load, needed); return; }
            if (needed.Length == 0) return;
            int restored = 0;
            try
            {
                (restored, var problems) = RuntimeFragmentAssets.RestorePieces(needed, load?.Directory);
                foreach (string problem in problems.Take(20)) Console.WriteLine("[purr2d2] Leaving out a sliced piece: " + problem);
                if (problems.Count > 20) Console.WriteLine($"[purr2d2] ... and {problems.Count - 20} more.");
            }
            catch (Exception error) { Report("Loading sliced pieces", error); }
            var (vessels, parts) = SavedPieceData.Prune(data, RuntimeFragmentAssets.IsAvailable);
            _lastPieceLoad = (needed.Length, restored, vessels + parts);
            _savedPieceStatus = vessels + parts == 0 ? $"Loaded a save with {PieceCountLabel(needed.Length)}."
                : $"Loaded a save without {PieceCountLabel(vessels + parts)} that could not be loaded.";
            Console.WriteLine($"[purr2d2] {_savedPieceStatus} {restored} read from disk.");
        }
        catch (Exception error) { Report("Checking a save for sliced pieces", error); }
    }

    /// <summary>A save of another version loads as if the mod had stored nothing. What an older one left on disk goes too.</summary>
    private void IgnorePieces(UniverseData? data, KittenSaveSession.FileLoad load, string[] needed)
    {
        var (vessels, parts) = SavedPieceData.Prune(data, _ => false);
        _lastPieceLoad = (needed.Length, 0, vessels + parts);
        var deleted = load.State == SaveDataState.Outdated
            ? SlicePieceFiles.DeleteSave(load.Directory, RuntimeFragmentAssets.PieceLibrary, needed).Deleted : default;
        if (deleted.Any) _savedPieceUsage = null;
        if (needed.Length == 0 && !deleted.Any) return;
        _savedPieceStatus = load.State == SaveDataState.Outdated
            ? $"This save is from an older version: left out {PieceCountLabel(vessels + parts)}" + (deleted.Any ? $" and deleted {PieceSizeLabel(deleted)} of old files." : ".")
            : load.State == SaveDataState.Newer ? $"This save is from a newer version: left out {PieceCountLabel(vessels + parts)}."
            : $"Loaded a save without {PieceCountLabel(vessels + parts)}: its Purr2D2 data could not be read.";
        Console.WriteLine("[purr2d2] " + _savedPieceStatus);
    }

    internal (SlicePieceUsage Deleted, int Failed) DeleteSavedPieces()
    {
        var result = SlicePieceFiles.DeleteAll(GameSaves.SaveFolderPath, RuntimeFragmentAssets.PieceLibrary);
        _savedPieceUsage = null;
        _savedPieceStatus = result.Deleted.Any ? $"Deleted {PieceSizeLabel(result.Deleted)} of saved pieces." : "There was nothing to delete.";
        if (result.Failed > 0) _savedPieceStatus += $" Files that could not be deleted: {result.Failed}.";
        Console.WriteLine("[purr2d2] " + _savedPieceStatus);
        return result;
    }

    internal SlicePieceUsage SavedPieceUsage() => _savedPieceUsage
        ??= SlicePieceFiles.Measure(GameSaves.SaveFolderPath, RuntimeFragmentAssets.PieceLibrary);

    /// <summary>The harness's view of the same setting, figures and button.</summary>
    internal JsonObject AgentPieces(bool? save, bool delete, string? relabel, int version)
    {
        if (relabel != null) KittenSaveStorage.Relabel(Path.Combine(GameSaves.SaveFolderPath, Path.GetFileName(relabel)), SaveData.Version + version);
        if (save is { } value) _settings.SaveSlicedPieces = value;
        var result = delete ? DeleteSavedPieces() : default;
        _savedPieceUsage = null;
        var usage = SavedPieceUsage();
        return new()
        {
            ["save"] = _settings.SaveSlicedPieces, ["saves"] = usage.Saves, ["libraryFiles"] = usage.LibraryFiles,
            ["bytes"] = usage.Bytes, ["deletedSaves"] = result.Deleted.Saves, ["deletedLibraryFiles"] = result.Deleted.LibraryFiles,
            ["failed"] = result.Failed, ["loadNeeded"] = _lastPieceLoad.Needed, ["loadRestored"] = _lastPieceLoad.Restored,
            ["loadMissing"] = _lastPieceLoad.Missing, ["kittenChoices"] = SceneSaves.Profiles.Capture().Kittens.Count, ["status"] = _savedPieceStatus,
        };
    }
}
