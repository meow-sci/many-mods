using System;
using HarmonyLib;
using MeowSci.FloatyMcFloatface.Game;
using MeowSci.KsaAbstractions;

namespace MeowSci.FloatyMcFloatface;

/// <summary>Every Harmony patch Floaty McFloatface applies, under one id, and their removal.</summary>
internal static class Patcher
{
    private static Harmony? _harmony;

    public static void Patch(FloatyRuntime runtime)
    {
        _harmony = new Harmony("MeowSci.FloatyMcFloatface");
        try
        {
            // Floaty cabins drawn from outside; every cabin only when the player asks (shared/IvaRendering).
            VehicleInteriorRender.Patch(_harmony);
            VehicleInteriorRender.SetSelector(FloatyRuntime.Owner,
                tree => runtime.ShowFloatyInteriors && Pods.HasInterior(tree));
            IvaForceRender.Patch(_harmony);
            runtime.Spawner.Apply(_harmony);
        }
        catch
        {
            Unload(runtime);
            throw;
        }
        // The IVA free camera (shared/IvaCamera) is an extra: without it the rest of the mod still works, and the
        // window says why the button is unavailable.
        try { IvaCameraUnlock.Apply(_harmony, FloatyRuntime.Owner); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: IVA camera: {ex.Message}"); }
        // So are the RCS puff buttons: without the hook the window greys them out.
        try { runtime.Puffer.Apply(_harmony); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: RCS puff: {ex.Message}"); }
        // And the cabin view window.
        try { runtime.CabinView.Apply(_harmony); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: cabin view: {ex.Message}"); }
        // And the pod swap.
        try { runtime.Swapper.Apply(_harmony); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: pod swap: {ex.Message}"); }
    }

    public static void Unload(FloatyRuntime? runtime)
    {
        if (_harmony == null)
            return;
        var harmony = _harmony;
        _harmony = null;
        if (runtime != null)
            Try(() => runtime.Spawner.Remove(harmony), "sardine spawner");
        if (runtime != null)
            Try(() => runtime.Puffer.Remove(harmony), "RCS puff");
        if (runtime != null)
            Try(() => runtime.CabinView.Remove(harmony), "cabin view");
        if (runtime != null)
            Try(() => runtime.Swapper.Remove(harmony), "pod swap");
        Try(() => VehicleInteriorRender.Unpatch(harmony), "cabin render");
        Try(() => IvaForceRender.Unpatch(harmony), "every-cabin render");
        Try(() => IvaCameraUnlock.Remove(harmony), "IVA camera");
        Try(() => harmony.UnpatchAll(harmony.Id), "remaining patches");
    }

    private static void Try(Action action, string what)
    {
        try { action(); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: unpatch {what}: {ex.Message}"); }
    }
}
