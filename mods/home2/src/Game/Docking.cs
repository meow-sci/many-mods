using System;
using System.Linq;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>There is no free port at the hub of an end.</summary>
internal sealed class HubTakenException(string message) : InvalidOperationException(message);

/// <summary>
/// Finds the drum's docking ports, puts a ship on one, and for tests brings ships to them and lets them go. Docking is the game's own: nothing in this mod helps it. Main thread, at the simulation point.
/// </summary>
internal static class Docking
{
    /// <summary>The sled that is locked in the middle of an end, or null.</summary>
    public static SledView? HubSled(Vehicle drum, DrumEnd end)
        => SledControl.Views(drum, end).FirstOrDefault(s => s.IsLocked && Mod.Dims!.Sleds.Nearest(s.Pose) is { Place.IsHub: true, AwayM: < 1.0 });

    /// <summary>
    /// Makes a ship that is docked to the sled in the middle of an end from the start, joined by the game's own docking, so that its port's menu lets it go.
    /// Makes nothing when a ship is there already or no sled is.
    /// </summary>
    /// <exception cref="HubTakenException">With the reason, for the window's warning.</exception>
    public static SledView DockAtHub(Vehicle drum, DrumEnd end, SpawnItem item)
    {
        SledView sled = HubSled(drum, end) ?? throw new HubTakenException($"End {end.Letter} hub: no sled stands there");
        DockingPort port = PortOf(sled.Part);
        if (port.Docked) throw new HubTakenException($"End {end.Letter} hub: Sled {sled.Name} has a ship already");
        Vehicle ship = InsideSpawner.Spawn(drum, item, new SpawnAnchor("hub", "Hub", end.Turn(new Vec3(-Mod.Dims!.SpokeOuterX - 40.0, 0, 0)).X, 0, 0, Corotate: true), keepClear: false);
        Approach(drum, ship, port, 0.0, 0.0);
        // The game averages the two motions: with the drum's own, the drum keeps its spin.
        KinematicStates host = drum.GetPhysicsStatesMutable().Kinematic;
        PhysicsStates state = ship.GetPhysicsStatesMutable();
        state.Kinematic.VelocityPhys = host.VelocityPhys + double3.Cross(host.AngularVelocityPhys, state.Kinematic.PositionPhys - host.PositionPhys);
        state.Kinematic.AngularVelocityPhys = host.AngularVelocityPhys;
        if (FreePort(ship).Dock(ship, drum, port, out PoseChange _) != drum || !port.Docked) throw new InvalidOperationException($"{ship.Id} does not dock to Sled {sled.Name}");
        DrumIndex.Refresh();
        return sled;
    }

    /// <summary>
    /// For tests: puts a ship on the axis with its free port facing the hub's, closing in on it. It does not turn with the drum.
    /// </summary>
    /// <param name="distanceM">Between the two port faces.</param>
    /// <param name="asideM">Off the axis, at <paramref name="asideDeg"/> of the drum: to fly in between two spokes.</param>
    public static void Approach(Vehicle drum, Vehicle ship, DockingPort hub, double distanceM, double speed, double asideM = 0.0, double asideDeg = 0.0)
    {
        if (ship == drum) throw new ArgumentException("the drum cannot dock with itself");
        DockingPort own = FreePort(ship);
        if (hub.Docked) throw new InvalidOperationException("the port is taken");
        PhysicsBubble bubble = InsideSpawner.Worker(drum).Bubble ?? throw new InvalidOperationException($"{drum.Id} is not in a physics bubble yet");
        if (InsideSpawner.Worker(ship).Bubble != bubble) throw new InvalidOperationException($"{ship.Id} is not at the drum: make it with home2.spawn");
        if (drum.Situation == Situation.Freefall)
            drum.GetPhysicsStatesMutable().UpdateFromAnalytic(drum.Orbit, in drum.Orbit.StateVectors, drum.Body2Cce, drum.BodyRates, Situation.Maneuvering);

        KinematicStates host = drum.GetPhysicsStatesMutable().Kinematic;
        // Face to face: the ship's port looks along its +X, as the hub's does, but the other way.
        doubleQuat turnRound = doubleQuat.CreateFromAxisAngle(double3.UnitZ, Math.PI);
        doubleQuat ship2Drum = doubleQuat.Concatenate(doubleQuat.Concatenate(own.Connector.Asmb2VehicleAsmb.Inverse(), turnRound),
            hub.Connector.Asmb2VehicleAsmb);
        double3 facing = double3.UnitX.Transform(hub.Connector.Asmb2VehicleAsmb).Transform(host.Body2Phys);
        double3 hubFace = (hub.Connector.PositionVehicleAsmb - drum.CenterOfMassAsmb).Transform(host.Body2Phys);
        double angle = asideDeg * Math.PI / 180.0;
        double3 aside = DrumIndex.TryGet(drum, out DrumInfo info)
            ? (asideM * new double3(0, Math.Cos(angle), Math.Sin(angle))).Transform(info.Drum2Body).Transform(host.Body2Phys) : double3.Zero;
        doubleQuat body2Phys = doubleQuat.Concatenate(ship2Drum, host.Body2Phys);
        double3 ownFace = (own.Connector.PositionVehicleAsmb - ship.CenterOfMassAsmb).Transform(body2Phys);

        ship.Teleport(null, doubleQuat.Concatenate(ship2Drum, drum.Body2Cce),
            PhysicsStates.GetBodyRates(drum.GetPhysicsStates().Origin.BubFrame, double3.Zero, body2Phys, drum.Parent));
        PhysicsStates state = ship.GetPhysicsStatesMutable();
        // The teleport gave it an origin of its own; the bubble's others share one.
        if (!state.TryUpdateKinematicOrigin(in bubble.Origin, ship.Id, out _, out _)) throw new InvalidOperationException($"{ship.Id} cannot be brought to the drum's origin");
        state.Kinematic.PositionPhys = host.PositionPhys + hubFace + aside + facing * distanceM - ownFace;
        state.Kinematic.VelocityPhys = host.VelocityPhys - facing * speed;
        state.Kinematic.Body2Phys = body2Phys;
        state.Kinematic.AngularVelocityPhys = double3.Zero;
        state.Props.SetOnRails(isOnRails: false);
        ship.SetFlightPlan(new FlightPlan(state.ComputeOrbit(ship.OrbitColor), ship.Hash));
        ship.UpdatePerFrameData();
    }

    /// <summary>Lets the ship at a port go, as the game's own Undock entry does.</summary>
    public static void Undock(DockingPort port)
    {
        if (!port.Docked) throw new InvalidOperationException("nothing is docked to the port");
        Vehicle craft = port.Parent.FullPart.Tree?.OwningVehicle ?? throw new InvalidOperationException("the port is on no craft");
        InputEvents.VehicleDockingInputBuffer.Add(new InputEvents.VehicleDockingInputData { Vehicle = craft, DockingPort = port, Undock = true });
    }

    /// <summary>The port on top of a sled.</summary>
    public static DockingPort PortOf(Part sled)
    {
        foreach (Part.Connector connector in sled.Connectors)
            if (connector.Connection?.OtherPart(sled) is { } part && part.Modules.Get<DockingPort>() is { Length: > 0 } ports) return ports[0];
        throw new InvalidOperationException("the sled has no port");
    }

    private static DockingPort FreePort(Vehicle ship)
    {
        foreach (DockingPort port in ship.Parts.Modules.Get<DockingPort>())
            if (!port.Docked) return port;
        throw new ArgumentException($"{ship.Id} has no free docking port");
    }
}
