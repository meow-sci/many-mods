using System;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Saved designs (the game's "vehicle saves"): every save of a design goes through
/// <c>UncompressedVehicleSave.FromRootPart</c> and every load (editor, launch menu and its preview, Open in Editor)
/// through <c>UncompressedVehicleSave.Load</c>. Postfixes on both tell <see cref="BrandingLayer"/> which design a part
/// tree is, so its logos can be saved with it, brought back into the editor and given to a launched vessel.
/// </summary>
internal static class DesignHooks
{
    /// <summary>A design was saved: name, save folder, the tree saved.</summary>
    public static event Action<string, string, PartTree>? Saved;

    /// <summary>A design was read: name, save folder, the new tree.</summary>
    public static event Action<string, string, PartTree>? Loaded;

    private static MethodInfo? _saveTarget, _savePostfix, _loadTarget, _loadPostfix;

    public static void Apply(Harmony harmony)
    {
        _saveTarget = AccessTools.Method(typeof(UncompressedVehicleSave), nameof(UncompressedVehicleSave.FromRootPart),
            [typeof(PartTree), typeof(string)]);
        _savePostfix = AccessTools.Method(typeof(DesignHooks), nameof(AfterSave));
        _loadTarget = AccessTools.Method(typeof(UncompressedVehicleSave), nameof(UncompressedVehicleSave.Load),
            [typeof(IViewport)]);
        _loadPostfix = AccessTools.Method(typeof(DesignHooks), nameof(AfterLoad));
        if (_saveTarget != null && _loadTarget != null)
        {
            harmony.Patch(_saveTarget, postfix: new HarmonyMethod(_savePostfix));
            harmony.Patch(_loadTarget, postfix: new HarmonyMethod(_loadPostfix));
        }
        else
        {
            _saveTarget = _loadTarget = null;
            Console.WriteLine("influenced: vehicle save methods not found; designs will not keep their logos");
        }
    }

    public static void Remove(Harmony harmony)
    {
        if (_saveTarget != null) harmony.Unpatch(_saveTarget, _savePostfix);
        if (_loadTarget != null) harmony.Unpatch(_loadTarget, _loadPostfix);
        _saveTarget = _loadTarget = null;
        Saved = null;
        Loaded = null;
    }

    private static void AfterSave(PartTree tree, UncompressedVehicleSave? __result)
    {
        if (__result == null)
            return;
        try { Saved?.Invoke(__result.Id, __result.Directory.FullName, tree); }
        catch (Exception ex) { Console.WriteLine($"influenced: design save handler: {ex.Message}"); }
    }

    private static void AfterLoad(UncompressedVehicleSave __instance, PartTree? __result)
    {
        if (__result == null)
            return;
        try { Loaded?.Invoke(__instance.Id, __instance.Directory.FullName, __result); }
        catch (Exception ex) { Console.WriteLine($"influenced: design load handler: {ex.Message}"); }
    }
}
