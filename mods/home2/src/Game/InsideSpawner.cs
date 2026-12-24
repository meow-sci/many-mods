using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>Creates vehicles inside a drum, moving with it or still. Main thread, at the simulation point.</summary>
internal static class InsideSpawner
{
    /// <summary>Clearance under a body put on the floor: small, since it falls through it at spin gravity.</summary>
    private const double FloorGapM = 0.05;

    private static readonly AccessTools.FieldRef<Vehicle, VehicleUpdateState> WorkerOf =
        AccessTools.FieldRefAccess<Vehicle, VehicleUpdateState>("_threadWorkerUpdateState");

    public static VehicleUpdateState Worker(Vehicle vehicle) => WorkerOf(vehicle);

    /// <param name="partId">The one part of the new vehicle.</param>
    /// <param name="radius">Distance of its centre from the axis, or null for standing on the floor.</param>
    /// <param name="corotate">Moving with the drum's material there; otherwise with its centre, not turning.</param>
    public static Vehicle SpawnPart(Vehicle drum, string partId, double x, double? radius, double angle, bool corotate, string idStem)
    {
        DrumDims dims = Mod.Dims!;
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        PhysicsBubble bubble = WorkerOf(drum).Bubble ?? throw new InvalidOperationException($"{drum.Id} is not in a physics bubble yet");
        PartTemplate template = ModLibrary.Get<PartTemplate>(partId);

        // A vehicle on rails keeps no current physics state: bring it up to date first, as the game does before it splits one.
        if (drum.Situation == Situation.Freefall)
            drum.GetPhysicsStatesMutable().UpdateFromAnalytic(drum.Orbit, in drum.Orbit.StateVectors, drum.Body2Cce, drum.BodyRates,
                Situation.Maneuvering);
        PhysicsStates host = drum.GetPhysicsStatesMutable();

        // +X, the way the stock parts stack, points at the axis: a craft stands on the floor.
        AnchorPose anchor = DrumFrame.Anchor(x, radius ?? dims.FloorRadiusM, angle);
        doubleQuat body2Drum = Convert.FromAxes(anchor.Up.ToDouble3(), anchor.Axial.ToDouble3(),
            Vec3.Cross(anchor.Up, anchor.Axial).ToDouble3());
        doubleQuat body2Host = doubleQuat.Concatenate(body2Drum, info.Drum2Body);
        doubleQuat body2Phys = doubleQuat.Concatenate(body2Host, host.Kinematic.Body2Phys);
        doubleQuat body2Cce = doubleQuat.Concatenate(body2Host, drum.Body2Cce);
        double3 turning = corotate ? host.Kinematic.AngularVelocityPhys : double3.Zero;
        double3 bodyRates = PhysicsStates.GetBodyRates(host.Origin.BubFrame, turning, body2Phys, drum.Parent);

        string id = DrumSpawner.UniqueId(drum.System, idStem);
        var root = new Part(id, template);
        root.Tree = PartTree.CreateFromNewPartTree(root);
        Vehicle created = Vehicle.CreateVehicle(drum.System, body2Cce, bodyRates, drum.Parent, id, root, drum.Orbit);
        drum.Parent.Children.Add(created);
        created.AddToBubble(bubble);

        PhysicsStates state = created.GetPhysicsStatesMutable();
        double standing = radius ?? dims.FloorRadiusM - BodyExtent.Along(in state.Props, new double3(-1, 0, 0)) - FloorGapM;
        double3 fromHost = (info.CentreBody + DrumFrame.Anchor(x, standing, angle).Position.ToDouble3().Transform(info.Drum2Body))
            .Transform(host.Kinematic.Body2Phys);
        state.Kinematic.PositionPhys = host.Kinematic.PositionPhys + fromHost;
        state.Kinematic.VelocityPhys = host.Kinematic.VelocityPhys
            + (corotate ? double3.Cross(host.Kinematic.AngularVelocityPhys, fromHost) : double3.Zero);
        state.Kinematic.Body2Phys = body2Phys;
        state.Kinematic.AngularVelocityPhys = turning;
        state.Props.SetOnRails(isOnRails: false);
        created.SetFlightPlan(new FlightPlan(state.ComputeOrbit(drum.OrbitColor), created.Hash));
        created.UpdatePerFrameData();
        return created;
    }
}

internal static class BodyExtent
{
    /// <summary>How far the vehicle's bounding box reaches from its centre of mass in a direction of its body frame.</summary>
    public static double Along(in VehicleProperties props, double3 direction)
    {
        double3 middle = double3.Unpack(props.MassToGeometryAsmb);
        return double3.Dot(middle, direction) + Math.Abs(direction.X) * props.BoundingBoxAsmb.HalfWidth
               + Math.Abs(direction.Y) * props.BoundingBoxAsmb.HalfHeight + Math.Abs(direction.Z) * props.BoundingBoxAsmb.HalfLength;
    }
}
