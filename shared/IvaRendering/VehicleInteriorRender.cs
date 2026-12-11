using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.KsaAbstractions;

/// <summary>
/// Draws the IVA interior of chosen vehicles from outside, leaving every other vehicle's interior to the game.
/// </summary>
/// <remarks>
/// KSA skips a part model whose template is <c>Internal</c> unless the viewport renders interiors
/// (<c>PartTreeRenderData.Compose</c>, main thread). Templates are shared by every vehicle that uses the same
/// prop, so <see cref="IvaForceRender"/> clears the flag for the whole game. This class clears it only while a
/// chosen vehicle's part tree composes its render data (<c>PartTree.UpdateRenderData</c> and
/// <c>PartTree.ComposeRenderData</c>) and puts back exactly the flags it cleared in a finalizer, so a stock pod
/// drawn in the same frame keeps its hidden cabin. Shadow-proxy models stay hidden, as with
/// <see cref="IvaForceRender"/>. Allocation-free per frame.
/// </remarks>
public static class VehicleInteriorRender
{
    private static readonly List<(string Owner, Func<PartTree, bool> Shows)> Selectors = new();
    private static readonly List<PartModelModule.Template> Cleared = new();
    private static readonly List<MethodBase> Targets = new();
    private static bool _active;
    private static bool _faultLogged;

    public static bool IsInstalled { get; private set; }

    /// <summary>Patch the two compose entry points. Call once from the mod's patcher.</summary>
    public static void Patch(Harmony harmony)
    {
        if (IsInstalled) return;
        var prefix = new HarmonyMethod(typeof(VehicleInteriorRender), nameof(BeforeCompose));
        var finalizer = new HarmonyMethod(typeof(VehicleInteriorRender), nameof(AfterCompose));
        foreach (var name in new[] { nameof(PartTree.UpdateRenderData), nameof(PartTree.ComposeRenderData) })
        {
            var target = AccessTools.Method(typeof(PartTree), name)
                         ?? throw new MissingMethodException($"KSA.PartTree.{name} not found");
            harmony.Patch(target, prefix: prefix, finalizer: finalizer);
            Targets.Add(target);
        }
        IsInstalled = true;
    }

    public static void Unpatch(Harmony harmony)
    {
        Restore();
        Selectors.Clear();
        foreach (var target in Targets)
        {
            harmony.Unpatch(target, HarmonyPatchType.Prefix, harmony.Id);
            harmony.Unpatch(target, HarmonyPatchType.Finalizer, harmony.Id);
        }
        Targets.Clear();
        IsInstalled = false;
    }

    /// <summary>
    /// Adds or replaces an owner's choice of vehicles whose interior is drawn from outside; null removes it.
    /// The selector runs on the main thread for every vehicle drawn, every frame: keep it cheap.
    /// </summary>
    public static void SetSelector(string owner, Func<PartTree, bool>? shows)
    {
        Selectors.RemoveAll(s => s.Owner == owner);
        if (shows != null) Selectors.Add((owner, shows));
    }

    private static void BeforeCompose(PartTree __instance)
    {
        if (_active || Selectors.Count == 0) return;
        try
        {
            bool shown = false;
            for (int i = 0; i < Selectors.Count && !shown; i++)
                shown = Selectors[i].Shows(__instance);
            if (!shown) return;
            _active = true;
            Span<PartModelModule> models = __instance.Modules.Get<PartModelModule>();
            for (int i = 0; i < models.Length; i++)
            {
                var template = models[i].PartModel.Template;
                if (!template.Internal || template.RayTracing == PartModelModule.RaytracingMode.ShadowProxy) continue;
                template.Internal = false;
                Cleared.Add(template);
            }
        }
        catch (Exception ex)
        {
            Restore();
            if (!_faultLogged)
            {
                _faultLogged = true;
                Console.WriteLine($"ksa-abstractions: VehicleInteriorRender failed, interiors stay hidden (logged once): {ex}");
            }
            Selectors.Clear();
        }
    }

    private static Exception? AfterCompose(Exception? __exception)
    {
        Restore();
        return __exception;
    }

    private static void Restore()
    {
        for (int i = 0; i < Cleared.Count; i++)
            Cleared[i].Internal = true;
        Cleared.Clear();
        _active = false;
    }
}
