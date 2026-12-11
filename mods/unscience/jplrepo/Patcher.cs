using System;
using HarmonyLib;
using MeowSci.KsaAbstractions;

namespace MeowSci.JplRepo;

internal static class Patcher
{
    internal const string MenuLabel = "JPL Repo";

    private static Harmony? _harmony = new Harmony("jplrepo");

    public static void Patch()
    {
        try
        {
            if (_harmony == null) return;
            // Mods > JPL Repo: the cheer plays inside its submenu in StarMap's Mods menu (shared/ModsMenu). It used
            // to be drawn as top-level menu-bar headers, which needed a DrawMenuBar transpiler and a cursor-restoring
            // DrawProgramMenusHook prefix to sit beside the game's menus; inside a submenu neither is needed.
            ModsMenu.ModsMenu.Install(_harmony, MenuLabel, MenuBarAnimation.Draw,
                error => Console.WriteLine($"jplrepo: menu draw failed: {error.Message}"));
            HotkeyGuard.Patch(_harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"jplrepo: Error applying patches: {ex.Message}");
        }
    }

    public static void Unload()
    {
        try
        {
            ModsMenu.ModsMenu.Uninstall();
            if (_harmony != null) HotkeyGuard.Unpatch(_harmony);
            _harmony?.UnpatchAll("jplrepo");
            _harmony = null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"jplrepo: Error removing patches: {ex.Message}");
        }
    }
}
