using System;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Game saves: the logos on vessels belong to the save they were placed in, written as <c>influenced.json</c> into
/// the save's own folder (beside Unscience's <c>unscience.json</c>) and read back when that save loads.
/// </summary>
/// <remarks>
/// <para>Four postfixes, none of which defers or replaces the game's own work, so they sit beside other mods' save
/// hooks (Unscience defers loads to a frame boundary and replays them; these only run when the original ran):</para>
/// <list type="bullet">
/// <item><c>UncompressedSave.Write</c>, on success: the save folder now holds this save (the game replaces the
/// whole folder first), so our file goes in after it.</item>
/// <item><c>Universe.CreateSystem</c> (a new game, a star-system switch) and <c>Universe.DeserializeSave</c> (any
/// save load): the world was replaced, so no logo of the old one stays.</item>
/// <item><c>UncompressedSave.ApplyLoaded</c>: the save's world is in place (also when a load waited for a
/// star-system switch), so its logos are read from its folder.</item>
/// </list>
/// </remarks>
internal static class SaveHooks
{
    /// <summary>A game save was written to this folder.</summary>
    public static event Action<string>? Written;

    /// <summary>A game save from this folder is now the world.</summary>
    public static event Action<string>? Loaded;

    /// <summary>The world was replaced (a new game, a system switch or a save load starting).</summary>
    public static event Action? WorldReplaced;

    private static readonly (MethodInfo Target, MethodInfo Patch)[] Patches = new (MethodInfo, MethodInfo)[4];
    private static int _applied;

    public static void Apply(Harmony harmony)
    {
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
        for (var i = _applied - 1; i >= 0; i--)
            harmony.Unpatch(Patches[i].Target, Patches[i].Patch);
        _applied = 0;
        Written = null;
        Loaded = null;
        WorldReplaced = null;
    }

    private static void Patch(Harmony harmony, MethodInfo? target, string postfix)
    {
        var patch = AccessTools.Method(typeof(SaveHooks), postfix);
        if (target == null)
            throw new MissingMethodException($"influenced: save hook target for {postfix} not found");
        harmony.Patch(target, postfix: new HarmonyMethod(patch));
        Patches[_applied++] = (target, patch);
    }

    private static void AfterWrite(UncompressedSave __instance, bool __result, bool __runOriginal)
    {
        if (__runOriginal && __result)
            Raise(Written, __instance.Directory.FullName, "save write");
    }

    private static void AfterWorldReplaced(bool __runOriginal)
    {
        if (!__runOriginal || WorldReplaced is not { } handlers)
            return;
        try { handlers(); }
        catch (Exception ex) { Console.WriteLine($"influenced: world replaced handler: {ex.Message}"); }
    }

    private static void AfterApplyLoaded(UncompressedSave __instance, bool __runOriginal)
    {
        if (__runOriginal)
            Raise(Loaded, __instance.Directory.FullName, "save load");
    }

    private static void Raise(Action<string>? handlers, string folder, string what)
    {
        if (handlers == null)
            return;
        try { handlers(folder); }
        catch (Exception ex) { Console.WriteLine($"influenced: {what} handler: {ex.Message}"); }
    }
}
