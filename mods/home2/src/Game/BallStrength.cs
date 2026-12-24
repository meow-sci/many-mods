using System;
using HarmonyLib;
using KSA;

namespace MeowSci.Home2.Game;

/// <summary>
/// Keeps the mod's balls whole. The game destroys any vehicle that feels more than 50 g, whatever its parts can take, and a
/// fall of a few metres onto the drum's floor ends within one step, which is far more. Everything else keeps the game's limit.
/// </summary>
internal static class BallStrength
{
    /// <summary>What is left of a ball's peak load, g: well below the limit.</summary>
    private const double MostG = 20.0;

    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(PhysicsBubble), "DetectStructuralFailure", [typeof(VehicleUpdateState), typeof(SimStep)])
                     ?? throw new MissingMethodException("KSA.PhysicsBubble.DetectStructuralFailure not found");
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(BallStrength), nameof(BeforeDetect)));
    }

    private static void BeforeDetect(VehicleUpdateState vehicleState)
    {
        try
        {
            if (vehicleState.PeakGLoad > MostG && BallRolling.RadiusOf(vehicleState.ReadOnlyVehicle) != null) vehicleState.PeakGLoad = MostG;
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }
}
