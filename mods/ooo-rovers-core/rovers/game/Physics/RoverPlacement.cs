using System.Numerics;
using System.Reflection;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Builds a ground-relative pose before KSA replaces the native body.</summary>
internal static class RoverPlacement
{
    private static readonly MethodInfo? PadHeight = typeof(Vehicle).GetMethod("GetLaunchPadHeightAtDirCcf",
        BindingFlags.NonPublic | BindingFlags.Static);

    internal static double3 North(double3 up)
    {
        double3 east = double3.Cross(double3.UnitZ, up).NormalizeOrZero();
        if (east.LengthSquared() < 0.5) east = double3.UnitY;
        return double3.Cross(up, east);
    }

    internal static InputEvents.TeleportInputData OnWheels(Vehicle vehicle, RoverRig rig, Quaternion frame,
        Celestial body, double3 up, double3 forward, double clearance, double speed = 0,
        double minimumCentreHeight = double.NegativeInfinity)
    {
        double3 right = double3.Cross(forward, up);
        double3 RoverToCcf(Vector3 v) => up * v.X + right * v.Y + forward * v.Z;
        double height = minimumCentreHeight;
        foreach (WheelMount wheel in rig.Wheels)
        {
            double3 direction = (up * body.MeanRadius + RoverToCcf(wheel.Hub)).Normalized();
            double pad = PadHeight?.Invoke(null, [body, direction]) is double lift ? lift : 0;
            double ground = body.GetTerrainHeightFromDirCcf(direction) + pad;
            height = Math.Max(height, ground - (wheel.Hub.X - wheel.Wheel.Radius));
        }
        if (!double.IsFinite(height)) throw new InvalidOperationException("Could not find solid ground under the rover.");

        Quaternion toRover = Quaternion.Inverse(frame);
        double3 nose = RoverToCcf(Vector3.Transform(Vector3.UnitX, toRover));
        double3 down = RoverToCcf(Vector3.Transform(Vector3.UnitZ, toRover));
        return AtPose(vehicle, body, up * (body.MeanRadius + height + clearance), nose, down, forward * speed);
    }

    internal static InputEvents.TeleportInputData AtPose(Vehicle vehicle, Celestial body, double3 positionCcf,
        double3 noseCcf, double3 downCcf, double3 velocityCcf = default)
    {
        UniverseTime time = Universe.GetNextSimStep().NextTime;
        var ccf2Cce = body.GetCcf2Cce(time);
        var attitude = Vehicle.ComputeBody2Cce(noseCcf.Transform(ccf2Cce), (-downCcf).Transform(ccf2Cce));
        var ccf2Cci = body.GetCcf2Cci(time);
        double3 positionCci = positionCcf.Transform(ccf2Cci);
        double3 spin = ((IParentBody)body).GetAngularVelocityCci();
        double3 rates = spin.Transform(body.GetCci2Cce()).Transform(attitude.Inverse());
        double3 velocityCci = double3.Cross(spin, positionCci) + velocityCcf.Transform(ccf2Cci);
        var orbit = Orbit.CreateFromStateCci(body, time, positionCci, velocityCci, vehicle.Orbit.OrbitLineColor);
        return new InputEvents.TeleportInputData { Vehicle = vehicle, Orbit = orbit, Body2Cce = attitude, BodyRates = rates };
    }
}
