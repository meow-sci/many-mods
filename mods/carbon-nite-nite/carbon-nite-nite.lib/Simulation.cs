using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

[HarmonyPatch]
internal static class Simulation
{
    private static readonly LifeSupportSupply[] Supplies = Enum.GetValues<LifeSupportSupply>();

    // Keep the stock seat occupied at all times. Only these consumers see the
    // filtered crew. This also preserves EVA wearers and attached-part forecasts.
    static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(HabitatZone), nameof(HabitatZone.CountKittens));
        yield return AccessTools.Method(typeof(LifeSupport), "CountCrew");
        yield return AccessTools.Method(typeof(Vehicle), nameof(Vehicle.AddCrewEvents));
        yield return AccessTools.Method(typeof(Vehicle), nameof(Vehicle.FindSupplyCarrier));
        yield return AccessTools.Method(typeof(Vehicle), "CreditCrewStats", [typeof(double), typeof(double), typeof(bool)]);
    }

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
    {
        var field = AccessTools.Field(typeof(IVASeat), nameof(IVASeat.AssignedKittenHash));
        var replacement = AccessTools.Method(typeof(Simulation),
            __originalMethod.Name == "CreditCrewStats" ? nameof(Tick) : nameof(Active));
        int matches = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.LoadsField(field))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                matches++;
            }
            yield return instruction;
        }
        if (matches == 0) throw new InvalidOperationException($"Crew read changed in {__originalMethod}");
    }

    private static KeyHash Active(IVASeat seat) => seat.AssignedKittenHash != KeyHash.Zero && Cryotube.For(seat.Parent) is { Frozen: true }
        ? KeyHash.Zero : seat.AssignedKittenHash;

    private static KeyHash Tick(IVASeat seat)
    {
        if (seat.AssignedKittenHash == KeyHash.Zero) return KeyHash.Zero;
        if (Cryotube.For(seat.Parent) is not { Frozen: true, Occupant: { } kitten }) return seat.AssignedKittenHash;
        Suspend(kitten, entering: false);
        return KeyHash.Zero;
    }

    internal static void Suspend(KittenRosterEntryData kitten, bool entering)
    {
        using var zone = Performance.Measure(Performance.Cpu.Stasis);
        var now = Universe.GetElapsedTime();
        var condition = kitten.Condition;
        // Settle pre-existing exposure once. Move the epochs forward without
        // progressing deprivation or awarding passive healing during stasis.
        if (entering)
        {
            kitten.AcuteDose = kitten.GetAcuteDose(now);
            foreach (var supply in Supplies)
                condition.SetTimeWithout(supply, condition.GetTimeWithout(supply, now));
        }
        condition.Time = kitten.AcuteDoseTime = now;
        kitten.DoseRate = SievertsPerSecond.Zero;
        kitten.LethalDoseAt = kitten.RadiationSicknessAt = UniverseTime.EndOfTime;
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.CheckEva))]
internal static class Hatch
{
    static bool Prefix(IVASeat seat, ref EvaCheck __result)
    {
        if (Cryotube.For(seat.Parent) is not { Frozen: true }) return true;
        __result = EvaCheck.Incapacitated;
        return false;
    }
}

[HarmonyPatch(typeof(Vehicle), nameof(Vehicle.MoveCrew))]
internal static class Transfer
{
    static bool Prefix(PartTree tree, KeyHash kittenHash, ref CrewMoveResult __result)
    {
        if (Vehicle.FindCrewSeat(tree, kittenHash) is not { } source ||
            Cryotube.For(source.Parent) is not { Frozen: true }) return true;
        __result = CrewMoveResult.Incapacitated;
        return false;
    }
}

[HarmonyPatch(typeof(Habitat), nameof(Habitat.GetPassage))]
internal static class Mount
{
    // The tube includes a pressure collar. Only its own radial joint passes
    // crew, never another surface joint or a deliberately blocked connector.
    static void Postfix(Habitat __instance, Part.Connection connection, ref ZonePassage __result)
    {
        if (__result == ZonePassage.SurfaceAttached &&
            connection.OtherPart(__instance.FullPart.StructuralPart)?.FullPart.Template.Id == Cryotube.PartId)
            __result = ZonePassage.Passes;
    }
}
