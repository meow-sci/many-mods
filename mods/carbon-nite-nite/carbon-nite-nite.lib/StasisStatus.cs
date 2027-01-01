using Brutal.Numerics;
using Core;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

[HarmonyPatch(typeof(KittenConditionUi), nameof(KittenConditionUi.Format))]
public static class StasisStatus
{
    // Resolve the assigned vessel, even when the player controls a different one.
    // Reading live module state avoids a second registry to maintain on reload or docking.
    public static bool IsFrozen(this KittenRosterEntryData kitten)
    {
        if (kitten.Kia || kitten.Retired || !kitten.AssignedToVehicle ||
            kitten.AssignedVehicleId == KittenRosterEntryData.EvaAssignmentId ||
            Universe.CurrentSystem is not { } system ||
            !system.All.TryGet<Vehicle>(kitten.AssignedVehicleId, out var vessel) ||
            vessel is not { IsDisposed: false, Parts: { } tree })
            return false;

        foreach (var tube in tree.Modules.Get<Cryotube>())
            if (tube.Seat.AssignedKittenHash == kitten.NameHash && tube.Frozen)
                return true;
        return false;
    }

    // Shared by the roster, portrait and life support panel. Keep the caller's
    // seat prefix, the actual health rung and the stock health tooltip.
    private static bool Prefix(KittenRosterEntryData kitten, UniverseTime time,
        ref SpanBuilder text, ref ConditionLine __result)
    {
        if (!kitten.IsFrozen()) return true;
        var rung = kitten.Condition.GetWorstRung(time, out _);
        if (rung == LifeSupportRung.Dead) return true;
        text.Append("Carbonite".AsSpan());
        __result = new ConditionLine(ConditionLineStatus.Shown, rung, new float4(.36f, .86f, 1f, 1f));
        return false;
    }
}

// A cryotube has a single berth. Keep the editor name and all other seats intact.
[HarmonyPatch(typeof(SeatPicker), nameof(SeatPicker.AppendSeatName))]
internal static class CryotubeSeatLabel
{
    private static bool Prefix(IVASeat seat, ref SpanBuilder sb)
    {
        if (Cryotube.For(seat.Parent) == null) return true;
        sb.Append("Cryotube".AsSpan());
        return false;
    }
}
