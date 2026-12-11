using System;
using HarmonyLib;

namespace MeowSci.SpacecatSpiff;

/// <summary>Installs and removes every Spacecat Spiff Harmony patch (docs/upgrade-ksa/mods/spacecat-spiff.md lists them).</summary>
internal static class Patcher
{
    public const string HarmonyId = "MeowSci.SpacecatSpiff";
    private static Harmony? _harmony;

    public static void Patch()
    {
        _harmony = new Harmony(HarmonyId);
        try
        {
            SpiffFrameHook.Apply(_harmony);
            SpiffPatches.Apply(_harmony);
        }
        catch { Unload(); throw; }
        // Optional: a failure here leaves only the Thug Life button disabled.
        SpiffThugLife.Install(_harmony);
    }

    public static void Unload()
    {
        if (_harmony == null) return;
        SpiffThugLife.Uninstall(_harmony);
        try { SpiffPatches.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: unpatch: {ex}"); }
        try { SpiffFrameHook.Remove(_harmony); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: unpatch: {ex}"); }
        finally { _harmony = null; }
    }
}
