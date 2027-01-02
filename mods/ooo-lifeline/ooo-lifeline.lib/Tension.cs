using BepuPhysics;
using BepuPhysics.Constraints;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using System.Numerics;

namespace OutOfOptions.Lifeline;

// No persistent solver handles. KSA can pool a bubble or change its bodies
// between two calls. Install only around the actual native contact solve.
internal static partial class Tension
{
    private readonly record struct Link(Vehicle Start, double3 Begin, Vehicle Ship, double3 Point, float Length, bool Coasting, bool Routed, SpringSettings Spring);
    private static Link[] links = new Link[4];
    internal static int Count { get; private set; }
    internal static long Steps;
    internal static void Reset()
    {
        Warp = Universe.GetSimulationSpeed() >= 600;
        Array.Clear(links, 0, Count);
        Count = 0;
    }

    internal static void Publish(Line line)
    {
        if (Count == links.Length) Array.Resize(ref links, Count * 2);
        var route = line.Cable.Route;
        var a = line.Source.Ship;
        var b = line.Anchor.Ship;
        var first = line.Begin + double3.Unpack(route.EndPin).Transform(a.Body2Cce.Inverse());
        var last = line.Point + double3.Unpack(route.StartPin).Transform(b.Body2Cce.Inverse());
        links[Count++] = new(a, first, b, last, Math.Max(.02f,line.SolverLength-route.Wrapped),
            line.Length == line.Target && !line.Waiting, route.Blocked || route.Count > 2,
            new SpringSettings(Math.Clamp(Lifelines.Frequency, 1, 10), Math.Clamp(Lifelines.Damping, .05f, 1)));
    }

    // Contact prediction can leave a long line's ends in different bubbles
    // forever (especially immediately after loading a save). Join only active
    // pairs after orphan placement and before KSA builds its contact islands.
    [HarmonyPatch(typeof(VehicleUpdateTask), "MergeBubbles")]
    private static class Join
    {
        private static readonly AccessTools.FieldRef<Vehicle,VehicleUpdateState> State =
            AccessTools.FieldRefAccess<Vehicle,VehicleUpdateState>("_threadWorkerUpdateState");

        static void Prefix()
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var link = ref links[i];
                var a = State(link.Start)?.Bubble;
                var b = State(link.Ship)?.Bubble;
                if (a == null || b == null || a == b || a.Parent != b.Parent) continue;
                if (a.NumVehicles > b.NumVehicles) a.MergeFrom(b);
                else b.MergeFrom(a);
            }
        }
    }

    [HarmonyPatch(typeof(PhysicsBubble), "KittenWantsWake")]
    private static class Wake
    {
        static void Postfix(VehicleUpdateState vehicleState, ref bool __result)
        {
            for (int i = 0; !__result && i < Count; i++)
                __result = vehicleState.ReadOnlyVehicle == links[i].Start || vehicleState.ReadOnlyVehicle == links[i].Ship;
        }
    }

    [HarmonyPatch(typeof(PhysicsBubble), "ComputeBubbleUnconstrainedTime")]
    private static class Near
    {
        static void Postfix(List<VehicleUpdateState> ____vehicleStates, ref bool anyPairNearContact)
        {
            for (int i = 0; !anyPairNearContact && i < Count; i++)
            {
                bool eva = false, ship = false;
                foreach (var state in ____vehicleStates)
                {
                    eva |= state.ReadOnlyVehicle == links[i].Start;
                    ship |= state.ReadOnlyVehicle == links[i].Ship;
                }
                anyPairNearContact = eva && ship;
            }
        }
    }

    private static bool Pair(ConstraintSim sim, in Link link, out VehicleUpdateState suit, out VehicleUpdateState host)
    {
        suit = host = null!;
        foreach (var entry in sim.HandleToState)
        {
            if (entry.Value.ReadOnlyVehicle == link.Start) suit = entry.Value;
            if (entry.Value.ReadOnlyVehicle == link.Ship) host = entry.Value;
            if (suit != null && host != null) return true;
        }
        return false;
    }

    [HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.UpdateIsAnyConstrained))]
    private static class Constrained
    {
        static void Postfix(ConstraintSim __instance)
        {
            for (int i = 0; !__instance.IsAnyConstrained && i < Count; i++)
                __instance.IsAnyConstrained = Pair(__instance, links[i], out _, out _);
        }
    }

    internal static DistanceLimit Limit(Vector3 a, Vector3 b, float length, SpringSettings spring) =>
        new(a, b, 0, length, spring);

    [HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.Simulate))]
    private static class Solve
    {
        [ThreadStatic] private static ConstraintHandle[]? handles;

        static void Prefix(ConstraintSim __instance, out int __state)
        {
            __state = 0;
            if (Count == 0) return;
            if (handles == null || handles.Length < Count * 2) handles = new ConstraintHandle[links.Length * 2];
            var sim = __instance.Simulation;
            for (int i = 0; i < Count; ++i)
            {
                ref readonly var link = ref links[i];
                if (!Pair(__instance, in link, out var eva, out var ship)) continue;
                var a = eva.BepuHandles.Body;
                var b = ship.BepuHandles.Body;
                if (sim.Bodies[a].Kinematic && sim.Bodies[b].Kinematic) continue;
                var localA = (float3.Pack(link.Begin) - eva.GetReadOnlyProps().CenterOfMassAsmb).ToBepu();
                var localB = (float3.Pack(link.Point) - ship.GetReadOnlyProps().CenterOfMassAsmb).ToBepu();
                var limit = Limit(localA, localB, link.Length, link.Spring);
                var stop = Limit(localA, localB, link.Length + .18f, new SpringSettings(35, 1));
                var elastic = sim.Solver.Add(a, b, in limit);
                handles[__state++] = elastic;
                var hard = sim.Solver.Add(a, b, in stop);
                handles[__state++] = hard;
                Interlocked.Increment(ref Steps);
            }
        }

        static void Finalizer(ConstraintSim __instance, int __state)
        {
            while (__state > 0) __instance.Simulation.Solver.Remove(handles![--__state]);
        }
    }
}
