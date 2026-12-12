using System;
using HarmonyLib;
using MeowSci.TheDish.Game;
using MeowSci.TheDish.Ui;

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
        // Only a second place for the window's controls: without it the dishes still turn.
        try { DishPartMenu.Apply(_harmony, controller); }
        catch (Exception ex) { DishPartMenu.Remove(_harmony); Console.WriteLine($"the-dish: no controls on the part: {ex.Message}"); }
        // Looks only: without it some of the game's rows in the dish's window start left of the others.
        try { DishPartRows.Apply(_harmony); }
        catch (Exception ex) { DishPartRows.Remove(_harmony); Console.WriteLine($"the-dish: part rows not aligned: {ex.Message}"); }
    }

    public static void Unload()
    {
        if (_harmony == null) return;
        try { DishPartRows.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        try { DishPartMenu.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        try { BuoyancyHook.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        try { SaveHooks.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        try { FrameHook.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"the-dish: unpatch: {ex}"); }
        _harmony = null;
    }
}
