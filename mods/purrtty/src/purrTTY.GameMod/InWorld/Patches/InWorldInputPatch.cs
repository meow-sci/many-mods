using HarmonyLib;
using KSA;
using purrTTY.Display.Diagnostics;
using purrTTY.Logging;

namespace purrTTY.GameMod.InWorld.Patches;

/// <summary>
///     Harmony postfix on <c>Program.OnDrawUiConsole</c> that runs the in-world panels' click-to-focus
///     and input forwarding (<see cref="InWorldTerminalManager.TickInput"/>) every frame. StarMap's
///     <c>OnAfterGui</c> is a postfix on <c>Program.OnDrawUiViewports</c>, which KSA skips while the
///     game UI is hidden (F2, <c>Program.DrawUI</c> false), so panels could not be clicked or typed
///     into then. <c>OnDrawUiConsole</c> is called every frame whatever <c>DrawUI</c> is, after the
///     game's UI and before <c>ImGui.Render</c>, so ImGui's IO (clicks, typed characters) is still
///     this frame's.
///     <para>
///         Optional: if it does not apply, <see cref="Applied"/> stays false and
///         <see cref="InWorldTerminalManager.OnAfterGui"/> runs the input as before (UI shown only).
///     </para>
/// </summary>
[HarmonyPatch(typeof(Program), "OnDrawUiConsole")]
internal static class InWorldInputPatch
{
    /// <summary>True once Harmony has applied this patch (OnAfterGui then leaves the input to it).</summary>
    internal static bool Applied { get; private set; }

    /// <summary>Called by the patcher after the patch applied.</summary>
    internal static void MarkApplied() => Applied = true;

    /// <summary>Forgets the applied state (the patches were removed).</summary>
    internal static void Reset() => Applied = false;

    [HarmonyPostfix]
    public static void Postfix()
    {
        if (!InWorldTerminalManager.Active)
        {
            return;
        }

        using var zone = GameProfiler.Cpu(CpuRow.InWorldInput);
        try
        {
            InWorldTerminalManager.Instance?.TickInput();
        }
        catch (Exception ex)
        {
            ModLog.Log.Debug($"purrTTY in-world input error: {ex.Message}");
        }
    }
}
