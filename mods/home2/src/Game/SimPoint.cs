using System;
using System.Collections.Concurrent;
using HarmonyLib;
using KSA;

namespace MeowSci.Home2.Game;

/// <summary>
/// The point in the frame where the last physics step has been applied and the next has not started
/// (<c>InputEvents.ApplyInputEvents</c>): the only place the mod creates or changes vehicles.
/// </summary>
internal static class SimPoint
{
    private static readonly ConcurrentQueue<Action> Queue = new();
    private static string? _lastFault;

    public static void Enqueue(Action action) => Queue.Enqueue(action);

    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.Method(typeof(InputEvents), nameof(InputEvents.ApplyInputEvents))
                     ?? throw new MissingMethodException("KSA.InputEvents.ApplyInputEvents not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(SimPoint), nameof(AfterInputEvents)) { priority = Priority.High });
        var load = AccessTools.DeclaredMethod(typeof(Universe), nameof(Universe.DeserializeSave))
                   ?? throw new MissingMethodException("KSA.Universe.DeserializeSave not found");
        harmony.Patch(load, postfix: new HarmonyMethod(typeof(SimPoint), nameof(AfterLoad)));
    }

    /// <summary>
    /// Finds a loaded game's drums before their first step. A kitten in one that is not known yet is stood up towards the planet,
    /// and that step blurs the turning rate which the save has rounded.
    /// </summary>
    private static void AfterLoad()
    {
        Guard(DrumIndex.Refresh);
        Guard(BalanceControl.Frame);
        Guard(SpinControl.Frame);
        Guard(AttitudeControl.Frame);
    }

    private static void AfterInputEvents()
    {
        Hits.Count(ref Hits.SimPoint);
        Guard(DrumIndex.Refresh);
        Guard(BalanceControl.Frame);
        Guard(SpinControl.Frame);
        Guard(AttitudeControl.Frame);
        Guard(ParkRegistry.PruneViews);
        Guard(SledControl.Frame);
        Guard(ElevatorControl.Frame);
        while (Queue.TryDequeue(out Action? action)) Guard(action);
        Guard(WarpMeter.Sample);
        Guard(Trace.SampleAll);
        Guard(SwayMeter.Sample);
        Guard(PopUps.Frame);
        Guard(DiscoShow.Frame);
        Guard(Spotlights.Frame);
        Guard(Fittings.Frame);
    }

    private static void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            // The same fault every frame is one line.
            if (ex.Message == _lastFault) return;
            _lastFault = ex.Message;
            Hits.Fault(ex);
            Console.WriteLine($"home2: simulation point: {ex}");
        }
    }
}
