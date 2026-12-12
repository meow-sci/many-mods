using System;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.TheDish.Game;

/// <summary>
/// Keeps the dish on the ground. The game takes a craft's displaced volume from its bounding box (the cylinder inside
/// it): fine for a rocket, but a 64 m bowl on a tower comes to some 170,000 cubic metres, whose 200 t of air lift a
/// 30 t part off the pad like a balloon. This gives a craft with a dish the game's estimate for its other parts plus
/// what the dish really displaces, at its size. Set when the game sets it: whenever a craft's parts change.
/// </summary>
internal static class BuoyancyHook
{
    /// <summary>Cubic metres at full size: the tower building (about 1,300), the turret and hub, the cabin, the steel.</summary>
    public const double DishVolume = 1700.0;

    private static MethodInfo? _target;

    public static bool IsApplied => _target != null;

    public static void Apply(Harmony harmony)
    {
        _target = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.UpdateAfterPartTreeModification), Type.EmptyTypes)
            ?? throw new MissingMethodException(typeof(Vehicle).FullName, nameof(Vehicle.UpdateAfterPartTreeModification));
        harmony.Patch(_target, postfix: new HarmonyMethod(typeof(BuoyancyHook), nameof(AfterPartsChanged)));
    }

    public static void Remove(Harmony harmony)
    {
        if (_target != null) harmony.Unpatch(_target, AccessTools.Method(typeof(BuoyancyHook), nameof(AfterPartsChanged)));
        _target = null;
    }

    private static void AfterPartsChanged(Vehicle __instance)
    {
        try
        {
            if (TryVolume(__instance, out double volume))
                __instance.GetPhysicsStatesMutable().Props.TotalVolume = (float)volume;
        }
        catch (Exception ex) { Console.WriteLine($"the-dish: displaced volume: {ex.Message}"); }
    }

    /// <summary>The displaced volume of a craft with a dish on it; false for every other craft.</summary>
    private static bool TryVolume(Vehicle vehicle, out double volume)
    {
        volume = 0.0;
        double3 min = new(double.MaxValue), max = new(double.MinValue);
        bool any = false, others = false;
        ReadOnlySpan<Part> parts = vehicle.Parts.Parts;
        for (int i = 0; i < parts.Length; i++)
        {
            Part part = parts[i];
            if (Dish.Is(part))
            {
                any = true;
                double size = Dish.SizeOf(part);
                volume += DishVolume * size * size * size;
                continue;
            }
            var (partMin, partMax) = part.BoundingBoxVehicleAsmb;
            min = double3.Min(min, partMin);
            max = double3.Max(max, partMax);
            others = true;
        }
        if (!any) return false;
        double3 box = max - min;
        // VehicleProperties.RecomputeAerodynamicProperties: the cylinder along X inside the box.
        if (others && box.X > 0.0 && box.Y > 0.0 && box.Z > 0.0)
            volume += Math.PI / 4.0 * box.X * box.Y * box.Z;
        return true;
    }
}
