using System;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.TheDish.Game;

/// <summary>
/// Game saves: <c>the-dish.json</c> goes into a save's own folder after the game wrote it, and is read back when that
/// save's world is in place. Four postfixes (the same seams Influenced uses), none of which defers or replaces the
/// game's own work, so they sit beside other mods' save hooks.
/// </summary>
internal static class SaveHooks
{
    private static readonly (MethodInfo Target, MethodInfo Patch)[] Patches = new (MethodInfo, MethodInfo)[4];
    private static int _applied;
    private static DishController? _controller;

    public static int Applied => _applied;

    public static void Apply(Harmony harmony, DishController controller)
    {
        _controller = controller;
        Patch(harmony, AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write), Type.EmptyTypes),
            nameof(AfterWrite));
        Patch(harmony, AccessTools.Method(typeof(Universe), nameof(Universe.CreateSystem), [typeof(string)]),
            nameof(AfterWorldReplaced));
        Patch(harmony, AccessTools.Method(typeof(Universe), nameof(Universe.DeserializeSave), [typeof(UniverseData)]),
            nameof(AfterWorldReplaced));
        Patch(harmony, AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded", Type.EmptyTypes),
            nameof(AfterApplyLoaded));
    }

    public static void Remove(Harmony harmony)
    {
        for (int i = _applied - 1; i >= 0; i--) harmony.Unpatch(Patches[i].Target, Patches[i].Patch);
        _applied = 0;
        _controller = null;
    }

    private static void Patch(Harmony harmony, MethodInfo? target, string postfix)
    {
        if (target == null) throw new MissingMethodException($"the-dish: save hook target for {postfix} not found");
        MethodInfo patch = AccessTools.Method(typeof(SaveHooks), postfix);
        harmony.Patch(target, postfix: new HarmonyMethod(patch));
        Patches[_applied++] = (target, patch);
    }

    private static void AfterWrite(UncompressedSave __instance, bool __result, bool __runOriginal)
    {
        if (__runOriginal && __result) Guard("save", () => _controller?.OnGameSaved(__instance.Directory.FullName));
    }

    private static void AfterWorldReplaced(bool __runOriginal)
    {
        if (__runOriginal) Guard("world change", () => _controller?.OnWorldReplaced());
    }

    private static void AfterApplyLoaded(UncompressedSave __instance, bool __runOriginal)
    {
        if (__runOriginal) Guard("load", () => _controller?.OnGameLoaded(__instance.Directory.FullName));
    }

    private static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { Console.WriteLine($"the-dish: {what}: {ex.Message}"); }
    }
}
