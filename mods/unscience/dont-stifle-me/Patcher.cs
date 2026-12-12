using System;
using HarmonyLib;
using MeowSci.KsaAbstractions;
using MeowSci.DontStifleMeLib;

namespace MeowSci.DontStifleMe;

internal static class Patcher
{
    private static Harmony? _harmony;

    public static void Patch()
    {
        try
        {
            _harmony = new Harmony("dont-stifle-me");
            HotkeyGuard.Patch(_harmony);
            EditorScalePatches.Apply(_harmony);
            EditorValueLimitPatches.Apply(_harmony);
            // Mods > Don't Stifle Me (shared/ModsMenu); inside unscience the same entries are
            // Mods > Unscience > Don't Stifle Me, drawn by the host.
            ModsMenu.ModsMenu.Install(_harmony, DontStifleMeMenu.Label, DontStifleMeMenu.DrawEntries,
                error => Console.WriteLine($"dont-stifle-me: menu draw failed: {error.Message}"));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"dont-stifle-me: Error applying patches: {ex.Message}");
        }
    }

    public static void Unload()
    {
        try
        {
            if (_harmony != null)
            {
                HotkeyGuard.Unpatch(_harmony);
                var hook = ModsMenu.ModsMenu.Hook;
                ModsMenu.ModsMenu.Uninstall();
                if (hook != null) _harmony.Unpatch(hook, HarmonyPatchType.Postfix, _harmony.Id);
                EditorValueLimitPatches.Remove(_harmony);
                EditorScalePatches.Remove(_harmony);
            }
            _harmony = null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"dont-stifle-me: Error removing patches: {ex.Message}");
        }
    }
}
