using System;
using BepuUtilities;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// Gives a body as heavy as the drum its true inverse inertia. The game inverts in floats, the determinant overflows and the
/// inverse is 0: to contacts, thrusters and the flight computer the drum then cannot be turned at all, and a step off rails
/// stops it dead. Only an inverse that came out as 0 is replaced; every other craft keeps the game's own.
/// </summary>
internal static class HeavyInertia
{
    public static void Apply(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(VehicleProperties), nameof(VehicleProperties.RecomputeMassProperties))
                     ?? throw new MissingMethodException("KSA.VehicleProperties.RecomputeMassProperties not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(HeavyInertia), nameof(AfterRecompute)));
    }

    /// <summary>On whatever thread the game recomputes a craft's mass: touches that craft's properties only.</summary>
    private static void AfterRecompute(ref VehicleProperties __instance)
    {
        ref Symmetric3x3 inverse = ref __instance.TotalMassPropsInvAsmb.Props.Inertia;
        if (inverse.XX != 0f || inverse.YY != 0f || inverse.ZZ != 0f) return;
        Moments exact = Of(in __instance).Inverse();
        if (!double.IsFinite(exact.XX) || !double.IsFinite(exact.YY) || !double.IsFinite(exact.ZZ)) return;
        inverse = new Symmetric3x3
        {
            XX = (float)exact.XX, YX = (float)exact.YX, YY = (float)exact.YY, ZX = (float)exact.ZX, ZY = (float)exact.ZY, ZZ = (float)exact.ZZ,
        };
        Hits.Count(ref Hits.InertiaMended);
    }

    /// <summary>A craft's inertia about its centre of mass, in its own axes.</summary>
    public static Moments Of(in VehicleProperties props)
    {
        Symmetric3x3 i = props.TotalMassPropsAsmb.Props.Inertia;
        return new Moments(i.XX, i.YX, i.YY, i.ZX, i.ZY, i.ZZ);
    }
}
