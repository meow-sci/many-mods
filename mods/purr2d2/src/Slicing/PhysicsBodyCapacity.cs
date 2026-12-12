using HarmonyLib;
using KSA;

namespace Purr2D2.Slicing;

/// <summary>
/// KSA keeps one number per physics body in a buffer made for 128 bodies and writes body 129 past its end, which
/// corrupts the physics memory and soon crashes the game. Debris of cuts and Furce breakups gets there.
/// </summary>
internal static class PhysicsBodyCapacity
{
    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.DeclaredMethod(typeof(ConstraintSim), nameof(ConstraintSim.AddVehicle), [typeof(VehicleUpdateState)])
            ?? throw new MissingMethodException("KSA's ConstraintSim.AddVehicle is unavailable."),
        prefix: new HarmonyMethod(typeof(PhysicsBodyCapacity), nameof(MakeRoom)));

    // The game adds the body, at most one past the highest handle so far, right after this on the same thread.
    private static void MakeRoom(ConstraintSim __instance) => __instance.BodyTerrainAccumulatedImpulse
        .EnsureBodyCapacity(__instance.Simulation.Bodies.HandlePool.HighestPossiblyClaimedId + 2);
}
