using System;
using System.Reflection;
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

    /// <summary>The game breaks nothing off any more in a bubble of 30 vehicles; this leaves room for debris.</summary>
    private const int MaxInBubble = 24;

    /// <summary>Puts one of the spawn list's things at one of its places, or wherever the arguments say.</summary>
    /// <param name="keepClear">When something is in the way, move along the axis to the next free spot.</param>
    public static Vehicle Spawn(Vehicle drum, SpawnItem item, SpawnAnchor at, bool keepClear)
    {
        DrumDims dims = Mod.Dims!;
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        PhysicsBubble bubble = WorkerOf(drum).Bubble ?? throw new InvalidOperationException($"{drum.Id} is not in a physics bubble yet");
        if (bubble.NumVehicles >= MaxInBubble) throw new InvalidOperationException($"{MaxInBubble} vehicles are here already");

        // A vehicle on rails keeps no current physics state: bring it up to date first, as the game does before it splits one.
        if (drum.Situation == Situation.Freefall)
            drum.GetPhysicsStatesMutable().UpdateFromAnalytic(drum.Orbit, in drum.Orbit.StateVectors, drum.Body2Cce, drum.BodyRates,
                Situation.Maneuvering);
        PhysicsStates host = drum.GetPhysicsStatesMutable();

        double angle = at.AngleDeg * Math.PI / 180.0;
        AnchorPose anchor = DrumFrame.Anchor(at.X, at.Radius ?? dims.FloorRadiusM, angle);
        (Vec3 x, Vec3 y, Vec3 z) = DrumFrame.Stand(anchor, item.Up);
        doubleQuat body2Host = doubleQuat.Concatenate(Convert.FromAxes(x.ToDouble3(), y.ToDouble3(), z.ToDouble3()), info.Drum2Body);
        doubleQuat body2Phys = doubleQuat.Concatenate(body2Host, host.Kinematic.Body2Phys);
        doubleQuat body2Cce = doubleQuat.Concatenate(body2Host, drum.Body2Cce);
        double3 turning = at.Corotate ? host.Kinematic.AngularVelocityPhys : double3.Zero;
        double3 bodyRates = PhysicsStates.GetBodyRates(host.Origin.BubFrame, turning, body2Phys, drum.Parent);

        Vehicle created = item.Kind switch
        {
            SpawnKind.Kitten => CreateKitten(drum, body2Cce, bodyRates),
            SpawnKind.Part => CreateCraft(drum, item, SinglePart(item.Source!), body2Cce, bodyRates),
            _ => CreateCraft(drum, item, Designs.Load(item.Source!), body2Cce, bodyRates),
        };
        drum.Parent.Children.Add(created);
        created.AddToBubble(bubble);
        created.UpdatePerFrameData();
        if (item.Kind == SpawnKind.Kitten) created.UpdateAfterPartTreeModification();

        PhysicsStates state = created.GetPhysicsStatesMutable();
        double radius = at.Radius ?? dims.FloorRadiusM - BodyExtent.Along(in state.Props, (-item.Up).ToDouble3()) - FloorGapM;
        double along = keepClear ? FreeSpot(bubble, drum, info, created, at.X, radius, angle) : at.X;
        double3 fromHost = (info.CentreBody + DrumFrame.Anchor(along, radius, angle).Position.ToDouble3().Transform(info.Drum2Body))
            .Transform(host.Kinematic.Body2Phys);
        state.Kinematic.PositionPhys = host.Kinematic.PositionPhys + fromHost;
        state.Kinematic.VelocityPhys = host.Kinematic.VelocityPhys
            + (at.Corotate ? double3.Cross(host.Kinematic.AngularVelocityPhys, fromHost) : double3.Zero);
        state.Kinematic.Body2Phys = body2Phys;
        state.Kinematic.AngularVelocityPhys = turning;
        state.Props.SetOnRails(isOnRails: false);
        created.SetFlightPlan(new FlightPlan(state.ComputeOrbit(drum.OrbitColor), created.Hash));
        created.UpdatePerFrameData();
        return created;
    }

    /// <summary>The nearest place along the axis with nothing else's bounding sphere in it, or the wanted one if there is none.</summary>
    private static double FreeSpot(PhysicsBubble bubble, Vehicle drum, DrumInfo info, Vehicle created, double x, double radius, double angle)
    {
        const double stepM = 0.5, spareM = 0.3;
        DrumDims dims = Mod.Dims!;
        double low = dims.SpokeSlabMaxX + created.BoundingSphereRadiusBody, high = dims.LengthM / 2.0 - dims.LipThicknessM - created.BoundingSphereRadiusBody;
        for (int i = 0; i < 400; i++)
        {
            double at = x + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * stepM;
            if (i > 0 && (at < low || at > high)) continue;
            double3 place = info.CentreBody + DrumFrame.Anchor(at, radius, angle).Position.ToDouble3().Transform(info.Drum2Body);
            bool free = true;
            foreach (VehicleUpdateState other in ParkPatches.VehiclesOf(bubble))
            {
                Vehicle vehicle = other.ReadOnlyVehicle;
                if (vehicle == drum || vehicle == created) continue;
                ReadOnlyPhysicsStates b = vehicle.GetPhysicsStates(), d = drum.GetPhysicsStates();
                double3 there = (b.Kinematic.PositionPhys - d.Kinematic.PositionPhys).Transform(d.Kinematic.Body2Phys.Inverse());
                if ((there - place).Length() < (double)vehicle.BoundingSphereRadiusBody + created.BoundingSphereRadiusBody + spareM)
                {
                    free = false;
                    break;
                }
            }
            if (free) return at;
        }
        return x;
    }

    private static Part SinglePart(string partId)
    {
        var part = new Part(partId, ModLibrary.Get<PartTemplate>(partId));
        part.Tree = PartTree.CreateFromNewPartTree(part);
        return part;
    }

    private static Vehicle CreateCraft(Vehicle drum, SpawnItem item, Part root, doubleQuat body2Cce, double3 bodyRates)
        => Vehicle.CreateVehicle(drum.System, body2Cce, bodyRates, drum.Parent, DrumSpawner.UniqueId(drum.System, $"home2-{item.Id}"), root, drum.Orbit);

    /// <summary>As the game's door does it (<c>EVADoor.CreateKittenEva</c>): a free kitten of the roster with a full backpack.</summary>
    private static KittenEva CreateKitten(Vehicle drum, doubleQuat body2Cce, double3 bodyRates)
    {
        KittenRosterEntryData entry = FreeKitten(drum.System) ?? AddedKitten(drum.System) ?? throw new InvalidOperationException("no kitten is free");
        PartTemplate template = ModLibrary.Get<PartTemplate>("KittenBackPackPart");
        MethodInfo recreate = AccessTools.Method(typeof(PartTree), "RecreateResourceManagers")
                              ?? throw new MissingMethodException("PartTree.RecreateResourceManagers not found");
        var part = new Part(template.Id, template);
        PartTree tree = part.CreateOwnTree();
        tree.ReinitializeDerivedValues();
        recreate.Invoke(tree, null);
        if (tree.ReconfigureTanks()) recreate.Invoke(tree, null);
        tree.RefillConsumables();
        var kitten = new KittenEva(drum.System, entry.Character, body2Cce, bodyRates, drum.Parent, entry.Name, part, drum.Orbit);
        entry.StartMission(KittenRosterEntryData.EvaAssignmentId);
        return kitten;
    }

    private static KittenRosterEntryData? FreeKitten(CelestialSystem system)
    {
        foreach (KittenRosterEntryData entry in Universe.KittenRoster.Kittens)
            if (!entry.AssignedToVehicle && !entry.Kia && !entry.Retired && !entry.HasRadiationSickness(Universe.GetElapsedTime())
                && !string.IsNullOrEmpty(entry.Name) && !string.IsNullOrEmpty(entry.Character) && !system.All.TryGet(entry.Name, out Astronomical? _))
                return entry;
        return null;
    }

    private static KittenRosterEntryData? AddedKitten(CelestialSystem system)
    {
        Universe.KittenRoster.EnsureAvailableKitten();
        return FreeKitten(system);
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
