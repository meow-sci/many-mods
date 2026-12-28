using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using KSA;

namespace MeowSci.KittenAnimationsLib;

/// <summary>
/// Harmony hook that lets the mod own the kitten's body animation.
/// </summary>
/// <remarks>
/// KittenRenderable.UpdateRenderData re-selects the clip every frame from the locomotion state and
/// then immediately calls AnimatedRenderable.UpdateAnimation to sample it. A prefix on
/// UpdateAnimation is therefore the last point in the frame where an override still lands, and the
/// only one that survives grounded locomotion (idle/walk/run/jump/tumble/ladder/swim) — those modes
/// call SetAnimation unconditionally, so anything set from a StarMap callback is discarded.
///
/// The prefix runs for every AnimatedRenderable in the scene; the registry filters by reference to each
/// registered kitten body or MMU model and returns immediately for anything else.
/// </remarks>
public static class KittenAnimationPatches
{
    private static MethodInfo? _updateAnimation;
    private static MethodInfo? _prefix;
    private static MethodInfo? _draw;
    private static MethodInfo? _drawPrefix;

    /// <summary>Live body and MMU models share a driver per kitten. Owned by the submod.</summary>
    public static IReadOnlyDictionary<AnimatedRenderable, KittenAnimationDriver>? Drivers { get; set; }

    public static void Apply(Harmony harmony)
    {
        _updateAnimation = AccessTools.Method(typeof(AnimatedRenderable), nameof(AnimatedRenderable.UpdateAnimation));
        if (_updateAnimation == null)
            throw new MissingMethodException(typeof(AnimatedRenderable).FullName, nameof(AnimatedRenderable.UpdateAnimation));

        _prefix = AccessTools.Method(typeof(KittenAnimationPatches), nameof(UpdateAnimationPrefix));
        if (_prefix == null)
            throw new MissingMethodException(typeof(KittenAnimationPatches).FullName, nameof(UpdateAnimationPrefix));

        _draw = AccessTools.Method(typeof(AnimatedRenderable), nameof(AnimatedRenderable.Draw))
            ?? throw new MissingMethodException(typeof(AnimatedRenderable).FullName, nameof(AnimatedRenderable.Draw));
        _drawPrefix = AccessTools.Method(typeof(KittenAnimationPatches), nameof(DrawPrefix))
            ?? throw new MissingMethodException(typeof(KittenAnimationPatches).FullName, nameof(DrawPrefix));
        harmony.Patch(_draw, prefix: new HarmonyMethod(_drawPrefix));
        try
        {
            harmony.Patch(_updateAnimation, prefix: new HarmonyMethod(_prefix));
        }
        catch
        {
            harmony.Unpatch(_draw, _drawPrefix);
            throw;
        }

        Console.WriteLine("kitten-animations.lib: patches applied");
    }

    public static void Remove(Harmony harmony)
    {
        if (_updateAnimation != null && _prefix != null)
            harmony.Unpatch(_updateAnimation, _prefix);
        if (_draw != null && _drawPrefix != null)
            harmony.Unpatch(_draw, _drawPrefix);

        _draw = null;
        _drawPrefix = null;
        _updateAnimation = null;
        _prefix = null;
        Drivers = null;

        Console.WriteLine("kitten-animations.lib: patches removed");
    }

    private static void UpdateAnimationPrefix(AnimatedRenderable __instance, ref double dt)
    {
        if (Drivers != null && Drivers.TryGetValue(__instance, out var driver))
            driver.ApplyBeforePose(__instance, ref dt);
    }

    // The glove crosses the space occupied by the MMU. Skip only its draw
    // call, so KSA keeps the attachment, RCS and handle animation up to date.
    internal static bool DrawPrefix(AnimatedRenderable __instance) =>
        Drivers == null || !Drivers.TryGetValue(__instance, out var driver) ||
        !ReferenceEquals(__instance, driver.Mmu) || !driver.HidePack;
}
