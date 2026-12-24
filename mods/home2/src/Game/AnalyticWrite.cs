using Brutal.Numerics;
using KSA;

namespace MeowSci.Home2.Game;

/// <summary>Writes a parked body's state, kinematic and analytic, from the drum's. Bubble thread only.</summary>
internal static class AnalyticWrite
{
    /// <summary>
    /// Puts a parked body where the drum has carried it. Both must be at the same origin already. As the game's
    /// <c>PhysicsBubble.ApplyLadderParkedMotion</c>, but for the last step.
    /// </summary>
    /// <param name="searchEvents">See <see cref="ForceFromKinematic"/>.</param>
    public static void FollowDrum(ParkEntry entry, VehicleUpdateState drum, bool searchEvents = false)
    {
        PhysicsStates states = entry.Body.GetNewStates();
        ref KinematicStates host = ref drum.Kinematic;
        LadderPark.ApplyOffset(entry.Offset, entry.Body2Drum, host.PositionPhys, host.Body2Phys, host.VelocityPhys,
            host.AngularVelocityPhys, out double3 position, out doubleQuat body2Phys, out double3 velocity, out double3 angularVelocity);
        states.Kinematic.PositionPhys = position;
        states.Kinematic.Body2Phys = body2Phys;
        states.Kinematic.VelocityPhys = velocity;
        states.Kinematic.AngularVelocityPhys = angularVelocity;
        states.Props.Situation = drum.GetReadOnlyProps().Situation;
        states.RecomputePositionalEnvironmentValues(in states.Origin);
        states.CheckSoiTransitions();
        ForceFromKinematic(entry.Body, searchEvents);
    }

    /// <summary>
    /// Whether the body's flight plan ends before a time. The game ends the plan of any closed orbit after one revolution,
    /// to look for encounters again, and never steps past the end. A parked body goes where the drum goes, and the drum's
    /// own plan is looked at.
    /// </summary>
    public static bool ExpiresBefore(VehicleUpdateState body, UniverseTime time)
        => body.CurrentFlightPlan.ExpiryGameTime < time || body.CurrentPatch.EndTime < time;

    /// <summary>The same orbit with a plan that does not end.</summary>
    public static void HoldPlan(VehicleUpdateState body)
        => body.SetCurrentOrbit(body.CurrentOrbit, body.ReadOnlyVehicle.Hash, computeFirstPatchTransition: false);

    /// <summary>
    /// The body of <c>PhysicsBubble.PopulateAnalyticStatesFromKinematicStates</c> without its guard, which skips a body
    /// whose orbit is already at this time: a parked body has just been moved along its own orbit, and that must go.
    /// </summary>
    /// <param name="searchEvents">Look for the next impact or encounter on the new orbit, as for any loose body. Not for a
    /// parked one: it does not follow its orbit, and the plan would end after a revolution.</param>
    public static void ForceFromKinematic(VehicleUpdateState body, bool searchEvents)
    {
        ReadOnlyPhysicsStates states = body.GetReadOnlyStates();
        IParentBody parent = states.Environment.ClosestParent;
        states.GetStatesCci(out double3 position, out double3 velocity, out doubleQuat body2Cci);
        if (states.Origin.Parent != parent)
        {
            Orbit.CciToCci(states.Time, states.Origin.Parent, position, velocity, parent, out position, out velocity,
                out doubleQuat toParentCci);
            body2Cci = body2Cci.Concatenate(toParentCci);
        }
        body.SetCurrentOrbit(Orbit.CreateFromStateCci(parent, states.Time, position, velocity, body.ReadOnlyVehicle.OrbitColor),
            body.ReadOnlyVehicle.Hash, searchEvents);
        body.UpdateData.NewBody2Cce = doubleQuat.Concatenate(body2Cci, parent.GetCci2Cce());
        body.UpdateData.NewBodyRates = states.GetBodyRates();
    }
}
