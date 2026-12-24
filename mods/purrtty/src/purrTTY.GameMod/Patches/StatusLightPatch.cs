using HarmonyLib;
using KSA;

namespace purrTTY.GameMod.Patches;

/// <summary>
///     Makes a Flat Terminal's status light red when it is switched off. KSA colours a part's
///     emissive texels from its <c>PowerConsumer</c> status light (green on, yellow low, blue
///     standby, red out of power or failed) but turns the light off entirely for a consumer that is
///     switched off (state flag 64, "no emissive"). For purrTTY's terminals, off is red instead,
///     like a monitor's standby LED. Other parts are untouched.
///     <para>
///         Postfix on the private static <c>PartTreeRenderData.ComputeOwnerDynamicState</c>, which
///         computes each full part's state flags and emissive colour whenever the vehicle's render
///         states are refreshed. Optional: if it does not apply, a switched-off terminal's light is
///         simply dark.
///     </para>
/// </summary>
[HarmonyPatch(typeof(PartTreeRenderData), "ComputeOwnerDynamicState")]
internal static class StatusLightPatch
{
    /// <summary>The prefix shared by the Flat Terminal parts' ids.</summary>
    internal const string PartIdPrefix = "purrTTY_FlatTerminal";

    // The shader's state bits: 1 << 6 disables the emissive texels, 1 << 7 tints them with the packed
    // RGB emissive colour. Since KSA 6067 (deferred shading) parts write emissive into the g-buffer in
    // Content/Core/Shaders/Mesh/MeshNormalIndirect.frag, which reads the same bits as the forward
    // MeshIndirect.frag (re-checked on 2026.12.16.6121).
    private const int NoEmissive = 1 << 6;
    private const int TintEmissive = 1 << 7;
    private const uint Red = 0xFF0000;

    [HarmonyPostfix]
    public static void Postfix(Part inFullPart, ref int outStateBitFlags, ref uint outEmissiveColor)
    {
        if ((outStateBitFlags & NoEmissive) == 0 ||
            inFullPart?.Template?.Id?.StartsWith(PartIdPrefix, StringComparison.Ordinal) != true)
        {
            return;
        }

        outStateBitFlags = (outStateBitFlags & ~NoEmissive) | TintEmissive;
        outEmissiveColor = Red;
    }
}
