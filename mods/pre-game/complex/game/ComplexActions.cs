using System;
using System.Collections.Generic;
using System.Numerics;
using KSA;
using MeowSci.PreGame.Complex.Launch;
using MeowSci.PreGame.Complex.Platform;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Complex;

/// <summary>A point in site metres. A seated kitten travels with the vessel named in Aboard.</summary>
internal readonly record struct SiteKitten(string Name, string? Aboard, Vector3 Position, bool Controlled);

internal readonly record struct SiteRover(string Id, Vector3 Position, bool Controlled, bool IsCart);

/// <summary>Live HUD data and the actions run at the next input stage, between solver steps.</summary>
internal static class ComplexActions
{
    private static readonly List<SiteKitten> KittenMarkers = [];
    private static readonly List<SiteRover> RoverMarkers = [];
    private static string?[] _roverIds = [];

    /// <summary>Rebuilt on each call. No vehicle references survive a recovery, boarding or save load.</summary>
    internal static IReadOnlyList<SiteKitten> Kittens(LaunchComplexSystem system)
    {
        KittenMarkers.Clear();
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world) return KittenMarkers;

        foreach (var eva in world.All.OfType<KittenEva>())
            Add(eva, eva.Id, null);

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
            if (!KittenVisits.AtSite(vessel, site, out var p)) return;
            KittenMarkers.Add(new SiteKitten(name, aboard, new Vector3((float)p.X, (float)p.Y, (float)p.Z),
                ReferenceEquals(Program.ControlledVehicle, vessel)));
        }
    }

    /// <summary>Read the rover registry in one batch, including the site's golf carts.</summary>
    internal static IReadOnlyList<SiteRover> Rovers(LaunchComplexSystem system)
    {
        RoverMarkers.Clear();
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } world
            || system.Contracts.Find<IRoverService>() is not { } rovers) return RoverMarkers;

        int count;
        while ((count = rovers.CopyRoverIds(_roverIds)) > _roverIds.Length)
            _roverIds = new string?[Math.Max(count, Math.Max(16, _roverIds.Length * 2))];
        for (int i = 0; i < count; i++)
            if (_roverIds[i] is { } id && VehicleAtSite(world, site, id, out var p) is { } rover)
                RoverMarkers.Add(new SiteRover(id, p, ReferenceEquals(Program.ControlledVehicle, rover), Carts.CartFleet.IsCart(rover, system)));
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

    internal static bool TrySpawn(LaunchComplexSystem system, string placeId, out string message) =>
        Try(() => KittenVisits.Visit(system, placeId, spawnNew: true), out message);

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
                || system.Contracts.Find<IRoverService>()?.IsRover(id) != true
                || VehicleAtSite(world, site, id, out _) is not { } rover)
                throw new InvalidOperationException($"{id} is no longer a rover at the complex.");
            KittenVisits.Focus(rover);
            return $"Controlling {id}.";
        }, out message);

    internal static bool TryBuild(LaunchComplexSystem system, bool horizontal, out string message) =>
        Try(() => EditorVisit.Build(system, horizontal), out message);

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
