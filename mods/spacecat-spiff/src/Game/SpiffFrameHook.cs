using System;
using System.Collections.Generic;
using HarmonyLib;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// Runs queued kitten changes (mode switches, fitting or removing parts, opening the editor) on the main thread at a
/// point where no vehicle worker is running: a prefix on <c>Universe.ExecuteNextVehicleSolvers</c>, after the previous
/// step's results were applied and before the next vehicle snapshot (floaty-mcfloatface uses the same point). Cloth
/// and orbit/performance workers dispatched just before are joined first, only when there is work.
/// </summary>
internal static class SpiffFrameHook
{
    private static readonly Queue<Action> Pending = new();
    private static System.Reflection.MethodInfo? _target;

    public static bool IsApplied => _target != null;

    /// <summary>Queues a main-thread change for the next physics step.</summary>
    public static void Enqueue(Action action) => Pending.Enqueue(action);

    /// <summary>Queued changes not yet run.</summary>
    public static int Count => Pending.Count;

    public static void Apply(Harmony harmony)
    {
        if (_target != null) return;
        var target = AccessTools.Method(typeof(Universe), nameof(Universe.ExecuteNextVehicleSolvers))
            ?? throw new MissingMethodException(typeof(Universe).FullName, nameof(Universe.ExecuteNextVehicleSolvers));
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(SpiffFrameHook), nameof(BeforeVehicleSolvers)));
        _target = target;
    }

    public static void Remove(Harmony harmony)
    {
        try
        {
            if (_target != null)
                harmony.Unpatch(_target, AccessTools.Method(typeof(SpiffFrameHook), nameof(BeforeVehicleSolvers)));
        }
        finally
        {
            _target = null;
            Pending.Clear();
        }
    }

    private static void BeforeVehicleSolvers()
    {
        if (Pending.Count == 0) return;
        if (Universe.CurrentSystem == null) { Pending.Clear(); return; }
        // Workers dispatched earlier this frame read part trees and flight plans; let them finish first.
        JobSystems.ClothSolvers.Wait();
        JobSystems.NearestOrbitAndPerformanceWorker.Wait();
        // Only the actions present now; anything they queue waits a frame.
        int count = Pending.Count;
        for (int i = 0; i < count; i++)
        {
            try { Pending.Dequeue()(); }
            catch (Exception ex) { Console.WriteLine($"spacecat-spiff: queued change failed: {ex}"); }
        }
    }
}
