using System;
using System.Reflection;
using Brutal.VulkanApi;
using HarmonyLib;
using KSA;
using KSA.Rendering;

namespace MeowSci.ProjectedDecals;

/// <summary>
/// The render seam for a projected-decal pass: a Harmony postfix on
/// <see cref="RenderTarget.ResolveAttachments"/>, a moment in the frame where the resolved
/// single-sample scene depth and the scene colour are both current and neither is bound as an
/// attachment. Calls the consumer's record callback for the main flight viewport only.
/// </summary>
/// <remarks>
/// <para>Each mod that compiles this file has its own copy of this static state and patches under
/// its own Harmony id; several mods' postfixes on the same method simply draw one after another.</para>
/// <para>The pass must run before the sun bloom and the overall bloom: they add the sun's glare into the scene
/// colour, and a decal drawn after them paints its unbloomed colour over the glare, so with the sun behind a
/// vessel every logo stands out of the glow the hull sits in. The flight frame (<c>Program.RenderGame</c>)
/// resolves twice: colour-only (<c>inResolveDepth: false</c>) after the translucent passes and before
/// underwater composition and the blooms, then with depth after the blooms, orbit lines and gizmos. The pass
/// uses the first. Depth is already resolved there: every scene pass's rendering resolves its multisampled
/// depth into <c>DepthImage</c> when it ends (<c>TargetImage</c> carries the resolve view). The editor frame
/// (<c>RenderEditor</c>) resolves once, with depth, before its blooms, so the editor uses that one.</para>
/// <para>The editor renders the SAME offscreen target through the main viewport,
/// so <c>Program.EditorFlag</c> is what keeps a flight-scene decal out of the hangar, unless the consumer sets
/// <see cref="DrawInEditor"/> and composes its editor decals against the editor craft itself.</para>
/// </remarks>
internal static class DecalPassHook
{
    private static Action<CommandBuffer>? _record;
    private static string _tag = "decals";
    private static bool _loggedFault;

    /// <summary>False skips the pass without unpatching (set it while nothing is drawable).</summary>
    internal static volatile bool Active;

    /// <summary>
    /// Also record while the vehicle editor is open. Off by default: a consumer that sets it must publish only
    /// decals on the editor's craft (composed with <c>VehicleEditingSpace.GetMatrixAsmb2Ego</c>) while it is.
    /// </summary>
    internal static bool DrawInEditor
    {
        get => _drawInEditor;
        set => _drawInEditor = value;
    }

    // A property over the field: a consumer that never sets it (Unscience) would otherwise fail CS0649.
    private static volatile bool _drawInEditor;

    private static MethodBase? Target() =>
        AccessTools.Method(typeof(RenderTarget), nameof(RenderTarget.ResolveAttachments),
            new[] { typeof(CommandBuffer), typeof(bool) });

    private static MethodInfo Postfix() =>
        AccessTools.Method(typeof(DecalPassHook), nameof(AfterResolveAttachments))!;

    /// <summary>Installs the postfix; <paramref name="record"/> runs on the main thread inside the frame's recording.</summary>
    internal static void Apply(Harmony harmony, string tag, Action<CommandBuffer> record)
    {
        var original = Target() ?? throw new MissingMethodException(typeof(RenderTarget).FullName,
            nameof(RenderTarget.ResolveAttachments));
        _tag = tag;
        _record = record;
        harmony.Patch(original, postfix: new HarmonyMethod(Postfix()));
    }

    internal static void Remove(Harmony harmony)
    {
        Active = false;
        _record = null;
        if (Target() is { } original)
            harmony.Unpatch(original, Postfix());
    }

    private static void AfterResolveAttachments(RenderTarget __instance, CommandBuffer inCmdBuffer,
        bool inResolveDepth)
    {
        if (!Active || _record is not { } record)
            return;
        try
        {
            bool editor = Program.EditorFlag;
            if (editor && !DrawInEditor)
                return;
            // Before the blooms: the flight frame's colour-only resolve, the editor frame's only one.
            if (inResolveDepth != editor)
                return;
            // Main viewport only: other viewports resolve their own targets with their own cameras,
            // and decal matrices are composed against the main camera.
            if (!ReferenceEquals(__instance, Program.OffscreenTarget)
                || !ReferenceEquals(Program.RenderedViewport, Program.MainViewport))
                return;
            record(inCmdBuffer);
        }
        catch (Exception ex)
        {
            if (!_loggedFault)
            {
                _loggedFault = true;
                Console.WriteLine($"{_tag}: decal pass error (logged once): {ex.Message}");
            }
        }
    }
}
