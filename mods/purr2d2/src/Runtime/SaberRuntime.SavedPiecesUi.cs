using Purr2D2.Persistence;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    private void DrawSavedPieceSettings()
    {
        Section("Saved Games");
        bool save = _settings.SaveSlicedPieces;
        if (CheckboxRow("Save sliced pieces", "SaveSlicedPieces", ref save,
                "Keeps their meshes with each game you save. Off, pieces are gone once you close the game."))
            _settings.SaveSlicedPieces = save;

        var usage = SavedPieceUsage();
        Readout("On disk", usage.Any ? PieceSizeLabel(usage) : "nothing");
        if (usage.Saves > 0) Readout("Saves with pieces", usage.Saves.ToString());
        if (usage.LibraryFiles > 0) Readout("Files from older versions", usage.LibraryFiles.ToString());
        Gap();
        float width = ButtonColumn(2);
        if (!usage.Any) _confirmPieceDeletion = false;
        Brutal.ImGuiApi.ImGui.BeginDisabled(!usage.Any);
        try { if (ConsoleButton("Delete all saved pieces", width, UiButton.Danger) && usage.Any) _confirmPieceDeletion = true; }
        finally { Brutal.ImGuiApi.ImGui.EndDisabled(); }
        if (_confirmPieceDeletion)
        {
            Gap();
            Hint($"Delete {PieceSizeLabel(usage)} of saved pieces? Your saves still load, without their sliced pieces.");
            Gap();
            if (ConsoleButton("Delete them", width, UiButton.Danger)) { DeleteSavedPieces(); _confirmPieceDeletion = false; }
            ButtonGap();
            if (ConsoleButton("Keep them", width)) _confirmPieceDeletion = false;
        }
        if (_savedPieceStatus.Length > 0) { Gap(); Hint(_savedPieceStatus); }
    }

    private static string PieceSizeLabel(SlicePieceUsage usage) => $"{usage.Bytes / (1024d * 1024):0.#} MiB";

    private static string PieceCountLabel(int count) => count == 1 ? "1 sliced piece" : $"{count} sliced pieces";
}
