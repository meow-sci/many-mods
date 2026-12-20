using System;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;

/// <summary>
/// One visiting kitten at the places of scene.json (docs/complex/integration.md, "Kittens"): the window's Visit list and
/// the harness's <c>complex.visit</c>. The visitor is a kitten of the roster, out on EVA at the site: the controlled
/// kitten when it is at the site, else the one this put there, else any EVA kitten at the site. Only when there is none
/// is one made, from a free kitten of the roster (not aboard, not out elsewhere, not lost or retired), the way the
/// game's EVA door makes one (a backpack part tree, the roster entry starting an EVA mission). A visit moves that kitten:
/// it is never made twice, and a kitten flying elsewhere is never taken or copied. It stands upright on the place's
/// floor facing the place's yaw, controlled, the camera following it. Main thread, between frames.
/// </summary>
internal static class KittenVisits
{
    /// <summary>EVA kittens within this distance of the site's origin count as at the site (metres).</summary>
    public const double SiteReach = 3000;

    /// <summary>How high the kitten's centre of mass is put over the floor: standing height plus a little to settle (metres).</summary>
    public const double DropHeight = 0.75;

    /// <summary>The visitor's name, once one was made or moved here; null before.</summary>
    public static string? Visitor { get; private set; }

    /// <summary>What the last visit did, for the window.</summary>
    public static string? LastResult { get; private set; }

    internal const string NoFreeKitten = "No free kitten. The roster is empty or all kittens are assigned, retired, sick or lost.";

    /// <summary>Visit moves the visitor. Spawn always sends a free roster kitten, leaving every other kitten in place.</summary>
    public static string Visit(LaunchComplexSystem system, string placeId, ScenePlace? at = null, bool spawnNew = false,
        string? actor = null, bool teleport = false)
    {
        try
        {
            LastResult = VisitCore(system, placeId, at, spawnNew, actor, teleport);
            return LastResult;
        }
        catch (Exception ex)
        {
            LastResult = ex.Message;
            throw;
        }
    }

    private static string VisitCore(LaunchComplexSystem system, string placeId, ScenePlace? at, bool spawnNew, string? actor, bool teleport)
    {
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        if (Program.IsEditorOpen) throw new InvalidOperationException("Leave the vehicle editor first.");
        ScenePlace? place = at;
        if (place == null && system.Scene != null)
            foreach (var p in system.Scene.Places)
                if (p.Id == placeId) place = p;
        if (place == null) throw new ArgumentException($"No place \"{placeId}\" at the launch complex.");
        var universe = Universe.CurrentSystem ?? throw new InvalidOperationException("No world is loaded.");

        KittenEva? kitten = spawnNew ? null : FindVisitor(universe, site);
        if (teleport && (Program.ControlledVehicle is not KittenEva controlled || controlled.Id != actor
            || !CanTeleport(controlled, site)))
            throw new InvalidOperationException("Control the selected EVA kitten on the complex's body to teleport.");
        if (teleport) kitten = (KittenEva)Program.ControlledVehicle!;
        bool made = kitten == null;
        if (kitten == null)
        {
            var entry = FreeKitten(universe, actor) ?? throw new InvalidOperationException(actor == null
                ? NoFreeKitten : $"{actor} is no longer free to spawn.");
            if (spawnNew)
            {
                // A repeated click must not put two upright EVA bodies through one another.
                var centre = new double3(place.Position.X, place.Position.Y, place.Position.Z + DropHeight);
                foreach (var other in universe.All.OfType<KittenEva>())
                    if (AtSite(other, site, out var p) && (p - centre).Length() < 0.8)
                        throw new InvalidOperationException($"{other.Id} is at the spawn point. Move them clear or choose another place.");
            }
            kitten = Create(universe, site, entry, place);
        }
        else
        {
            if (teleport)
            {
                var centre = new double3(place.Position.X, place.Position.Y, place.Position.Z + DropHeight);
                foreach (var other in universe.All.OfType<KittenEva>())
                    if (!ReferenceEquals(other, kitten) && AtSite(other, site, out var p) && (p - centre).Length() < 0.8)
                        throw new InvalidOperationException($"{other.Id} is at the destination. Choose another place.");
            }
            Place(kitten, site, place);
        }
        Visitor = kitten.Id ?? Visitor;
        _safeFor = kitten;
        _safe = place;
        _safeAt = System.Diagnostics.Stopwatch.GetTimestamp();
        Focus(kitten);
        return $"{kitten.Id} {(made ? "comes out to" : "goes to")} {place.Title}.";
    }

    /// <summary>Switch the main view to a kitten or the craft carrying it, even when a second viewport is hovered.</summary>
    internal static void Focus(Vehicle vessel)
    {
        SiteCamera.Release();
        var main = Program.MainViewport;
        // Leaving the map restores its old vessel. Switch mode first, then give control to the selected vessel.
        main.SetCameraMode(CameraMode.Orbit);
        main.MapCamera.SetFollow(vessel, tidalLocking: false, changeControl: false, alert: false);
        main.BaseCamera.SetFollow(vessel, tidalLocking: false, changeControl: true, alert: false);
    }

    internal static bool AtSite(Vehicle vehicle, SiteFrame site, out double3 position)
    {
        position = default;
        if (vehicle.IsDisposed || !ReferenceEquals(vehicle.Parent, site.Body)) return false;
        position = SiteProbe.Position(vehicle, site);
        return position.Length() < SiteReach;
    }

    internal static bool CanTeleport(KittenEva kitten, SiteFrame site) =>
        !kitten.IsDisposed && ReferenceEquals(kitten.System, Universe.CurrentSystem) && ReferenceEquals(kitten.Parent, site.Body);

    internal static string? PreviewVisitor(LaunchComplexSystem system)
    {
        if (!system.TryGetSite(out SiteFrame site) || Universe.CurrentSystem is not { } universe) return null;
        return FindVisitor(universe, site)?.Id ?? FreeKitten(universe)?.Name;
    }

    /// <summary>The kitten to move: the controlled one at the site, the last visitor, any EVA kitten at the site; else null.</summary>
    private static KittenEva? FindVisitor(CelestialSystem universe, SiteFrame site)
    {
        if (Program.ControlledVehicle is KittenEva controlled && AtSite(controlled, site, out _)) return controlled;
        KittenEva? any = null;
        foreach (var item in universe.All.AsSpan())
        {
            if (item is not KittenEva kitten || !AtSite(kitten, site, out _)) continue;
            if (kitten.Id == Visitor) return kitten;
            any ??= kitten;
        }
        return any;
    }

    /// <summary>A kitten of the roster that is nowhere: not aboard, no EVA body anywhere, alive, not retired, not sick.</summary>
    internal static KittenRosterEntryData? FreeKitten(CelestialSystem universe, string? name = null)
    {
        if (Universe.KittenRoster?.Kittens is not { } roster) return null;
        foreach (var entry in roster)
        {
            if ((name == null || name == entry.Name) && IsFreeKitten(universe, entry)) return entry;
        }
        return null;
    }

    internal static bool IsFreeKitten(CelestialSystem universe, KittenRosterEntryData entry) =>
        !entry.AssignedToVehicle && !entry.Kia && !entry.Retired && !entry.HasRadiationSickness(Universe.GetElapsedTime())
        && !string.IsNullOrEmpty(entry.Name) && !string.IsNullOrEmpty(entry.Character) && !universe.All.TryGet(entry.Name, out _);

    /// <summary>The kitten's state at a place: centre of mass <see cref="DropHeight"/> over the floor, standing still on the ground.</summary>
    private static void State(SiteFrame site, ScenePlace place, out Orbit orbit, out doubleQuat body2Cce)
    {
        var body = site.Body;
        double3 up = site.UpCcf;
        double3 positionCcf = site.ToCcf(new double3(place.Position.X, place.Position.Y, place.Position.Z + DropHeight));
        // A kitten's body frame: +X the way it faces, -Z up (KittenLocomotion's upright test).
        double3 facing = site.DirectionToCcf(new double3(Math.Cos(place.Yaw), Math.Sin(place.Yaw), 0));
        double3 down = -up;
        double3 side = double3.Cross(down, facing);
        var rows = new double4x4(facing.X, facing.Y, facing.Z, 0, side.X, side.Y, side.Z, 0, down.X, down.Y, down.Z, 0, 0, 0, 0, 1);
        doubleQuat body2Ccf = doubleQuat.CreateFromRotationMatrix(rows);
        body2Cce = body2Ccf.Concatenate(body.GetCcf2Cce());
        var time = Universe.GetNextSimStep().NextTime;
        VehicleReferenceFrameEx.CcfStatesToCci(body, time, positionCcf, double3.Zero, out double3 positionCci, out double3 velocityCci);
        orbit = Orbit.CreateFromStateCci(body, time, positionCci, velocityCci, FlightPlan.FirstPatchColor);
    }

    private static KittenEva? _safeFor;
    private static ScenePlace? _safe;
    private static long _safeAt;

    /// <summary>Times a kitten that fell through the ground was put back (for the harness).</summary>
    public static int Caught { get; private set; }

    /// <summary>
    /// Each frame: a controlled kitten at the site that is <see cref="FallDepth"/> under the paths fell through the ground (the
    /// game had no ground ready under it: right after a visit at a low frame rate, or after fast time). It is put back on the
    /// last place it stood still at, or where the visit put it, until the ground holds. Nothing on the site is that deep.
    /// </summary>
    public static void CatchFall(SiteFrame site)
    {
        if (Program.ControlledVehicle is not KittenEva kitten || kitten.IsDisposed || !ReferenceEquals(kitten.Parent, site.Body)) return;
        double3 p = site.FromCcf(kitten.GetPositionCci().Transform(site.Body.GetCci2Ccf()));
        if (p.X * p.X + p.Y * p.Y > FallReach * FallReach) return;
        if (p.Z < -FallDepth)
        {
            if (!ReferenceEquals(kitten, _safeFor) || _safe is not { } safe) return;
            Place(kitten, site, safe);
            Caught++;
            return;
        }
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (now - _safeAt < System.Diagnostics.Stopwatch.Frequency / 2) return;
        double moved = ReferenceEquals(kitten, _safeFor) ? Math.Abs(p.Z - _lastZ) : double.MaxValue;
        _safeAt = now;
        _lastZ = p.Z;
        if (!ReferenceEquals(kitten, _safeFor))
        {
            _safeFor = kitten;
            _safe = null;
        }
        else if (moved < 0.1 && p.Z > 0.2)   // level for half a second: something carries it
            _safe = new ScenePlace("stood", "where it stood", new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)(p.Z - 0.4)), _safe?.Yaw ?? 0);
    }

    private const double FallDepth = 15, FallReach = 1500;
    private static double _lastZ = double.MaxValue;

    internal static void Place(KittenEva kitten, SiteFrame site, ScenePlace place)
    {
        State(site, place, out var orbit, out var body2Cce);
        kitten.Teleport(orbit, body2Cce, double3.Zero);
    }

    private static System.Reflection.MethodInfo? RecreateResourceManagers;

    /// <summary>As the game's EVA door makes a kitten (EVADoor.CreateKittenEva and GetBackPackPart), at a place instead of a door.</summary>
    private static KittenEva Create(CelestialSystem universe, SiteFrame site, KittenRosterEntryData entry, ScenePlace place)
    {
        PartTemplate template;
        try { template = ModLibrary.Get<PartTemplate>("KittenBackPackPart"); }
        catch (Exception) { throw new InvalidOperationException("The game's kitten backpack part is missing."); }
        if (template.LoadFailed) throw new InvalidOperationException("The game's kitten backpack part did not load.");
        var recreate = RecreateResourceManagers ??= HarmonyLib.AccessTools.Method(typeof(PartTree), "RecreateResourceManagers")
            ?? throw new InvalidOperationException("PartTree.RecreateResourceManagers is gone from this game version.");
        var part = new Part(template.Id, template);
        var tree = part.CreateOwnTree();
        tree.ReinitializeDerivedValues();
        recreate.Invoke(tree, null);
        if (tree.ReconfigureTanks()) recreate.Invoke(tree, null);
        tree.RefillConsumables();

        State(site, place, out var orbit, out var body2Cce);
        var kitten = new KittenEva(universe, entry.Character, body2Cce, double3.Zero, site.Body, entry.Name, part, orbit);
        entry.StartMission(KittenRosterEntryData.EvaAssignmentId);
        kitten.Teleport(orbit, body2Cce, double3.Zero);
        site.Body.Children.Add(kitten);
        kitten.UpdatePerFrameData();
        kitten.UpdateAfterPartTreeModification();
        return kitten;
    }
}
