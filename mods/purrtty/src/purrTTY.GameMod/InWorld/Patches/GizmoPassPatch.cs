using Brutal.VulkanApi;
using HarmonyLib;
using KSA;

namespace purrTTY.GameMod.InWorld.Patches;

/// <summary>
///     Harmony prefix on <c>GizmoPass.Run</c> that draws the <b>main</b> viewport's in-world panels
///     there instead of after <c>RenderTranslucencyPass</c>. In the flight view KSA runs this pass after
///     its sun and overall bloom, the selected-part outline and the copy back into the MSAA colour
///     image, with the scene depth bound for testing again, so a panel drawn here is depth-tested like
///     before but is not bloomed: bright text no longer smears into its neighbours. Only exposure and
///     tone mapping still apply, and <see cref="Display.KsaSceneOutput"/> inverts those. (In the vehicle
///     editor this pass runs before bloom, as the translucency pass did.)
///     <para>
///         Optional: if it does not apply, <see cref="Applied"/> stays false and
///         <see cref="RenderTranslucencyPassPatch"/> keeps drawing the main viewport too.
///     </para>
/// </summary>
[HarmonyPatch(typeof(GizmoPass), nameof(GizmoPass.Run))]
internal static class GizmoPassPatch
{
    /// <summary>True once Harmony has applied this patch (the translucency hook then skips the main viewport).</summary>
    internal static bool Applied { get; private set; }

    /// <summary>Called by the patcher after the patch applied.</summary>
    internal static void MarkApplied() => Applied = true;

    [HarmonyPrefix]
    public static void Prefix(CommandBuffer commandBuffer, IViewport viewport)
    {
        if (viewport == null || !viewport.IsMain())
        {
            return;
        }

        RenderTranslucencyPassPatch.RecordPanels(commandBuffer, viewport);
    }

    /// <summary>Forgets the applied state (the patches were removed).</summary>
    internal static void Reset() => Applied = false;
}
