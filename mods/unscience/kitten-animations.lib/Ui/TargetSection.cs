using System;
using System.Collections.Generic;
using KSA;
using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib.Ui;

/// <summary>Filterable selector for choosing which live EVA kitten the panel drives.</summary>
internal static class TargetSection
{
    private static readonly ConsoleFilterCombo Combo = new("ka-target");

    public static bool Render(
        IReadOnlyList<KittenEva> kittens,
        KittenEva? controlledKitten,
        string? selectedKittenId,
        out string? newSelectedKittenId)
    {
        newSelectedKittenId = selectedKittenId;
        int current = -1;
        for (int i = 0; i < kittens.Count; i++)
            if (string.Equals(kittens[i].Id, selectedKittenId, StringComparison.Ordinal)) current = i;

        string follow = $"The controlled kitten ({controlledKitten?.Id ?? "none"})";
        string preview = selectedKittenId == null ? follow : $"{selectedKittenId} (not on EVA)";
        if (!Combo.Row("Kitten", kittens, static k => k.Id, current, out int picked, preview, follow,
                "Each kitten keeps what you set until you clear it.")) return false;
        newSelectedKittenId = picked < 0 ? null : kittens[picked].Id;
        return !string.Equals(newSelectedKittenId, selectedKittenId, StringComparison.Ordinal);
    }
}
