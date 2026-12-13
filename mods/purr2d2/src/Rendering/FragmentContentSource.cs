using System.Reflection;
using HarmonyLib;
using KSA;

namespace Purr2D2.Rendering;

/// <summary>Runs the mod's setup at the two moments of the native content pipeline that it depends on.</summary>
internal static class FragmentContentSource
{
    private const string ModId = "purr2d2";
    private static Action<KSA.Mod>? _initialize;
    private static Action? _complete;
    private static bool _sourceRead, _completed;

    internal static void InstallSourceHook(Harmony harmony, Action<KSA.Mod> initialize, Action complete)
    {
        if (_initialize != null) return;
        // A late installation cannot recover the native source/reset/resolve order.
        var sourceField = typeof(ModLibrary).GetField("_bootSource", BindingFlags.Static | BindingFlags.NonPublic);
        if (sourceField?.FieldType != typeof(ContentSource))
            throw new MissingFieldException("The native startup content-source contract changed.");
        if (_sourceRead || sourceField.GetValue(null) != null || ModLibrary.Find(ModId) != null)
            throw new InvalidOperationException("Purr2d2 must load before KSA prepares its content source; restart with a loader that invokes BeforeMain before content preparation.");
        var read = typeof(ContentLoader).GetMethod(nameof(ContentLoader.ReadSource),
            [typeof(string), typeof(string), typeof(ModManifest), typeof(ContentErrors), typeof(IContentLoadProgress)])
            ?? throw new MissingMethodException("The native startup content-source seam changed.");
        var load = typeof(ModLibrary).GetMethod(nameof(ModLibrary.LoadAll), [typeof(IContentLoadProgress)])
            ?? throw new MissingMethodException("The native content-load completion seam changed.");
        _initialize = initialize;
        _complete = complete;
        try
        {
            harmony.Patch(read, postfix: new HarmonyMethod(typeof(FragmentContentSource), nameof(AfterReadSource)));
            harmony.Patch(load, postfix: new HarmonyMethod(typeof(FragmentContentSource), nameof(AfterLoadAll)));
        }
        catch
        {
            harmony.Unpatch(read, HarmonyPatchType.Postfix, harmony.Id);
            harmony.Unpatch(load, HarmonyPatchType.Postfix, harmony.Id);
            _initialize = null; _complete = null;
            throw;
        }
    }

    private static void AfterReadSource(ContentSource __result)
    {
        var mod = __result.Mods.SingleOrDefault(m => m.Id == ModId);
        if (mod == null) return;
        if (_sourceRead)
            throw new InvalidOperationException("Purr2d2's native content source was read twice. Restart the game.");
        _initialize!(mod); // Reserves mesh capacity before any payload loader can allocate meshes.
        _sourceRead = true;
    }

    private static void AfterLoadAll(bool __runOriginal)
    {
        // A skipped native load must not install runtime patches into unloaded content.
        if (!__runOriginal || !_sourceRead || _completed) return;
        _completed = true;
        _complete!();
    }

    internal static void RemoveSourceHook()
    {
        _initialize = null;
        _complete = null;
        // Read status is deliberately retained: late hot reload cannot reserve a new
        // mesh arena safely or reconstruct a source that the host has already consumed.
    }
}
