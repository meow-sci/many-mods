using System.Runtime.CompilerServices;
using KSA;

namespace MeowSci.ConductorLib;

public static class EngineControls
{
    // A module survives stage splits and reordering. No stale indices or references to unloaded saves.
    private sealed class Setting
    {
        public volatile float Cap = EngineRules.Linked;
        public bool SeenActive;
    }
    private static readonly ConditionalWeakTable<EngineController, Setting> Settings = new();
    // Resetting the last restrictive cap or disposing its craft disables the extra solver pass.
    private static int _limitedCount;
    public static int LimitedCount => Volatile.Read(ref _limitedCount);

    public static bool Staged(Vehicle craft, EngineController engine)
    {
        if (EngineRules.SequenceReached(engine.Sequence, craft.Parts.SequenceList.ActiveSequence)) return true;
        // KSA can load live engines before their sequence fires. Remember only this controller
        // so switching it off never locks out its own checkbox, even across HUD reopens.
        if (Settings.TryGetValue(engine, out var setting) && setting.SeenActive) return true;
        if (!engine.IsActive) return false;
        (setting ?? Settings.GetOrCreateValue(engine)).SeenActive = true;
        return true;
    }

    public static float GetCap(EngineController engine) =>
        Settings.TryGetValue(engine, out var setting) ? setting.Cap : EngineRules.Linked;

    // KSA exposes the manual input as a getter only. Change just its throttle field on user input.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_manualControlInputs")]
    private static extern ref ManualControlInputs Inputs(Vehicle vehicle);

    public static bool Automatic(Vehicle v) => v.FlightComputer.BurnMode == FlightComputerBurnMode.Auto;

    public static float Master(Vehicle v) => Automatic(v)
        ? Math.Clamp(v.FlightComputer.PlannedBurnThrottle, 0, 1)
        : v.GetManualThrottle();

    public static bool CanSetMaster(Vehicle v) => v.IsControllable && !Automatic(v) &&
        !Vehicle.ControlsLockout.Create(Universe.GetSimulationSpeed(), v.FlightComputer.AttitudeMode,
            v.FlightComputer.BurnMode, v.Authority, v.Id).IsLockedOutTimeWarp;

    public static void SetMaster(Vehicle v, float request)
    {
        if (!CanSetMaster(v) || !float.IsFinite(request)) return;
        Inputs(v).EngineThrottle = Math.Clamp(request, v.GetMinThrottle(), 1);
    }

    private static bool Editable(Vehicle craft, EngineController engine) =>
        !craft.IsDisposed && craft.IsControllable && engine.Parent.FullPart.Tree == craft.Parts && Staged(craft, engine);

    public static bool Toggle(Vehicle craft, EngineController engine)
    {
        if (!Editable(craft, engine)) return false;
        engine.SetIsActive(craft, !engine.IsActive);
        return true;
    }

    public static bool SetLimit(Vehicle craft, EngineController engine, float request)
    {
        if (!Editable(craft, engine) || !float.IsFinite(request)) return false;
        float next = EngineRules.Cap(request, engine.MinimumThrottle, Master(craft));
        var setting = Settings.GetOrCreateValue(engine);
        float previous = setting.Cap;
        if (previous == next) return true;
        setting.Cap = next;
        if (EngineRules.Limits(previous) != EngineRules.Limits(next))
            Interlocked.Add(ref _limitedCount, EngineRules.Limits(next) ? 1 : -1);
        return true;
    }

    public static bool Reset(Vehicle craft, EngineController engine)
    {
        if (!Editable(craft, engine)) return false;
        // Keep the slot on a live engine so a second adjustment needs no new allocation.
        if (Settings.TryGetValue(engine, out var setting))
        {
            float previous = setting.Cap;
            setting.Cap = EngineRules.Linked;
            if (EngineRules.Limits(previous)) Interlocked.Decrement(ref _limitedCount);
        }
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
            if (item.State.CommandThrottle > 0 && Settings.TryGetValue(item.Module, out var setting)
                && EngineRules.Limits(setting.Cap))
                EngineRules.Limit(ref item.State.CommandThrottle, ref item.State.CommandBurnTime, setting.Cap);
        }
    }

    public static void ForgetTree(PartTree __instance)
    {
        if (LimitedCount == 0) return;
        // Mirror PartTree.Dispose's ownership check. Transferred parts may still be in the old list.
        foreach (var e in __instance.Modules.Get<EngineController>())
            if (e.Parent.FullPart.Tree == __instance && Settings.Remove(e, out var setting) && EngineRules.Limits(setting.Cap))
                Interlocked.Decrement(ref _limitedCount);
    }

    public static void Clear()
    {
        _limitedCount = 0;
        Settings.Clear();
    }
}
