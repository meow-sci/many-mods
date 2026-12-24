using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using BepuPhysics;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// Rolling resistance for the mod's balls on the drum's floor, and for nothing else. The game slows what turns on a planet's
/// ground and has nothing of the kind between two vehicles. Solver thread, before each contact step.
/// </summary>
internal static class BallRolling
{
    /// <summary>How far off the floor a ball that touches it may be, m: contacts give a little.</summary>
    private const double TouchM = 0.05;

    private static Dictionary<string, double>? _radii;
    private static double _coefficient = Rolling.DefaultCoefficient;

    /// <summary>The rolling friction coefficient; 0 is the game's own physics.</summary>
    public static double Coefficient
    {
        get => Volatile.Read(ref _coefficient);
        set => Volatile.Write(ref _coefficient, value >= 0.0 && double.IsFinite(value) ? value : throw new ArgumentException("rolling resistance is 0 or more"));
    }

    /// <summary>How often a ball was slowed.</summary>
    public static long Count;

    /// <summary>The radius of a vehicle that is one of the mod's balls and nothing more.</summary>
    public static double? RadiusOf(Vehicle vehicle)
    {
        _radii ??= Mod.Spawns?.Balls.ToDictionary(b => b.Source!, b => b.BallRadius!.Value);
        ReadOnlySpan<Part> parts = vehicle.Parts.Parts;
        return parts.Length == 1 && _radii != null && _radii.TryGetValue(parts[0].Template.Id, out double radius) ? radius : null;
    }

    /// <summary>What a turning rate counts as to the rest test, m.</summary>
    public static double ArmOf(Vehicle vehicle) => Math.Min(RadiusOf(vehicle) ?? 1.0, 1.0);

    public static void BeforeSimulate(ConstraintSim sim, BubblePark park, VehicleUpdateState drum, double stepTime)
    {
        double coefficient = Coefficient;
        if (!(coefficient > 0.0) || park.Info is not { } info || Mod.Dims is not { } dims) return;
        BodyReference host = sim.Simulation.Bodies[drum.BepuHandles.Body];
        foreach (ParkEntry entry in park.Entries.Values)
        {
            if (entry.IsParked || RadiusOf(entry.Body.ReadOnlyVehicle) is not { } size) continue;
            BodyReference ball = sim.Simulation.Bodies[entry.Body.BepuHandles.Body];
            if (ball.Constraints.Count == 0) continue;
            double3 inBody = Double3Ex.FromBepu(ball.Pose.Position - host.Pose.Position).Transform(DoubleQuatEx.FromBepu(host.Pose.Orientation).Inverse());
            Cylindrical at = DrumFrame.ToCylindrical((inBody - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3());
            if (at.X < dims.SpokeSlabMaxX || at.X > dims.LengthM / 2.0 || SpawnRow.BallRadiusAt(dims, at.X, at.Angle, size) - at.Radius > TouchM) continue;
            double3 turning = Double3Ex.FromBepu(ball.Velocity.Angular - host.Velocity.Angular);
            double rate = turning.Length();
            if (!(rate > 1e-9)) continue;
            double perKg = ball.LocalInertia.InverseMass / ball.LocalInertia.InverseInertiaTensor.XX;
            double lost = Rolling.TurningLost(rate, size, DrumFrame.SpinGravity(host.Velocity.Angular.Length(), at.Radius), coefficient, perKg, stepTime);
            ball.Velocity.Angular -= (turning * (lost / rate)).ToBepu();
            Interlocked.Increment(ref Count);
        }
    }
}
