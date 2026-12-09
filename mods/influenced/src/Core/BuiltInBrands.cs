using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MeowSci.Influenced.Core;

/// <summary>
/// The brands that ship with the mod (<c>brands/&lt;name&gt;/*.png</c> in the mod folder). Each is copied into the
/// player's brands once and then belongs to the player: renaming, editing or deleting it is never undone, because
/// <see cref="InfluencedSettings.InstalledBuiltInBrands"/> remembers it was installed. Game-free.
/// </summary>
public static class BuiltInBrands
{
    /// <summary>
    /// Copies each shipped brand not yet in <paramref name="installed"/> into <paramref name="store"/>, records it
    /// there and returns the names newly recorded. A player brand of the same name is left alone (and the shipped
    /// one counts as installed). A copy that fails is left for the next start.
    /// </summary>
    public static IReadOnlyList<string> Install(string shippedRoot, BrandStore store, ICollection<string> installed)
    {
        var added = new List<string>();
        if (!Directory.Exists(shippedRoot))
            return added;
        foreach (var source in Directory.EnumerateDirectories(shippedRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(source);
            if (BrandStore.ValidateName(name, out _) == null
                || installed.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                continue;
            var target = Path.Combine(store.Root, name);
            // Assembled in a hidden folder and moved into place, so a half-copied brand never shows up.
            var staging = Path.Combine(store.Root, ".installing-" + name);
            try
            {
                // The player's brand of that name, in any case: folder names are case-sensitive on Linux, so
                // Directory.Exists alone would install "Rocket Co" beside a player's "ROCKET CO".
                if (store.Find(name) == null && !Directory.Exists(target))
                {
                    if (Directory.Exists(staging))
                        Directory.Delete(staging, recursive: true);
                    Directory.CreateDirectory(staging);
                    foreach (var file in Directory.EnumerateFiles(source))
                    {
                        var fileName = Path.GetFileName(file);
                        if (LogoShape.IsImageFile(fileName)
                            || string.Equals(fileName, "brand.json", StringComparison.OrdinalIgnoreCase))
                            File.Copy(file, Path.Combine(staging, fileName));
                    }
                    Directory.Move(staging, target);
                }
                installed.Add(name);
                added.Add(name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.WriteLine($"influenced: installing the built-in brand '{name}' failed: {ex.Message}");
            }
        }
        if (added.Count > 0)
            store.Refresh();
        return added;
    }
}
