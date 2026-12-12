using System;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;

namespace MeowSci.ThugLife;

/// <summary>
/// Harmony postfix that injects per-frame thug-life quad draws into KSA's offscreen main pass. Each consuming mod
/// calls <see cref="Apply"/> / <see cref="Remove"/> on its own Harmony instance; the postfix is this copy's own
/// method and dispatches to this copy's <see cref="ThugLifeRenderManager.Instance"/>, so two mods' postfixes on
/// the same method each draw only their own entries. <see cref="Apply"/> twice is a no-op, never a second patch.
/// </summary>
internal static class ThugLifeRenderPatches
{
    private static Harmony? _installedOn;

    public static bool Installed => _installedOn != null;

    public static void Apply(Harmony harmony)
    {
        if (_installedOn != null) return;

        var original = AccessTools.Method(
            typeof(SuperMeshRenderSystem),
            nameof(SuperMeshRenderSystem.RenderMainPass));
        if (original == null)
            throw new MissingMethodException(
                typeof(SuperMeshRenderSystem).FullName,
                nameof(SuperMeshRenderSystem.RenderMainPass));

        var postfixMethod = AccessTools.Method(typeof(ThugLifeRenderPatches), nameof(RenderMainPassPostfix));
        if (postfixMethod == null)
            throw new MissingMethodException(typeof(ThugLifeRenderPatches).FullName, nameof(RenderMainPassPostfix));

        harmony.Patch(original, postfix: new HarmonyMethod(postfixMethod));
        _installedOn = harmony;
    }

    public static void Remove(Harmony harmony)
    {
        if (!ReferenceEquals(_installedOn, harmony)) return;
        var original = AccessTools.Method(
            typeof(SuperMeshRenderSystem),
            nameof(SuperMeshRenderSystem.RenderMainPass));
        var postfix = AccessTools.Method(typeof(ThugLifeRenderPatches), nameof(RenderMainPassPostfix));
        if (original != null && postfix != null)
            harmony.Unpatch(original, postfix);
        _installedOn = null;
    }

    private static void RenderMainPassPostfix(CommandBuffer commandBuffer)
    {
        if (!ThugLifeRenderManager.Active) return;
        var manager = ThugLifeRenderManager.Instance;
        try
        {
            manager?.RecordDraws(commandBuffer);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{manager?.Tag ?? "thug-life"}: render postfix error: {ex.Message}");
        }
    }
}
