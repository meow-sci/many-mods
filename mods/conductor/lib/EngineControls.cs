using System.Runtime.CompilerServices;
using KSA;

namespace MeowSci.ConductorLib;

public static class EngineControls
{
    // A module survives stage splits and reordering. No stale indices or references to unloaded saves.
    private sealed class Setting { public volatile int Percent = 100; }
    private static readonly ConditionalWeakTable<EngineController, Setting> Limits = new();

    public static bool Staged(Vehicle craft, EngineController engine) =>
        EngineRules.Staged(engine.Sequence, craft.Parts.SequenceList.ActiveSequence);

    public static int Percent(EngineController engine) =>
        Limits.TryGetValue(engine, out var setting) ? setting.Percent : 100;

    private static bool Editable(Vehicle craft, EngineController engine) =>
        !craft.IsDisposed && craft.IsControllable && craft.Parts.Contains(engine.Parent.FullPart) && Staged(craft, engine);

    public static bool Toggle(Vehicle craft, EngineController engine)
    {
        if (!Editable(craft, engine)) return false;
        engine.SetIsActive(craft, !engine.IsActive);
        return true;
    }

    public static bool SetLimit(Vehicle craft, EngineController engine, int percent)
    {
        if (!Editable(craft, engine)) return false;
        Limits.GetOrCreateValue(engine).Percent = Math.Clamp(percent, 0, 100);
        return true;
    }

    // Called by the vehicle solver, after KSA writes fresh, unscaled commands for this step.
    public static void ApplyLimits(ref FlightComputerOutput outputs)
    {
        var iter = outputs.Engines.GetModulesAndNewStates().GetEnumerator();
        while (iter.MoveNext())
        {
            var item = iter.Current;
            if (item.State.CommandThrottle > 0 && Limits.TryGetValue(item.Module, out var setting))
                EngineRules.Limit(ref item.State.CommandThrottle, ref item.State.CommandBurnTime, setting.Percent);
        }
    }

    public static void Clear() => Limits.Clear();
}
