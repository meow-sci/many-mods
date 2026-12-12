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
    /// <param name="directory">The save's folder, or null when the data did not come from a save file.</param>
    internal void RestorePieces(UniverseData? data, string? directory)
    {
        try
        {
            _lastPieceLoad = default;
            string[] needed = SavedPieceData.Referenced(data);
            if (needed.Length == 0) return;
            int restored = 0;
            try
            {
                (restored, var problems) = RuntimeFragmentAssets.RestorePieces(needed, directory);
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
    internal JsonObject AgentPieces(bool? save, bool delete)
    {
        if (save is { } value) _settings.SaveSlicedPieces = value;
        var result = delete ? DeleteSavedPieces() : default;
        _savedPieceUsage = null;
        var usage = SavedPieceUsage();
        return new()
        {
            ["save"] = _settings.SaveSlicedPieces, ["saves"] = usage.Saves, ["libraryFiles"] = usage.LibraryFiles,
            ["bytes"] = usage.Bytes, ["deletedSaves"] = result.Deleted.Saves, ["deletedLibraryFiles"] = result.Deleted.LibraryFiles,
            ["failed"] = result.Failed, ["loadNeeded"] = _lastPieceLoad.Needed, ["loadRestored"] = _lastPieceLoad.Restored,
            ["loadMissing"] = _lastPieceLoad.Missing, ["status"] = _savedPieceStatus,
        };
    }
}
