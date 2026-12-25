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
        harmony.Patch(Find(typeof(PhysicsBubble), "FullPhysicsUnconstrainedStep"), prefix: Hook(nameof(BeforeUnconstrainedStep)),
            postfix: Hook(nameof(AfterUnconstrainedStep)));
        HeavyInertia.Apply(harmony);
        KittenPatches.Apply(harmony);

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
        park.Now = time;
        park.Parked.Clear();
        MakeUnit(drum);
        BalanceControl.Tick(drum, info!, park);
        SpinControl.Tick(drum, info!, time);
        AttitudeControl.Tick(drum, info!, time);
        PopUps.Apply(states, park, drum, info!, time);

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
            Rebase(entry, drum, info!);
            Measure(entry, drum, info!);
        }
        foreach (VehicleUpdateState body in states)
        {
            if (body == drum) continue;
            ParkEntry entry = park.Entries[body];
            bool letGo = ParkRegistry.TakeUnpark(body.ReadOnlyVehicle) || letAllGo;
            double energy = entry.Energy;
            ElevatorControl.Carry(body, info!, time, bubble.SimStep.NextTime.Seconds());
            if (SledControl.HeldBy(body) is { } held)
            {
                RestState was = entry.Rest;
                entry.IsHeld = true;
                if (!entry.IsParked) entry.Rest = new RestState(ParkPhase.Parked, time, ParkReason.None);
                Freeze(entry, drum, info!);
                SledControl.Place(entry, held, info!, time);
                Carry(entry, bubble, park, drum);
                ParkRegistry.Publish(body, was, entry.Rest, energy);
                continue;
            }
            entry.IsHeld = false;
            ParkReason block = Block(entry, drum, info!, dims, letGo);
            if (block == ParkReason.None && ElevatorControl.IsInTheWay(info!, dims, entry.InDrum, body.GetReadOnlyProps().BoundingSphereRadiusBody, time, bubble.SimStep.NextTime.Seconds()))
                block = ParkReason.Elevator;
            if (block == ParkReason.None && IsThreatened(park, entry, settings)) block = ParkReason.Threat;
            RestState before = entry.Rest;
            entry.Rest = RestTest.Advance(before, new RestFacts(time, energy, drumOnRails, block), settings);
            if (before.Phase == ParkPhase.Parked && !entry.IsParked) Unpark(entry, drum, entry.Rest.Reason != ParkReason.DrumMassChanged);
            else if (before.Phase != ParkPhase.Parked && entry.IsParked) Park(entry, drum, info!);
            if (entry.IsParked) Carry(entry, bubble, park, drum);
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

    /// <summary>
    /// A step with contacts leaves the attitude rounded to floats, a ten-millionth off length 1. On rails the game turns the rates into space
    /// and back by it at every step, which tilts them by that much each time and always the same way: a wobble of centimetres builds up.
    /// </summary>
    private static void MakeUnit(VehicleUpdateState drum)
    {
        ref KinematicStates state = ref drum.Kinematic;
        double off = state.Body2Phys.LengthSquared() - 1.0;
        if (Math.Abs(off) < 1e-14) return;
        state.Body2Phys = state.Body2Phys.NormalizedOrZero();
        Hits.Count(ref Hits.AttitudeMended);
    }

    private static void Carry(ParkEntry entry, PhysicsBubble bubble, BubblePark park, VehicleUpdateState drum)
    {
        // The game's rails decision has just run for the body alone; it rides with the drum.
        entry.Body.GetNewProps().Situation = drum.GetReadOnlyProps().Situation;
        if (AnalyticWrite.ExpiresBefore(entry.Body, bubble.SimStep.NextTime)) AnalyticWrite.HoldPlan(entry.Body);
        park.Parked.Add(entry);
    }

    /// <summary>
    /// Something docked to the drum or left it, a sled perhaps: its centre of mass is somewhere else, the drum itself is not, and a parked body
    /// keeps its place in it.
    /// </summary>
    private static void Rebase(ParkEntry entry, VehicleUpdateState drum, DrumInfo info)
    {
        if (!entry.IsParked || entry.DrumParts == info.PartCount) return;
        entry.Offset += info.CentreBody - entry.DrumCentre;
        Freeze(entry, drum, info);
    }

    private static void Freeze(ParkEntry entry, VehicleUpdateState drum, DrumInfo info)
    {
        entry.DrumMass = drum.GetReadOnlyProps().TotalMass;
        entry.DrumCentre = info.CentreBody;
        entry.DrumParts = info.PartCount;
    }

    private static void Measure(ParkEntry entry, VehicleUpdateState drum, DrumInfo info)
    {
        ref KinematicStates b = ref entry.Body.Kinematic;
        ref KinematicStates d = ref drum.Kinematic;
        Vec3 from = (b.PositionPhys - d.PositionPhys).ToVec3(), speed = (b.VelocityPhys - d.VelocityPhys).ToVec3();
        Vec3 omega = d.AngularVelocityPhys.ToVec3();
        entry.Energy = RestTest.Energy(from, speed, omega, b.AngularVelocityPhys.ToVec3(), entry.Arm);
        entry.Slip = RestTest.Slip(from, speed, omega).Length;
        entry.InDrum = (from.ToDouble3().Transform(d.Body2Phys.Inverse()) - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
    }

    /// <summary>Whether a body on the move comes close to this one. All entries are measured.</summary>
    private static bool IsThreatened(BubblePark park, ParkEntry entry, in RestSettings settings)
    {
        foreach (ParkEntry mover in park.Entries.Values)
        {
            if (mover == entry || mover.IsParked) continue;
            double gap = (mover.Body.Kinematic.PositionPhys - entry.Body.Kinematic.PositionPhys).Length() - Radii(mover, entry);
            if (RestTest.Threatens(gap, mover.Energy, mover.Slip, settings)) return true;
        }
        return false;
    }

    private static double Radii(ParkEntry a, ParkEntry b)
        => (double)a.Body.GetReadOnlyProps().BoundingSphereRadiusBody + b.Body.GetReadOnlyProps().BoundingSphereRadiusBody;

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

    private static void Park(ParkEntry entry, VehicleUpdateState drum, DrumInfo info)
    {
        ref KinematicStates b = ref entry.Body.Kinematic;
        ref KinematicStates d = ref drum.Kinematic;
        LadderPark.FreezeOffset(b.PositionPhys, b.Body2Phys, d.PositionPhys, d.Body2Phys, out entry.Offset, out entry.Body2Drum);
        Freeze(entry, drum, info);
    }

    /// <summary>Lets a parked body go at once, moving with the wall, for something that is about to push it.</summary>
    public static void LetGo(ParkEntry entry, VehicleUpdateState drum, double time)
    {
        RestState before = entry.Rest;
        entry.Rest = new RestState(ParkPhase.Awake, time, ParkReason.Request);
        Unpark(entry, drum, offsetHolds: true);
        ParkRegistry.Publish(entry.Body, before, entry.Rest, 0.0);
    }

    private static void Unpark(ParkEntry entry, VehicleUpdateState drum, bool offsetHolds)
    {
        // Once more exactly with the wall, so contacts start again with nothing between the two speeds.
        // Its flight plan looks ahead again too.
        if (offsetHolds) AnalyticWrite.FollowDrum(entry, drum, searchEvents: true);
        else AnalyticWrite.ForceFromKinematic(entry.Body, searchEvents: true);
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

    /// <summary>
    /// Lets the body's contacts work again, at once. A pair that is only no longer suppressed is to the game two craft that
    /// have just separated, which pass through each other until they are clear: a body on the floor would sink into it. An
    /// exonerated pair is one that has come clear, and its contacts count.
    /// </summary>
    private static void Release(ParkEntry entry)
    {
        CollisionAvoidancePair? ladder = entry.Body.LadderSuppressionPair;
        foreach (CollisionAvoidancePair pair in entry.Body.CollisionAvoidancePairs)
            if (pair != ladder)
            {
                pair.SuppressAllContacts = false;
                pair.Exonerated = true;
            }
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
                    foreach (DockedBall ship in info.Docked) wall = Math.Min(wall, (inDrum.ToVec3() - ship.Centre).Length - ship.Radius - radius);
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

    private static void BeforeDetectCollisions(ConstraintSim __instance, double dt)
    {
        Hits.Count(ref Hits.DetectCollisions);
        try
        {
            if (ParkOf(__instance) is not { Drum: { } drum } park) return;
            if (park.Info is { } info && Mod.Dims is { } dims) CabinBodies.Place(__instance, park, drum, info, dims, park.Now, dt);
            if (park.Parked.Count > 0) SuppressContacts(park, drum);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    private static void BeforeSimulate(ConstraintSim __instance, ref SimStep simStep)
    {
        Hits.Count(ref Hits.Simulate);
        try
        {
            if (ParkOf(__instance) is not { Drum: { } drum } park) return;
            if (park.Info is { } info && Mod.Dims is { } dims)
            {
                park.Now = simStep.PreviousTime.Seconds();
                foreach (ParkEntry entry in park.Entries.Values)
                    if (!entry.IsParked) Measure(entry, drum, info);
                CabinBodies.Place(__instance, park, drum, info, dims, park.Now, simStep.DeltaTime);
            }
            KittenPatches.BeforeSimulate(__instance, park, drum, simStep.DeltaTime);
            BallRolling.BeforeSimulate(__instance, park, drum, simStep.DeltaTime);
            // What the kittens are told after the step is of its end.
            park.Now = simStep.NextTime.Seconds();
            if (park.Parked.Count == 0) return;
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
            WakeThreatened(__instance, park, position, velocity, turning);
            SuppressContacts(park, drum);
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }

    /// <summary>
    /// The park tick comes once for a whole contact step, which under warp holds seconds of small ones: a body on the move
    /// is looked at again before each of them, so that it meets a parked one awake.
    /// </summary>
    private static void WakeThreatened(ConstraintSim sim, BubblePark park, double3 drumPosition, double3 drumVelocity, double3 turning)
    {
        RestSettings settings = ParkRegistry.Settings;
        foreach (ParkEntry mover in park.Entries.Values)
        {
            if (mover.IsParked || !sim.Simulation.Bodies.BodyExists(mover.Body.BepuHandles.Body)) continue;
            BodyReference body = sim.Simulation.Bodies[mover.Body.BepuHandles.Body];
            double3 position = Double3Ex.FromBepu(body.Pose.Position);
            Vec3 from = (position - drumPosition).ToVec3(), speed = (Double3Ex.FromBepu(body.Velocity.Linear) - drumVelocity).ToVec3();
            double energy = RestTest.Energy(from, speed, turning.ToVec3(), Double3Ex.FromBepu(body.Velocity.Angular).ToVec3(), mover.Arm);
            if (energy <= settings.RestEnergy) continue;
            double slip = RestTest.Slip(from, speed, turning.ToVec3()).Length;
            for (int i = park.Parked.Count - 1; i >= 0; i--)
            {
                ParkEntry parked = park.Parked[i];
                if (parked.IsHeld) continue;
                double gap = (Double3Ex.FromBepu(sim.Simulation.Bodies[parked.Body.BepuHandles.Body].Pose.Position) - position).Length()
                             - Radii(mover, parked);
                if (!RestTest.Threatens(gap, energy, slip, settings)) continue;
                RestState before = parked.Rest;
                parked.Rest = new RestState(ParkPhase.Awake, before.Since, ParkReason.Threat);
                park.Parked.RemoveAt(i);
                Release(parked);
                ParkRegistry.Publish(parked.Body, before, parked.Rest, parked.Energy);
                Hits.Count(ref Hits.WokenInStep);
            }
        }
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

    /// <summary>How the drum turned before a step.</summary>
    private readonly record struct Turning(VehicleUpdateState? Drum, Attitude Attitude, Vec3 Rates, Moments Inertia);

    /// <summary>
    /// Off rails without contacts, as when a docked ship fires its thrusters, the game takes the turning rate through the inertia and
    /// its inverse as floats, which rounds the drum's by far more than thrusters change it. So it is turned here in doubles
    /// instead (<see cref="RigidTurn"/>), by the torque the game worked out for the step.
    /// </summary>
    private static void BeforeUnconstrainedStep(PhysicsBubble __instance, out Turning __state)
    {
        __state = default;
        if (DrumIndex.IsEmpty || ParkRegistry.Get(__instance) is not { Drum: { } drum } || drum.GetReadOnlyProps().Situation.IsOnRails()) return;
        doubleQuat q = drum.Kinematic.Body2Phys;
        var attitude = new Attitude(q.X, q.Y, q.Z, q.W);
        __state = new Turning(drum, attitude, attitude.RotateBack(drum.Kinematic.AngularVelocityPhys.ToVec3()), HeavyInertia.Of(in drum.GetReadOnlyProps()));
    }

    private static void AfterUnconstrainedStep(PhysicsBubble __instance, ref SimStep subStep, Turning __state)
    {
        Hits.Count(ref Hits.UnconstrainedStep);
        if (__state.Drum is { } drum)
        {
            // The game's own estimate at both ends of the step. Mass that leaves takes its share of the spin along, so the rates do not feel it.
            Vec3 torque = 0.5 * (drum.Disturbances[0].TorqueBody + drum.Disturbances[1].TorqueBody).ToVec3();
            (Attitude q, Vec3 rates) = RigidTurn.Step(__state.Attitude, __state.Rates, __state.Inertia, torque, subStep.DeltaTime);
            drum.Kinematic.AngularVelocityPhys = q.Rotate(rates).ToDouble3();
            drum.Kinematic.Body2Phys = new doubleQuat(q.X, q.Y, q.Z, q.W);
            DrumPush.Add(torque, subStep.DeltaTime);
            Hits.Count(ref Hits.DrumTurned);
        }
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
                KittenPatches.AfterFollow(entry, drum);
                Hits.Count(ref Hits.Followed);
            }
        }
        catch (Exception ex) { Hits.Fault(ex); }
    }
}
