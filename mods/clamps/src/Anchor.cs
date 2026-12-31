using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.Clamps;

// Hold the assembly origin in body-fixed planetary coordinates. Propellant changes
// the COM offset during a burn. Holding the COM itself would move the airframe.
internal sealed class Anchor(double3 origin, doubleQuat attitude, Celestial body)
{
    internal double3 Origin = origin;
    private int adjust;

    // Queue an absolute height change for the simulation thread. Removing the
    // tallest clamp alone must never lower the vehicle during a powered release.
    internal void RequestAdjustment() => Interlocked.Exchange(ref adjust, 1);

    private void Adjust(Vehicle v)
    {
        if (Volatile.Read(ref adjust) == 0 || Interlocked.Exchange(ref adjust, 0) == 0) return;
        // The patched spawn bound already includes both hulls and the requested gap.
        var pad = Origin + (v.Parts.ComputeSpawnBoundingBoxAsmb().Min.X * double3.UnitX).Transform(Attitude);
        Origin -= pad.Normalized() * Height(Body, pad);
    }
    internal readonly doubleQuat Attitude = attitude;
    internal readonly Celestial Body = body;
    internal long Steps;
    internal static readonly ConditionalWeakTable<Vehicle, Anchor> Held = new();
    internal static readonly Func<Celestial, double3, double> PadHeight =
        AccessTools.Method(typeof(Vehicle), "GetLaunchPadHeightAtDirCcf")
            .CreateDelegate<Func<Celestial, double3, double>>();

    internal static double Height(Celestial planet, double3 point)
    {
        var dir = point.Normalized();
        return point.Length() - planet.MeanRadius - planet.GetTerrainHeightFromDirCcf(dir) - PadHeight(planet, dir);
    }

    [HarmonyPatch(typeof(VehicleUpdateState), nameof(VehicleUpdateState.PrepareFromVehicle))]
    internal static class Prepare
    {
        static void Postfix(VehicleUpdateState __instance)
        {
            var v = __instance.ReadOnlyVehicle;
            var tree = v.Parts;
            // A released tower is a standalone KSA vessel. Leave it fixed too.
            foreach (var clamp in tree.Modules.Get<HoldDown>())
            {
                if (tree.Count > 1 && clamp.Parent.Connectors[0].Connection == null)
                    continue;
                if (v.Parent is not Celestial planet) break;
                if (Held.TryGetValue(v, out var existing) && existing.Body == planet)
                {
                    existing.Adjust(v);
                    return;
                }
                v.GetPhysicsStates().GetStatesCcf(out var p, out var velocity, out var rotation);
                if (velocity.LengthSquared() > 4) break;
                var root = p - v.CenterOfMassAsmb.Transform(rotation);
                var lowest = root + (double3.UnitX * tree.ComputeBoundingBoxAsmb().Min.X).Transform(rotation);
                // Never tether orbital designs or vehicles already in flight.
                double height = Height(planet, lowest);
                if (!double.IsFinite(height) ||
                    height < -4 || height > (tree.Count == 1 ? 1000 : 56)) break;
                Held.AddOrUpdate(v, new Anchor(root, rotation, planet));
                return;
            }
            if (Held.TryGetValue(v, out _)) Held.Remove(v);
        }
    }

    // Both integrators still run, including normal thrust, fuel consumption and staging.
    // Project every solver result onto the fixed pose before the next step can use it.
    private static void Project(VehicleUpdateState state, ConstraintSim? sim)
    {
        if (!Held.TryGetValue(state.ReadOnlyVehicle, out var anchor)) return;
        var s = state.GetNewStates();
        bool detached = state.ReadOnlyVehicle.Parts.Count == 1;
        if (detached && sim == null && s.Props.Situation.IsOnRails()) return;
        var offset = double3.Unpack(s.Props.CenterOfMassAsmb).Transform(anchor.Attitude);
        float motionless = s.Props.MotionlessTime;
        s.UpdateFromSurface(s.Origin.Time, anchor.Body, anchor.Origin + offset, anchor.Attitude, s.Props.Situation);
        // UpdateFromSurface resets the inactivity timer. Detached towers
        // should still qualify for KSA's normal transition to landed rails.
        if (detached) s.Props.MotionlessTime = motionless;
        if (s.Origin.BubFrame == BubbleFrame.Ccf)
            s.Kinematic.VelocityPhys = -s.Origin.VelocityBub;
        if (sim != null)
        {
            var body = sim.Simulation.Bodies[state.BepuHandles.Body];
            s.Kinematic.CopyToBepu(ref body);
        }
        anchor.Steps++;
    }

    [HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.ReadBackFromSim))]
    internal static class Substep
    {
        static void Postfix(ConstraintSim __instance, VehicleUpdateState vehicleState) => Project(vehicleState, __instance);
    }

    [HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.UpdateVehicleFromSim))]
    internal static class AfterBurn
    {
        static void Postfix(ConstraintSim __instance, VehicleUpdateState vehicleState) => Project(vehicleState, __instance);
    }

    [HarmonyPatch(typeof(PhysicsBubble), "IngestStepKinematicMeasurements")]
    internal static class FreeStep
    {
        static void Prefix(PhysicsBubble __instance, VehicleUpdateState vehicleState)
        {
            // Both integration paths ingest measurements. Constrained steps
            // have already projected the post-burn pose in UpdateVehicleFromSim.
            if (__instance.ConstraintSim?.IsAnyConstrained != true) Project(vehicleState, null);
        }
    }
}
