using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace OutOfOptions.Lifeline;

internal static partial class Tension
{
    private static bool Warp;
    internal static long Coasts, Carries;
    private delegate void Advance(PhysicsBubble bubble,ref PhysicsContext context,in SimStep subStep);

    private static bool Idle(VehicleUpdateState state, double dt)
    {
        ref readonly var env = ref state.GetReadOnlyEnvironment();
        // Stay well above the atmosphere for the whole step, even on an
        // inbound trajectory. Bound radial drop assuming twice local gravity.
        var position = state.Origin.PositionBub+state.Kinematic.PositionPhys;
        var velocity = state.Origin.VelocityBub+state.Kinematic.VelocityPhys;
        double radius = position.Length();
        double inward = Math.Max(0,-double3.Dot(position,velocity)/radius);
        double floor = radius-dt*(inward+dt*state.Origin.Parent.Mu/(radius*radius));
        double hull = state.GetReadOnlyProps().BoundingSphereRadiusBody;
        return floor > .75*radius && floor > env.PhysicsRadius+hull && floor > env.AtmosphereRadius+hull &&
            state.GetReadOnlyProps().Situation is (Situation.Maneuvering or Situation.Freefall) &&
            env.AtmosphericDensity == 0 && !env.InPhysicsRadius && env.ClosestParent == state.Origin.Parent &&
            !state.HadVehicleContactThisFrame && state.DockingEvent == null && state.DestructionEvent == null &&
            state.PartFailureEvent == null && !state.TerrainPatchState.Anchor.IsValid &&
            state.CollisionAvoidancePairs.Count == 0 && !state.FlightComputerOutput.AnyActuatorCommanded &&
            !state.AnyActuatorActive() && state.NumActiveNozzles == 0 && state.NumActiveChutes == 0 &&
            !KeyframeAnimationModule.AnyAnimating(state.ReadOnlyVehicle.Parts.States) &&
            state.ManualControlInputs.ThrusterCommandFlags == ThrusterMapFlags.None &&
            !state.ManualControlInputs.GrabHeld && !state.LadderWorkerInputs.PendingAttach.Valid &&
            (!state.IsKitten || state.LocomotionState.Mode == LocomotionMode.Mmu);
    }

    // Preserve the integrated barycentre and the pair's transverse motion.
    // A common rotation keeps every attachment span and hull clearance intact.
    internal static void Carry(ref KinematicStates a,ref KinematicStates b,in KinematicStates beforeA,
        in KinematicStates beforeB,double ma,double mb,double dt)
    {
        double fb = mb/(ma+mb);
        var center = a.PositionPhys+(b.PositionPhys-a.PositionPhys)*fb;
        var velocity = a.VelocityPhys+(b.VelocityPhys-a.VelocityPhys)*fb;
        var offset = beforeB.PositionPhys-beforeA.PositionPhys;
        var omega = double3.Cross(offset,beforeB.VelocityPhys-beforeA.VelocityPhys)/offset.LengthSquared();
        double rate = omega.Length();
        var turn = rate < 1e-12 ? doubleQuat.Identity : doubleQuat.CreateFromAxisAngle(omega/rate,rate*dt);
        var span = offset.Transform(turn);
        var tangent = double3.Cross(omega,span);
        a.PositionPhys = center-span*fb;
        b.PositionPhys = center+span*(1-fb);
        a.VelocityPhys = velocity-tangent*fb;
        b.VelocityPhys = velocity+tangent*(1-fb);
        a.Body2Phys = beforeA.Body2Phys.Concatenate(turn);
        b.Body2Phys = beforeB.Body2Phys.Concatenate(turn);
        a.AngularVelocityPhys = b.AngularVelocityPhys = omega;
    }

    [HarmonyPatch(typeof(PhysicsBubble),"FullPhysicsConstrainedStep")]
    private static class Coast
    {
        private static readonly Advance FreeStep = AccessTools.Method(typeof(PhysicsBubble),
            "FullPhysicsUnconstrainedStep").CreateDelegate<Advance>();

        static bool Prefix(PhysicsBubble __instance,List<VehicleUpdateState> ____vehicleStates,
            ref PhysicsContext context,in SimStep subStep)
        {
            double dt = subStep.DeltaTime;
            var states = ____vehicleStates;
            if (!Warp || Count == 0 || dt < .1 || states.Count is < 2 or > 4 ||
                __instance.Origin.BubFrame != BubbleFrame.Cci || __instance.Origin.HasAnalyticPrecisionDanger() ||
                __instance.ConstraintSim is not { } sim || sim.HandleToState.Count != states.Count) return true;

            // A launch vehicle can share the EVA bubble. Only one linked pair
            // may use the shortcut. Every other vehicle must be clear to coast.
            VehicleUpdateState? a = null, b = null;
            foreach (var state in states)
            {
                if (!Idle(state,dt) || state.CurrentPatch.EndTime <= subStep.NextTime ||
                    !sim.Simulation.Bodies.BodyExists(state.BepuHandles.Body) ||
                    sim.Simulation.Bodies[state.BepuHandles.Body].Constraints.Count != 0) return true;
                bool member = false;
                for (int i = 0; !member && i < Count; i++)
                    member = links[i].Start == state.ReadOnlyVehicle || links[i].Ship == state.ReadOnlyVehicle;
                if (!member) continue;
                if (state.GetReadOnlyProps().Situation != Situation.Maneuvering) return true;
                if (a == null) a = state;
                else if (b == null) b = state;
                else return true;
            }
            if (a == null || b == null) return true;
            var ka = a.Kinematic;
            var kb = b.Kinematic;
            var offset = kb.PositionPhys-ka.PositionPhys;
            double separation = offset.Length();
            double speed = (kb.VelocityPhys-ka.VelocityPhys).Length();
            var origin = __instance.Origin.PositionBub;
            double tidal = PairFreeFlight.ComputeTidalAccelBound(__instance.Parent.Mu,separation,
                (origin+ka.PositionPhys).Length(),(origin+kb.PositionPhys).Length());
            double travel = dt*(speed+tidal*dt);
            ref readonly var pa = ref a.GetReadOnlyProps();
            ref readonly var pb = ref b.GetReadOnlyProps();
            double clearance = separation-pa.BoundingSphereRadiusBody-pb.BoundingSphereRadiusBody;
            if (!(clearance > .1 && speed < Math.Min(.5,.2*separation) && pa.TotalMass > 0 && pb.TotalMass > 0 &&
                ka.AngularVelocityPhys.LengthSquared() < .04 && kb.AngularVelocityPhys.LengthSquared() < .04)) return true;
            for (int i = 0; i < states.Count; i++)
            {
                var u = states[i];
                for (int j = i+1; j < states.Count; j++)
                {
                    var v = states[j];
                    if ((u == a && v == b) || (u == b && v == a)) continue;
                    double gap = (u.Kinematic.PositionPhys-v.Kinematic.PositionPhys).Length();
                    double relative = (u.Kinematic.VelocityPhys-v.Kinematic.VelocityPhys).Length();
                    double acceleration = PairFreeFlight.ComputeTidalAccelBound(__instance.Parent.Mu,gap,
                        (origin+u.Kinematic.PositionPhys).Length(),(origin+v.Kinematic.PositionPhys).Length());
                    double margin = u.GetReadOnlyProps().BoundingSphereRadiusBody+v.GetReadOnlyProps().BoundingSphereRadiusBody+
                        PairFreeFlight.ContactMarginMeters;
                    if (!(gap > margin+travel+dt*(relative+acceleration*dt))) return true;
                }
            }
            bool carry = clearance <= .1+travel;
            bool linked = false;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var l = ref links[i];
                bool forward = l.Start == a.ReadOnlyVehicle && l.Ship == b.ReadOnlyVehicle;
                if (!forward && (l.Start != b.ReadOnlyVehicle || l.Ship != a.ReadOnlyVehicle))
                {
                    if (l.Start == a.ReadOnlyVehicle || l.Ship == a.ReadOnlyVehicle ||
                        l.Start == b.ReadOnlyVehicle || l.Ship == b.ReadOnlyVehicle) return true;
                    continue;
                }
                if (!l.Coasting) return true;
                linked = true;
                var x = ((forward ? l.Begin : l.Point) - double3.Unpack(pa.CenterOfMassAsmb)).Transform(ka.Body2Phys);
                var y = ((forward ? l.Point : l.Begin) - double3.Unpack(pb.CenterOfMassAsmb)).Transform(kb.Body2Phys);
                double spin = x.Length()*ka.AngularVelocityPhys.Length()+y.Length()*kb.AngularVelocityPhys.Length();
                double slack = l.Length-(offset+y-x).Length();
                if (!(slack >= -.04)) return true;
                carry |= l.Routed || slack < travel+dt*spin+.02;
            }
            if (!linked) return true;
            // KSA advances modules, consumes the timestep once, and propagates
            // the moving origin. Only the linked pair's relative motion can change.
            FreeStep(__instance,ref context,in subStep);
            if (carry)
            {
                Carry(ref a.Kinematic,ref b.Kinematic,in ka,in kb,pa.TotalMass,pb.TotalMass,dt);
                a.GetNewStates().RecomputePositionalEnvironmentValues(in a.Origin);
                b.GetNewStates().RecomputePositionalEnvironmentValues(in b.Origin);
                Interlocked.Increment(ref Carries);
            }
            Interlocked.Increment(ref Coasts);
            return false;
        }
    }
}
