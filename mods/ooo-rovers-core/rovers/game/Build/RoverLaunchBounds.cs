using System.Numerics;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Include virtual wheel treads in the game's launch bounds. Native colliders are deliberately
/// smaller than the wheels, so placing a vehicle using only those can begin with its treads inside the pad.
/// The game still chooses the attitude, terrain height, centre of mass and launch location itself.</summary>
internal static class RoverLaunchBounds
{
    // Only read by the harness, and written at the same main-thread spawn-bounds call as the original result.
    internal static double LastNativeMinX { get; private set; }
    internal static double LastMinX { get; private set; }
    internal static int LastWheels { get; private set; }

    internal static void AfterSpawnBounds(PartTree __instance, ref (double3 Min, double3 Max) __result)
    {
        LastNativeMinX = LastMinX = __result.Min.X;
        LastWheels = 0;
        try
        {
            if (RoverSystem.Registry is not { } registry || PartScan.Scan(__instance.Parts, registry.Parts) is not { } layout)
                return;
            var expanded = __result;
            foreach (RoverWheel wheel in layout.Wheels)
            {
                Vector3 axis = Vector3.Transform(Vector3.UnitY, layout.Parts[wheel.Part].Orientation);
                Vector3 extent = WheelEnvelope.HalfExtents(axis, wheel.Radius, wheel.Width);
                Vector3 min = wheel.Hub - extent, max = wheel.Hub + extent;
                expanded.Min = double3.Min(expanded.Min, new double3(min.X, min.Y, min.Z));
                expanded.Max = double3.Max(expanded.Max, new double3(max.X, max.Y, max.Z));
            }
            __result = expanded;
            LastMinX = expanded.Min.X;
            LastWheels = layout.Wheels.Length;
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }
}
