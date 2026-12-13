using System.Reflection.Emit;
using BepuPhysics;
using HarmonyLib;
using KSA;
using Filter = KSA.StaticsShouldntAwakenBodies;

namespace Purr2D2.Slicing;

/// <summary>
/// Every vehicle near a launch pad has its own copy of the pad in KSA's physics, and the game places each copy again up
/// to three times in every physics step, measuring the pad's whole shape each time. With many pieces on a pad that adds
/// up. A copy that is already where it belongs is left alone; the outcome is the same.
/// </summary>
internal static class LaunchPadColliders
{
    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.DeclaredMethod(typeof(ConstraintSim), nameof(ConstraintSim.UpdateStaticObjectCollider))
            ?? throw new MissingMethodException("KSA's ConstraintSim.UpdateStaticObjectCollider is unavailable."),
        transpiler: new HarmonyMethod(typeof(LaunchPadColliders), nameof(SkipUnchanged)));

    private static IEnumerable<CodeInstruction> SkipUnchanged(IEnumerable<CodeInstruction> instructions)
    {
        var apply = AccessTools.GetDeclaredMethods(typeof(Statics))
            .Single(m => m.Name == nameof(Statics.ApplyDescription) && m.IsGenericMethodDefinition)
            .MakeGenericMethod(typeof(Filter));
        var codes = instructions.Select(c => new CodeInstruction(c)).ToList();
        var calls = codes.Where(c => c.Calls(apply)).ToArray();
        if (calls.Length != 1) throw new InvalidOperationException("KSA places launch pad colliders differently now.");
        calls[0].opcode = OpCodes.Call;
        calls[0].operand = AccessTools.DeclaredMethod(typeof(LaunchPadColliders), nameof(Place));
        return codes;
    }

    private static void Place(Statics statics, StaticHandle handle, in StaticDescription wanted, ref Filter filter)
    {
        statics.GetDescription(handle, out var current);
        if (current.Pose.Position == wanted.Pose.Position && current.Pose.Orientation == wanted.Pose.Orientation
            && current.Shape.Packed == wanted.Shape.Packed && current.Continuity.Mode == wanted.Continuity.Mode) return;
        statics.ApplyDescription(handle, in wanted, ref filter);
    }
}
