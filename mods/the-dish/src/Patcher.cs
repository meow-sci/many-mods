using System;
using HarmonyLib;
using MeowSci.TheDish.Game;

namespace MeowSci.TheDish;

/// <summary>Installs and removes every Harmony patch of The Dish (docs/upgrade-ksa/mods/the-dish.md lists them).</summary>
internal static class Patcher
{
    public const string HarmonyId = "MeowSci.TheDish";
    private static Harmony? _harmony;

    public static void Patch(DishController controller)
    {
        _harmony = new Harmony(HarmonyId);
        try
        {
            FrameHook.Apply(_harmony, controller.Update);
            SaveHooks.Apply(_harmony, controller);
            BuoyancyHook.Apply(_harmony);
        }
        catch { Unload(); throw; }
    }

    public static void Unload()
    {
        if (_harmony == null) return;
        try { BuoyancyHook.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        try { SaveHooks.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        try { FrameHook.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        _harmony = null;
    }
}
