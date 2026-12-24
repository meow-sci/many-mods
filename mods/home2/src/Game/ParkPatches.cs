using System;
using System.Collections.Generic;
using System.Reflection;
using BepuPhysics;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The five patches that park bodies on the drum. The game has this for one case, a kitten on a ladder: its pose is
/// frozen against the host, their contacts are off, and it is carried along, so no step is too long. These do the same for
/// any body at rest in the turning drum.
/// </summary>
/// <remarks>
/// All run on the thread that solves the bubble, outside its parallel sections. Only large methods are patched: the small
/// helpers beside them are inlined by the JIT, and a patch on one silently never runs (<see cref="Hits"/> shows it).
/// </remarks>
internal static class ParkPatches
{
    private delegate double AccelBound(VehicleUpdateState vehicleState, out UniverseTime? nextManeuver);

    private static readonly AccessTools.FieldRef<PhysicsBubble, List<VehicleUpdateState>> StatesOf =
        AccessTools.FieldRefAccess<PhysicsBubble, List<VehicleUpdateState>>("_vehicleStates");

    private static AccelBound _accelBound = null!;

    public static void Apply(Harmony harmony)
    {
        _accelBound = AccessTools.MethodDelegate<AccelBound>(Find(typeof(PhysicsBubble), "ComputeAccelBound"));
        harmony.Patch(Find(typeof(PhysicsBubble), "UpdateLadderParkStates"), postfix: Hook(nameof(AfterRailsDecisions)));
        harmony.Patch(Find(typeof(PhysicsBubble), "ComputeBubbleUnconstrainedTime"), prefix: Hook(nameof(PairScan)));
        harmony.Patch(Find(typeof(ConstraintSim), nameof(ConstraintSim.DetectCollisions)), prefix: Hook(nameof(BeforeDetectCollisions)));
        harmony.Patch(Find(typeof(ConstraintSim), nameof(ConstraintSim.Simulate)), prefix: Hook(nameof(BeforeSimulate)));
        harmony.Patch(Find(typeof(PhysicsBubble), "FullPhysicsConstrainedStep"), postfix: Hook(nameof(AfterConstrainedStep)));
        harmony.Patch(Find(typeof(PhysicsBubble), "FullPhysicsUnconstrainedStep"), postfix: Hook(nameof(AfterUnconstrainedStep)));

        static MethodInfo Find(Type type, string name) => AccessTools.DeclaredMethod(type, name)
                                                          ?? throw new MissingMethodException($"{type.Name}.{name} not found");
        static HarmonyMethod Hook(string name) => new(typeof(ParkPatches), name);
    }

    /// <summary>The bubble's vehicles. Solver thread, or the main thread at the simulation point.</summary>
    public static List<VehicleUpdateState> VehiclesOf(PhysicsBubble bubble) => StatesOf(bubble);

    // ---- P1: the park tick --------------------------------------------------------------------------

    /// <summary>
    /// Once a sub-step, right after the game has decided which vehicles are on rails and before it moves its origin.
    /// </summary>
    private static void AfterRailsDecisions(PhysicsBubble __instance, double time)
    {
        Hits.Count(ref Hits.ParkTick);
        try { Tick(__instance, time); }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    private static void Tick(PhysicsBubble bubble, double time)
    {
        List<VehicleUpdateState> states = StatesOf(bubble);
        VehicleUpdateState? drum = null;
        DrumInfo? info = null;
        if (!DrumIndex.IsEmpty)
            foreach (VehicleUpdateState state in states)
                if (DrumIndex.TryGet(state.ReadOnlyVehicle, out DrumInfo found))
                {
                    drum = state;
                    info = found;
                    break;
                }
        BubblePark? park = ParkRegistry.Get(bubble);
        if (drum == null || Mod.Dims is not { } dims)
        {
            if (park == null) return;
            DropAll(park);
            ParkRegistry.Forget(bubble);
            return;
        }
        park ??= ParkRegistry.GetOrAdd(bubble);
        if (park.Drum != drum) DropAll(park);
        park.Drum = drum;
        park.Info = info;
        park.Tick++;
        park.Parked.Clear();

        int unparkAll = ParkRegistry.UnparkAllCount;
        bool letAllGo = park.UnparkSeen != unparkAll;
        park.UnparkSeen = unparkAll;
        RestSettings settings = ParkRegistry.Settings;
        bool drumOnRails = drum.GetReadOnlyProps().Situation.IsOnRails();
        foreach (VehicleUpdateState body in states)
        {
            if (body == drum) continue;
            if (!park.Entries.TryGetValue(body, out ParkEntry? entry)) park.Entries.Add(body, entry = new ParkEntry(body));
            entry.Tick = park.Tick;
            bool letGo = ParkRegistry.TakeUnpark(body.ReadOnlyVehicle) || letAllGo;
            double energy = Energy(body, drum);
            ParkReason block = Block(entry, drum, info!, dims, letGo);
            RestState before = entry.Rest;
            entry.Rest = RestTest.Advance(before, new RestFacts(time, energy, drumOnRails, block), settings);
            if (before.Phase == ParkPhase.Parked && !entry.IsParked) Unpark(entry, drum, entry.Rest.Reason != ParkReason.DrumMassChanged);
            else if (before.Phase != ParkPhase.Parked && entry.IsParked) Park(entry, drum);
            if (entry.IsParked)
            {
                // The game's rails decision has just run for the body alone; it rides with the drum.
                body.GetNewProps().Situation = drum.GetReadOnlyProps().Situation;
                park.Parked.Add(entry);
            }
            ParkRegistry.Publish(body, before, entry.Rest, energy);
        }

        if (park.Entries.Count == states.Count - 1) return;
        foreach (var (body, entry) in park.Entries)
            if (entry.Tick != park.Tick) park.Leaving.Add(body);
        foreach (VehicleUpdateState body in park.Leaving)
        {
            Release(park.Entries[body]);
            park.Entries.Remove(body);
            ParkRegistry.Unpublish(body);
        }
        park.Leaving.Clear();
    }

    private static double Energy(VehicleUpdateState body, VehicleUpdateState drum)
    {
        ref KinematicStates b = ref body.Kinematic;
        ref KinematicStates d = ref drum.Kinematic;
        return RestTest.Energy((b.PositionPhys - d.PositionPhys).ToVec3(), (b.VelocityPhys - d.VelocityPhys).ToVec3(),
            d.AngularVelocityPhys.ToVec3(), b.AngularVelocityPhys.ToVec3());
    }

    private static ParkReason Block(ParkEntry entry, VehicleUpdateState drum, DrumInfo info, DrumDims dims, bool letGo)
    {
        VehicleUpdateState body = entry.Body;
        if (letGo || !ParkRegistry.ParkingEnabled) return ParkReason.Request;
        if (entry.IsParked && entry.DrumMass != drum.GetReadOnlyProps().TotalMass) return ParkReason.DrumMassChanged;
        if (body.FlightComputerOutput.AnyActuatorCommanded || body.AnyActuatorActive()
            || KeyframeAnimationModule.AnyAnimating(body.ReadOnlyVehicle.Parts.States)) return ParkReason.Actuator;
        // A kitten on a ladder is the game's own to hold.
        if (body.IsKitten && (body.ManualControlInputs.ThrusterCommandFlags != ThrusterMapFlags.None || body.ManualControlInputs.GrabHeld
                              || body.LadderWorkerInputs.PendingAttach.Valid || body.LocomotionState.Mode == LocomotionMode.Ladder))
            return ParkReason.KittenInput;
        double3 centre = drum.Kinematic.PositionPhys + info.CentreBody.Transform(drum.Kinematic.Body2Phys);
        return (body.Kinematic.PositionPhys - centre).Length() > dims.BoundingRadiusM ? ParkReason.Outside : ParkReason.None;
    }

    private static void Park(ParkEntry entry, VehicleUpdateState drum)
    {
        ref KinematicStates b = ref entry.Body.Kinematic;
        ref KinematicStates d = ref drum.Kinematic;
        LadderPark.FreezeOffset(b.PositionPhys, b.Body2Phys, d.PositionPhys, d.Body2Phys, out entry.Offset, out entry.Body2Drum);
        entry.DrumMass = drum.GetReadOnlyProps().TotalMass;
    }

    private static void Unpark(ParkEntry entry, VehicleUpdateState drum, bool offsetHolds)
    {
        // Once more exactly with the wall, so contacts start again with nothing between the two speeds.
        if (offsetHolds) AnalyticWrite.FollowDrum(entry, drum);
        Release(entry);
    }

    private static void DropAll(BubblePark park)
    {
        foreach (ParkEntry entry in park.Entries.Values)
        {
            Release(entry);
            ParkRegistry.Unpublish(entry.Body);
        }
        park.Entries.Clear();
        park.Parked.Clear();
        park.Drum = null;
    }

    /// <summary>Lets the body's contacts work again. The pairs themselves lapse on their own.</summary>
    private static void Release(ParkEntry entry)
    {
        CollisionAvoidancePair? ladder = entry.Body.LadderSuppressionPair;
        foreach (CollisionAvoidancePair pair in entry.Body.CollisionAvoidancePairs)
            if (pair != ladder) pair.SuppressAllContacts = false;
    }

    // ---- P2: how long the bubble may coast ----------------------------------------------------------

    /// <summary>
    /// The game's scan of all pairs, which knows vehicles as bounding spheres: anything inside the drum is then in touch
    /// with it, and two bodies carried round by it close on each other. Here a parked pair never meets, and a loose body
    /// is as far from the drum as from its nearest wall.
    /// </summary>
    private static bool PairScan(PhysicsBubble __instance, double contactDt, ref bool anyPairNearContact, ref double __result)
    {
        Hits.Count(ref Hits.PairScan);
        try
        {
            bool parking = ParkRegistry.ParkingEnabled, freeFlight = ParkRegistry.FreeFlightEnabled;
            if (!parking && !freeFlight) return true;
            if (ParkRegistry.Get(__instance) is not { Drum: { } drum, Info: { } info } park || Mod.Dims is not { } dims) return true;
            __result = Scan(__instance, park, drum, info, dims, freeFlight, contactDt, out bool near);
            anyPairNearContact = near;
            return false;
        }
        catch (Exception ex)
        {
            Hits.Fault(ex);
            return true;
        }
    }

    private static double Scan(PhysicsBubble bubble, BubblePark park, VehicleUpdateState drum, DrumInfo info, DrumDims dims,
        bool freeFlight, double contactDt, out bool anyNear)
    {
        List<VehicleUpdateState> states = StatesOf(bubble);
        double mu = bubble.Origin.Parent.Mu;
        double soonest = double.PositiveInfinity;
        anyNear = false;
        for (int i = 0; i < states.Count; i++)
        {
            VehicleUpdateState a = states[i];
            bool aCarried = a == drum || IsParked(park, a);
            ref KinematicStates ka = ref a.Kinematic;
            double radiusA = a.GetReadOnlyProps().BoundingSphereRadiusBody;
            double accelA = _accelBound(a, out _);
            double parentA = (bubble.Origin.PositionBub + ka.PositionPhys).Length();
            for (int j = i + 1; j < states.Count; j++)
            {
                VehicleUpdateState b = states[j];
                if (aCarried && (b == drum || IsParked(park, b))) continue;
                ref KinematicStates kb = ref b.Kinematic;
                double radiusB = b.GetReadOnlyProps().BoundingSphereRadiusBody;
                double distance = (kb.PositionPhys - ka.PositionPhys).Length();
                double closing = (kb.VelocityPhys - ka.VelocityPhys).Length();
                double acceleration = accelA + _accelBound(b, out _)
                    + PairFreeFlight.ComputeTidalAccelBound(mu, distance, parentA, (bubble.Origin.PositionBub + kb.PositionPhys).Length());
                double time;
                bool near;
                if (freeFlight && (a == drum || b == drum))
                {
                    VehicleUpdateState loose = a == drum ? b : a;
                    double radius = a == drum ? radiusB : radiusA;
                    double3 inBody = (loose.Kinematic.PositionPhys - drum.Kinematic.PositionPhys)
                        .Transform(drum.Kinematic.Body2Phys.Inverse());
                    double3 inDrum = (inBody - info.CentreBody).Transform(info.Drum2Body.Inverse());
                    double wall = WallDistance.FromSphere(dims, inDrum.ToVec3(), radius);
                    time = WallDistance.FreeFlightTime(wall, closing, acceleration);
                    near = WallDistance.IsNear(wall, radius, closing, contactDt);
                }
                else
                {
                    PairFreeFlight.ComputeApproach(distance, radiusA + radiusB, closing, acceleration, contactDt, IsSuppressed(a, b),
                        out time, out near);
                }
                anyNear |= near;
                soonest = Math.Min(soonest, time);
            }
        }
        return soonest;
    }

    private static bool IsParked(BubblePark park, VehicleUpdateState body)
        => park.Entries.TryGetValue(body, out ParkEntry? entry) && entry.IsParked;

    /// <summary>The game's <c>AreContactsSuppressed</c>: a kitten climbing a ladder of the other vehicle.</summary>
    private static bool IsSuppressed(VehicleUpdateState a, VehicleUpdateState b)
    {
        foreach (CollisionAvoidancePair pair in a.CollisionAvoidancePairs)
            if (!pair.Exonerated && pair.SuppressAllContacts && pair.Other(a) == b) return true;
        return false;
    }

    // ---- P3: before the contact solver looks and steps ----------------------------------------------

    private static void BeforeDetectCollisions(ConstraintSim __instance)
    {
        Hits.Count(ref Hits.DetectCollisions);
        try
        {
            if (ParkOf(__instance) is { Parked.Count: > 0, Drum: { } drum } park) SuppressContacts(park, drum);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    private static void BeforeSimulate(ConstraintSim __instance)
    {
        Hits.Count(ref Hits.Simulate);
        try
        {
            if (ParkOf(__instance) is not { Parked.Count: > 0, Drum: { } drum } park) return;
            SuppressContacts(park, drum);
            // Without a wall to push it a parked body flies straight on between two steps: put it back before each.
            BodyReference host = __instance.Simulation.Bodies[drum.BepuHandles.Body];
            double3 position = Double3Ex.FromBepu(host.Pose.Position), velocity = Double3Ex.FromBepu(host.Velocity.Linear);
            double3 turning = Double3Ex.FromBepu(host.Velocity.Angular);
            doubleQuat attitude = DoubleQuatEx.FromBepu(host.Pose.Orientation);
            foreach (ParkEntry entry in park.Parked)
            {
                LadderPark.ApplyOffset(entry.Offset, entry.Body2Drum, position, attitude, velocity, turning,
                    out double3 bodyPosition, out doubleQuat bodyAttitude, out double3 bodyVelocity, out double3 bodyTurning);
                BodyReference body = __instance.Simulation.Bodies[entry.Body.BepuHandles.Body];
                body.Pose.Position = bodyPosition.ToBepu();
                body.Pose.Orientation = bodyAttitude.ToBepu();
                body.Velocity.Linear = bodyVelocity.ToBepu();
                body.Velocity.Angular = bodyTurning.ToBepu();
                Hits.Count(ref Hits.Rewritten);
            }
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    private static BubblePark? ParkOf(ConstraintSim sim)
    {
        if (DrumIndex.IsEmpty) return null;
        foreach (VehicleUpdateState state in sim.HandleToState.Values)
            return state.Bubble is { } bubble ? ParkRegistry.Get(bubble) : null;
        return null;
    }

    /// <summary>The game drops a pair that is not renewed every sub-step (<c>EndCollisionAvoidancePass</c>).</summary>
    private static void SuppressContacts(BubblePark park, VehicleUpdateState drum)
    {
        for (int i = 0; i < park.Parked.Count; i++)
        {
            VehicleUpdateState body = park.Parked[i].Body;
            Suppress(body, drum);
            for (int j = i + 1; j < park.Parked.Count; j++) Suppress(body, park.Parked[j].Body);
        }
    }

    private static void Suppress(VehicleUpdateState a, VehicleUpdateState b)
    {
        CollisionAvoidancePair? pair = null;
        foreach (CollisionAvoidancePair known in a.CollisionAvoidancePairs)
            if (known.Other(a) == b)
            {
                pair = known;
                break;
            }
        pair ??= CollisionAvoidancePair.Link(a, b);
        pair.SuppressAllContacts = true;
        pair.Exonerated = false;
        pair.OverlapThisStep = true;
    }

    // ---- P4, P5: after a step -----------------------------------------------------------------------

    private static void AfterConstrainedStep(PhysicsBubble __instance)
    {
        Hits.Count(ref Hits.ConstrainedStep);
        CarryParked(__instance);
    }

    private static void AfterUnconstrainedStep(PhysicsBubble __instance)
    {
        Hits.Count(ref Hits.UnconstrainedStep);
        CarryParked(__instance);
    }

    private static void CarryParked(PhysicsBubble bubble)
    {
        try
        {
            if (DrumIndex.IsEmpty || ParkRegistry.Get(bubble) is not { Drum: { } drum } park) return;
            foreach (ParkEntry entry in park.Parked)
            {
                AnalyticWrite.FollowDrum(entry, drum);
                Hits.Count(ref Hits.Followed);
            }
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }
}
