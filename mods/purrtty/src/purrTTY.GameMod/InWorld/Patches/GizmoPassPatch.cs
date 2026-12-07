using System.Linq;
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
///     <para>
///         It is also withdrawn when another owner has a prefix on <c>GizmoPass.Run</c> that can skip
///         it (<see cref="HasForeignSkippingPrefix"/>): a prefix returning false skips the method and
///         every prefix after it, so the panels would silently never draw. The macOS port's
///         <c>KsaMetal.Hooks</c> <c>OverlaySkip</c> does exactly that whenever no gizmo is on screen,
///         and with it also skips the MSAA copy-back and colour resolve, so drawing here could not
///         work there at all. The translucency hook (bloomed, but visible) then draws the main view.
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

    /// <summary>
    ///     True when a prefix on <c>GizmoPass.Run</c> owned by someone other than <paramref name="ownId"/>
    ///     returns <c>bool</c>, so it may skip the pass (and this patch's prefix with it).
    /// </summary>
    internal static bool HasForeignSkippingPrefix(string ownId, out string owners)
    {
        var original = AccessTools.Method(typeof(GizmoPass), nameof(GizmoPass.Run));
        var info = original == null ? null : Harmony.GetPatchInfo(original);
        var foreign = info?.Prefixes
            .Where(p => p.owner != ownId && p.PatchMethod.ReturnType == typeof(bool))
            .Select(p => p.owner)
            .Distinct()
            .ToList();
        owners = foreign is { Count: > 0 } ? string.Join(", ", foreign) : "";
        return owners.Length > 0;
    }

    /// <summary>Forgets the applied state (the patches were removed).</summary>
    internal static void Reset() => Applied = false;
}
