using System;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>Air slows an enabled kitten down but does not turn it.</summary>
/// <remarks>
/// A kitten's drag acts on its helmet, well above the centre of mass in the tummy tank: it is an arrow flying
/// feathers first. The tipping torque grows with the square of the speed and the gimbals' does not, so RATE (which only
/// damps rotation) let the kitten tip over within seconds, and even UP lost it at about 100 m/s. Without that torque the
/// stock flight computer holds and turns it as it does in vacuum. Drag, lift, thrust and parachute torques stay.
/// </remarks>
public static class SpiffAeroPatches
{
    private const string LoadsMethodName = "ComputeAerodynamicLoads";
    private static bool _applied;

    // ComputeAerodynamicLoads does not know its vehicle; ComputeDerivatives, its only caller, has the part tree.
    // Physics workers step different vehicles at the same time.
    [ThreadStatic] private static bool _cancelTorque;

    public static void Apply(Harmony harmony)
    {
        if (_applied) return;
        try
        {
            harmony.Patch(Loads(), prefix: new HarmonyMethod(Own(nameof(LoadsPrefix))),
                postfix: new HarmonyMethod(Own(nameof(LoadsPostfix))));
            harmony.Patch(Derivatives(), prefix: new HarmonyMethod(Own(nameof(DerivativesPrefix))));
            _applied = true;
        }
        catch
        {
            Remove(harmony);
            throw;
        }
    }

    public static void Remove(Harmony harmony)
    {
        _applied = false;
        harmony.Unpatch(Derivatives(), Own(nameof(DerivativesPrefix)));
        harmony.Unpatch(Loads(), Own(nameof(LoadsPrefix)));
        harmony.Unpatch(Loads(), Own(nameof(LoadsPostfix)));
    }

    private static void DerivativesPrefix(PartTree? parts) =>
        _cancelTorque = _applied && parts?.OwningVehicle is KittenEva kitten
            && SpiffController.Instance?.IsEnabled(kitten) == true;

    private static void LoadsPrefix(ref Disturbances disturbances, out double3 __state) =>
        __state = disturbances.TorqueBody;

    private static void LoadsPostfix(ref Disturbances disturbances, double3 __state)
    {
        if (_cancelTorque) disturbances.AddPureTorqueBody(__state - disturbances.TorqueBody);
    }

    private static MethodInfo Loads() => AccessTools.DeclaredMethod(typeof(PhysicsStates), LoadsMethodName)
        ?? throw new MissingMethodException(typeof(PhysicsStates).FullName, LoadsMethodName);

    private static MethodInfo Derivatives()
    {
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(PhysicsStates)))
            if (method.IsStatic && method.Name == nameof(PhysicsStates.ComputeDerivatives)) return method;
        throw new MissingMethodException(typeof(PhysicsStates).FullName, nameof(PhysicsStates.ComputeDerivatives));
    }

    private static MethodInfo Own(string name) => AccessTools.DeclaredMethod(typeof(SpiffAeroPatches), name)!;
}
