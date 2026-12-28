using System.Runtime.CompilerServices;
using KSA;

namespace MeowSci.ConductorLib;

public static class EngineControls
{
    // A module survives stage splits and reordering. No stale indices or references to unloaded saves.
    private sealed class Setting { public volatile int Percent = 100; }
    private static readonly ConditionalWeakTable<EngineController, Setting> Limits = new();
    // Restoring the last limiter to 100% or disposing its craft disables the extra solver pass.
    private static int _limitedCount;
    public static int LimitedCount => Volatile.Read(ref _limitedCount);

    public static bool Staged(Vehicle craft, EngineController engine) =>
        EngineRules.Staged(engine.Sequence, craft.Parts.SequenceList.ActiveSequence);

    public static int Percent(EngineController engine) =>
        Limits.TryGetValue(engine, out var setting) ? setting.Percent : 100;

    private static bool Editable(Vehicle craft, EngineController engine) =>
        !craft.IsDisposed && craft.IsControllable && engine.Parent.FullPart.Tree == craft.Parts && Staged(craft, engine);

    public static bool Toggle(Vehicle craft, EngineController engine)
    {
        if (!Editable(craft, engine)) return false;
        engine.SetIsActive(craft, !engine.IsActive);
        return true;
    }

    public static bool SetLimit(Vehicle craft, EngineController engine, int percent)
    {
        if (!Editable(craft, engine)) return false;
        if (!Limits.TryGetValue(engine, out var setting))
        {
            if (percent >= 100) return true;
            setting = Limits.GetOrCreateValue(engine);
        }
        int previous = setting.Percent;
        int next = Math.Clamp(percent, 0, 100);
        if (previous == next) return true;
        setting.Percent = next;
        if (previous == 100) Interlocked.Increment(ref _limitedCount);
        if (next == 100) Interlocked.Decrement(ref _limitedCount);
        return true;
    }

    // Called by the vehicle solver, after KSA writes fresh, unscaled commands for this step.
    public static void ApplyLimits(ref FlightComputerOutput outputs, bool __result)
    {
        // KSA returns false when no engine received a firing command.
        if (!__result || LimitedCount == 0) return;
        var iter = outputs.Engines.GetModulesAndNewStates().GetEnumerator();
        while (iter.MoveNext())
        {
            var item = iter.Current;
            if (item.State.CommandThrottle > 0 && Limits.TryGetValue(item.Module, out var setting))
                EngineRules.Limit(ref item.State.CommandThrottle, ref item.State.CommandBurnTime, setting.Percent);
        }
    }

    public static void ForgetTree(PartTree __instance)
    {
        if (LimitedCount == 0) return;
        // Mirror PartTree.Dispose's ownership check. Transferred parts may still be in the old list.
        foreach (var e in __instance.Modules.Get<EngineController>())
            if (e.Parent.FullPart.Tree == __instance && Limits.Remove(e, out var setting) && setting.Percent != 100)
                Interlocked.Decrement(ref _limitedCount);
    }

    public static void Clear()
    {
        _limitedCount = 0;
        Limits.Clear();
    }
}
