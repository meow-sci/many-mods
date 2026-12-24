using System;
using System.Reflection;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Tears Influenced down while the game still owns its renderer. StarMap unloads mods only after the game has
/// disposed its Vulkan device; freeing the logo renderer then ends the process with an access violation, which no
/// <c>catch</c> can stop.
/// </summary>
internal static class ShutdownHook
{
    private static MethodInfo? _target;
    private static Action? _beforeDispose;

    public static void Apply(Harmony harmony, Action beforeDispose)
    {
        _target = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose), Type.EmptyTypes)
                  ?? throw new MissingMethodException("KSA.Program.Dispose() not found");
        _beforeDispose = beforeDispose;
        harmony.Patch(_target,
            prefix: new HarmonyMethod(typeof(ShutdownHook), nameof(BeforeDispose)) { priority = Priority.First });
    }

    public static void Remove(Harmony harmony)
    {
        if (_target != null)
            harmony.Unpatch(_target, HarmonyPatchType.Prefix, harmony.Id);
        _target = null;
        _beforeDispose = null;
    }

    private static void BeforeDispose()
    {
        // The callback removes this patch, so take it first; the later StarMap unload then finds nothing to free.
        var release = _beforeDispose;
        _beforeDispose = null;
        if (release == null)
            return;
        try
        {
            JobSystems.WaitAll();
            Program.GetRenderer()?.Device.WaitIdle();
            release();
        }
        catch (Exception ex) { Console.WriteLine($"influenced: release before the renderer failed: {ex}"); }
    }
}
