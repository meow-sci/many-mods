using System;
using System.Collections.Generic;
using System.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>A point in site metres. A seated kitten travels with the vessel named in Aboard.</summary>
internal readonly record struct SiteKitten(string Name, string? Aboard, Vector3 Position, bool Controlled);

internal readonly record struct SiteRover(string Id, Vector3 Position, bool Controlled, bool IsCart);

internal readonly record struct SiteSpacecraft(string Id, Vector3 Position, bool Controlled);

internal readonly record struct CartDetails(int Occupied, int Seats, double Charge, ParkingBay? Bay, bool Parked, bool ChargesAtOwnBay);

/// <summary>Live HUD data and the actions run at the next input stage, between solver steps.</summary>
internal static class ComplexActions
{
    private static readonly List<SiteKitten> KittenMarkers = [];
    private static readonly List<SiteRover> RoverMarkers = [];
    private static readonly List<SiteSpacecraft> SpacecraftMarkers = [];
    private static readonly List<string> SpawnNames = [];
    private static string?[] _roverIds = [];
    private static KittenRosterData? _deckRoster;
    private static CelestialSystem? _deckWorld;
    private static PlatformRun? _deckRun;
    private static Vehicle? _deckOccupant;
    private static double _deckDistance;
    private static long _deckChecked;

    /// <summary>Rebuilt on each call. No vehicle references survive a recovery, boarding or save load.</summary>
    internal static IReadOnlyList<SiteKitten> Kittens(LaunchComplexSystem system)
    {
        KittenMarkers.Clear();
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world) return KittenMarkers;

        foreach (var item in world.All.AsSpan())
            if (item is KittenEva eva) Add(eva, eva.Id, null);

        // Only show seated crew once the vessel and its assigned seat exist in the world.
        if (Universe.KittenRoster?.Kittens is { } roster)
            foreach (var entry in roster)
            {
                if (entry.Kia || !entry.AssignedToVehicle || entry.AssignedVehicleId == KittenRosterEntryData.EvaAssignmentId) continue;
                if (!world.All.TryGet(entry.AssignedVehicleId, out Vehicle? craft)
                    || craft is not { IsDisposed: false, Parts.IsDisposed: false } || craft is KittenEva) continue;
                if (Vehicle.FindCrewSeat(craft.Parts, entry.NameHash) != null) Add(craft, entry.Name, craft.Id);
            }
        return KittenMarkers;

        void Add(Vehicle vessel, string name, string? aboard)
        {
            if (vessel.IsDebris || !KittenVisits.AtSite(vessel, site, out var p)) return;
            KittenMarkers.Add(new SiteKitten(name, aboard, new Vector3((float)p.X, (float)p.Y, (float)p.Z),
                ReferenceEquals(Program.ControlledVehicle, vessel)));
        }
    }

    internal static IReadOnlyList<SiteSpacecraft> Spacecraft(LaunchComplexSystem system)
    {
        SpacecraftMarkers.Clear();
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world || system.Layout is not { } layout)
            return SpacecraftMarkers;
        var rovers = system.OutOfOptions.Rovers;
        foreach (var item in world.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false, Parts.IsDisposed: false } craft || craft is KittenEva
                || craft.IsDebris || rovers.IsRover(craft.Id) || Carts.CartFleet.IsCart(craft, system)
                || !KittenVisits.AtSite(craft, site, out var p)
                || !HudNavigation.SpacecraftAtComplex(layout, p.X, p.Y, p.Z)) continue;
            SpacecraftMarkers.Add(new SiteSpacecraft(craft.Id, new Vector3((float)p.X, (float)p.Y, (float)p.Z),
                ReferenceEquals(Program.ControlledVehicle, craft)));
        }
        return SpacecraftMarkers;
    }

    internal static CartDetails? CartInfo(LaunchComplexSystem system, string id)
    {
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world
            || VehicleAtSite(world, site, id, out var position) is not { Parts.IsDisposed: false } cart
            || !Carts.CartFleet.IsCart(cart, system)) return null;
        int occupied = 0, seats = 0;
        foreach (IVASeat seat in cart.Parts.Modules.Get<IVASeat>())
        {
            seats++;
            if (seat.AssignedKittenHash != KeyHash.Zero) occupied++;
        }
        ParkingBay? bay = null;
        if (system.Bays is { } bays)
        {
            int nearest = bays.Nearest(position.X, position.Y, out double distance);
            if (nearest >= 0 && distance <= Carts.CartFleet.BayReach) bay = bays.All[nearest];
        }
        bool parked = SiteProbe.GroundVelocity(cart, site).Length() <= 0.3;
        double charge = Carts.CartFleet.ChargeOf(cart);
        bool chargesAtOwnBay = Carts.CartFleet.Problem == null && double.IsFinite(charge) && parked && occupied == 0 && !ReferenceEquals(Program.ControlledVehicle, cart)
            && bay is { } nearby && OwnBay(system, cart.Id, nearby);
        return new CartDetails(occupied, seats, charge, bay, parked, chargesAtOwnBay);
    }

    private static bool OwnBay(LaunchComplexSystem system, string vehicleId, ParkingBay bay)
    {
        if (system.Scene?.Carts is not { } carts) return false;
        ReadOnlySpan<char> id = Carts.CartFleet.CartIdSpan(vehicleId);
        foreach (var cart in carts)
        {
            if (!id.SequenceEqual(cart.Id) || cart.Position != null || cart.Bay is not { } assigned) continue;
            ReadOnlySpan<char> name = assigned.AsSpan();
            if (name.Length <= bay.Row.Length || !name.StartsWith(bay.Row, StringComparison.Ordinal) || name[bay.Row.Length] != '-') return false;
            Span<char> index = stackalloc char[11];
            return bay.Index.TryFormat(index, out int written) && name[(bay.Row.Length + 1)..].SequenceEqual(index[..written]);
        }
        return false;
    }

    internal static Vehicle? PlatformOccupant(LaunchComplexSystem system)
    {
        if (!system.TryGetSite(out SiteFrame site) || system.Run is not { } run || system.Layout is not { } layout
            || system.Moving is not { } moving) return null;
        return run.State == RunState.Rolling && PlatformCarrier.Craft is { } carried ? carried
            : PlatformCarrier.FindCraft(site, layout, moving, run.Distance);
    }

    /// <summary>Short-lived draw cache only; control commands always resolve the live deck again.</summary>
    internal static Vehicle? DisplayPlatformOccupant(LaunchComplexSystem system)
    {
        if (system.Run is not { } run || Universe.CurrentSystem is not { } world) return null;
        if (run.State == RunState.Rolling)
        {
            _deckRun = null; // refresh immediately when the deck stops
            return PlatformCarrier.Craft;
        }
        long now = Environment.TickCount64;
        if (!ReferenceEquals(_deckRoster, Universe.KittenRoster) || !ReferenceEquals(_deckWorld, world)
            || !ReferenceEquals(_deckRun, run) || _deckDistance != run.Distance || _deckOccupant is { IsDisposed: true }
            || now - _deckChecked >= 100)
        {
            _deckRoster = Universe.KittenRoster;
            _deckWorld = world;
            _deckRun = run;
            _deckDistance = run.Distance;
            _deckChecked = now;
            _deckOccupant = PlatformOccupant(system);
        }
        return _deckOccupant;
    }

    internal static bool PlatformInShed(LaunchComplexSystem system)
    {
        if (system.Run is not { } run || system.Rail is not { } rail || system.Layout is not { } layout) return false;
        var p = rail.Platform(run.Distance).Position;
        return HudNavigation.PlatformOverlapsShed(layout, p.X, p.Y);
    }

    /// <summary>Read the rover registry in one batch, including the site's golf carts.</summary>
    internal static IReadOnlyList<SiteRover> Rovers(LaunchComplexSystem system)
    {
        RoverMarkers.Clear();
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world) return RoverMarkers;
        var rovers = system.OutOfOptions.Rovers;

        int count;
        while ((count = rovers.CopyRoverIds(_roverIds)) > _roverIds.Length)
            _roverIds = new string?[Math.Max(count, Math.Max(16, _roverIds.Length * 2))];
        for (int i = 0; i < count; i++)
            if (_roverIds[i] is { } id && VehicleAtSite(world, site, id, out var p) is { IsDebris: false } rover)
            {
                bool cart = Carts.CartFleet.IsCart(rover, system)
                    || rover.Parts.Root?.Template.Id is "PreGame_Cart_Body" or "PreGame_Cart_BodyBlue" or "PreGame_Cart_BodyPink";
                RoverMarkers.Add(new SiteRover(id, p, ReferenceEquals(Program.ControlledVehicle, rover), cart));
            }
        return RoverMarkers;
    }

    private static Vehicle? VehicleAtSite(CelestialSystem world, SiteFrame site, string id, out Vector3 position)
    {
        position = default;
        if (!world.All.TryGet(id, out Vehicle? vehicle) || vehicle == null || vehicle.Id != id
            || !KittenVisits.AtSite(vehicle, site, out var p)) return null;
        position = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
        return vehicle;
    }

    internal static string? SpawnObstacle(LaunchComplexSystem system)
    {
        if (!system.TryGetSite(out _) || Universe.CurrentSystem is not { } world) return system.SiteObstacle;
        if (system.Scene is not { Places.Count: > 0 }) return system.SceneProblem ?? "No spawn locations.";
        if (Program.IsEditorOpen) return "Leave the vehicle editor first.";
        return KittenVisits.FreeKitten(world) == null ? KittenVisits.NoFreeKitten : null;
    }

    internal static IReadOnlyList<string> EligibleKittens()
    {
        SpawnNames.Clear();
        if (Universe.CurrentSystem is { } world && Universe.KittenRoster?.Kittens is { } roster)
            foreach (var entry in roster)
                if (KittenVisits.IsFreeKitten(world, entry)) SpawnNames.Add(entry.Name);
        return SpawnNames;
    }

    internal static string? TeleportObstacle(LaunchComplexSystem system)
    {
        if (!system.TryGetSite(out SiteFrame site)) return system.SiteObstacle;
        if (system.Scene is not { Places.Count: > 0 }) return system.SceneProblem ?? "No destinations.";
        if (Program.IsEditorOpen) return "Leave the vehicle editor first.";
        return Program.ControlledVehicle is KittenEva eva && KittenVisits.CanTeleport(eva, site) ? null
            : "Control a free EVA kitten on the complex’s body first.";
    }

    internal static bool TrySpawn(LaunchComplexSystem system, string placeId, string actor, out string message) =>
        Try(() => KittenVisits.Visit(system, placeId, spawnNew: true, actor: actor), out message);

    internal static bool TryTeleport(LaunchComplexSystem system, string placeId, string actor, out string message) =>
        Try(() => KittenVisits.Visit(system, placeId, actor: actor, teleport: true), out message);

    internal static Vehicle? ResolveMarker(LaunchComplexSystem system, string id, bool kitten)
    {
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world) return null;
        if (!kitten) return VehicleAtSite(world, site, id, out _);
        foreach (var marker in Kittens(system))
            if (marker.Name == id) return VehicleAtSite(world, site, marker.Aboard ?? id, out _);
        return null;
    }

    internal static bool TrySwitchSpacecraft(LaunchComplexSystem system, string id, out string message) =>
        Try(() =>
        {
            foreach (var craft in Spacecraft(system))
                if (craft.Id == id && Universe.CurrentSystem is { } world && world.All.TryGet(id, out Vehicle? vessel)
                    && vessel is { IsDisposed: false })
                {
                    KittenVisits.Focus(vessel);
                    return $"Controlling {id}.";
                }
            throw new InvalidOperationException($"{id} is no longer at the complex.");
        }, out message);

    internal static bool TryControlPlatform(LaunchComplexSystem system, string id, out string message) =>
        Try(() =>
        {
            if (PlatformOccupant(system) is not { } craft || craft.Id != id)
                throw new InvalidOperationException($"{id} is no longer on the platform.");
            KittenVisits.Focus(craft);
            return $"Controlling {id}.";
        }, out message);

    internal static bool TrySwitch(LaunchComplexSystem system, string name, out string message) =>
        Try(() =>
        {
            // Re-read membership and seats at click time. The kitten may have boarded or left since the HUD drew it.
            foreach (var kitten in Kittens(system))
            {
                if (kitten.Name != name || Universe.CurrentSystem is not { } world
                    || !world.All.TryGet(kitten.Aboard ?? name, out Vehicle? vessel) || vessel is not { IsDisposed: false }) continue;
                KittenVisits.Focus(vessel);
                return kitten.Aboard == null ? $"Controlling {name}." : $"Controlling {vessel.Id} with {name}.";
            }
            throw new InvalidOperationException($"{name} is no longer at the complex.");
        }, out message);

    internal static bool TrySwitchRover(LaunchComplexSystem system, string id, out string message) =>
        Try(() =>
        {
            if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world
                || !system.OutOfOptions.Rovers.IsRover(id)
                || VehicleAtSite(world, site, id, out _) is not { } rover)
                throw new InvalidOperationException($"{id} is no longer a rover at the complex.");
            KittenVisits.Focus(rover);
            return $"Controlling {id}.";
        }, out message);

    internal static bool TryRoll(LaunchComplexSystem system, bool toPad, out string message)
    {
        if (system.Service == null)
        {
            message = system.Problem ?? "The launch complex is unavailable.";
            return false;
        }
        var destination = toPad ? PlatformPlace.LaunchPad : PlatformPlace.AssemblyBuilding;
        bool rolling = system.Service.TryRoll(destination, out string? obstacle);
        message = rolling ? PlatformCarrier.Message ?? "Rolling." : obstacle ?? "The platform cannot move.";
        return rolling;
    }

    private static bool Try(Func<string> action, out string message)
    {
        try
        {
            if (Program.IsEditorOpen) throw new InvalidOperationException("Leave the vehicle editor first.");
            message = action();
            return true;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }
}
