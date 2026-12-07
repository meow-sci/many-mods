using HarmonyLib;
using KSA;

namespace purrTTY.GameMod.Patches;

/// <summary>
///     Runs purrTTY's per-frame upkeep (the in-world panels' tick, the text caches' trim) at the end of
///     <c>Program.PostRender</c>, the last step of a game frame, instead of in StarMap's <c>AfterOnFrame</c>.
///     That is the same point of the frame (after the frame is submitted, with the game UI shown or hidden), but
///     still inside the frame of the game's profiler, which <c>Program.OnFrame</c> closes before StarMap's postfix
///     runs: only there does the work show as the <c>purrTTY.InWorld.Frame</c> row.
///     <para>
///         Optional: if it does not apply, or on a frame that ends early (loading, a swapchain rebuild),
///         <see cref="TerminalMod.OnAfterFrame"/> runs the upkeep as before, unprofiled.
///     </para>
/// </summary>
[HarmonyPatch(typeof(Program), "PostRender")]
internal static class PostRenderPatch
{
    [HarmonyPostfix]
    public static void Postfix(double dtPlayer) => TerminalMod.Current?.TickFrame(dtPlayer, fromPostRender: true);
}
