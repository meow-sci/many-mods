using System;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// Lets a parked body go when somebody takes it off rails, the game's way to wake a craft: a rover told to drive has no
/// thruster or animation the park test could see. Works with any mod that does so, and needs to know none of them.
/// </summary>
internal static class WakePatch
{
    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(Vehicle), nameof(Vehicle.TakeOffRails))
                     ?? throw new MissingMethodException("KSA.Vehicle.TakeOffRails not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(WakePatch), nameof(AfterTakeOffRails)));
    }

    private static void AfterTakeOffRails(Vehicle __instance)
    {
        if (RestTest.WakeAsked(ParkRegistry.View(__instance)?.Phase)) ParkRegistry.RequestUnpark(__instance);
    }
}
