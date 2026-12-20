using System;
using System.Collections.Generic;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>The folders of the game's enabled mods, in the manifest's load order (docs/complex/integration.md, "Extending with data").</summary>
internal static class ModFolders
{
    public static List<(string Id, string Folder)> Enabled()
    {
        var list = new List<(string, string)>();
        var manifest = ModLibrary.Manifest;
        if (manifest == null) return list;
        foreach (var entry in manifest.Mods)
        {
            if (!entry.Enabled) continue;
            try
            {
                if (ModLibrary.Find(entry.Id) is { } mod && !string.IsNullOrEmpty(mod.DirectoryPath)) list.Add((entry.Id, mod.DirectoryPath));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ooo-launch-complex: launch-complex: mod {entry.Id} has no folder: {ex.Message}");
            }
        }
        return list;
    }
}
