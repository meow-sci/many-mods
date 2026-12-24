using System;
using System.Reflection;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;

namespace MeowSci.ThugLife;

/// <summary>
/// Harmony postfix that injects per-frame thug-life quad draws into KSA's offscreen main pass. Each consuming mod
/// calls <see cref="Apply"/> / <see cref="Remove"/> on its own Harmony instance; the postfix is this copy's own
/// method and dispatches to this copy's <see cref="ThugLifeRenderManager.Instance"/>, so two mods' postfixes on
/// the same method each draw only their own entries. <see cref="Apply"/> twice is a no-op, never a second patch.
/// A prefix on <c>Program.Dispose</c> frees this copy's GPU objects while the game still owns its Vulkan device:
/// StarMap unloads mods after the device is gone, and freeing them then ends the process with an access violation.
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

        var dispose = DisposeTarget
            ?? throw new MissingMethodException(typeof(Program).FullName, nameof(Program.Dispose));

        harmony.Patch(original, postfix: new HarmonyMethod(postfixMethod));
        _installedOn = harmony;
        try { harmony.Patch(dispose, prefix: new HarmonyMethod(DisposePrefix)); }
        catch { Remove(harmony); throw; }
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
        if (DisposeTarget is { } dispose)
            harmony.Unpatch(dispose, DisposePrefix);
        _installedOn = null;
    }

    private static MethodInfo? DisposeTarget
        => AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose), Type.EmptyTypes);

    private static MethodInfo DisposePrefix
        => AccessTools.DeclaredMethod(typeof(ThugLifeRenderPatches), nameof(BeforeGameDispose));

    private static void BeforeGameDispose()
    {
        if (ThugLifeRenderManager.Instance is not { } manager) return;
        try
        {
            JobSystems.WaitAll();
            Program.GetRenderer()?.Device.WaitIdle();
            manager.Dispose();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{manager.Tag}: release before the renderer failed: {ex}");
        }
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
