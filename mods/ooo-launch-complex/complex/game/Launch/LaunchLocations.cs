using System;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;

/// <summary>Placement and final launch checks for the complex's native launch locations. Main thread.</summary>
internal static class LaunchLocations
{
    private static FieldInfo? _editorLocation, _menuLocation, _editorBody, _menuBody, _menuTree;
    private static MethodInfo? _finalizeExit, _launchVehicle, _releaseCrew;
    private static LaunchRequest? _pending;
    private static bool _executing, _menuLaunching;
    private static MenuSpawn? _menuSpawn;
    [ThreadStatic] private static int _teleportDepth;

    private sealed record LaunchRequest(object Owner, PartTree Tree, string Key, CelestialSystem World, KittenRosterData Roster,
        Action Launch, Vehicle? Approved = null);

    private sealed record MenuSpawn(Orbit Marker, CelestialSystem World, KittenRosterData Roster, string Key,
        SpawnBounds Bounds, byte4 Color, bool Cancelled = false);

    private readonly record struct SpawnBounds(double3 Min, double3 Max, double3 Center)
    {
        public static SpawnBounds For(PartTree tree)
        {
            var mass = tree.ComputeInertMassPropertiesAsmb() + tree.ComputePropellantMassPropertiesAsmb();
            var (min, max) = tree.ComputeSpawnBoundingBoxAsmb();
            return new(min, max, double3.Unpack(in mass.Offset));
        }

        public bool Fits(SiteLayout layout, bool shedClearance) => DeckLaunchPose.Fits(layout, Min.X - Center.X, Max.X - Center.X,
            Min.Y - Center.Y, Max.Y - Center.Y, Min.Z - Center.Z, Max.Z - Center.Z, shedClearance);
    }

    public static bool Installed { get; private set; }

    /// <summary>The last launch at one of ours: where and what happened to the platform.</summary>
    public static string? Last { get; private set; }
    internal static double? LastMenuMarkerAge { get; private set; }
    internal static double? LastMenuEpochError { get; private set; }

    public static void Install(Harmony harmony)
    {
        _editorLocation = Field(typeof(VehicleEditor), "_selectedLocation");
        _menuLocation = Field(typeof(VehicleLaunchMenu), "_selectedLocation");
        _editorBody = Field(typeof(VehicleEditor), "_selectedCelestial");
        _menuBody = Field(typeof(VehicleLaunchMenu), "_selectedCelestial");
        _menuTree = Field(typeof(VehicleLaunchMenu), "_previewTree");
        var check = Method(typeof(LaunchCheck), nameof(LaunchCheck.Run), [typeof(PartTree), typeof(Action), typeof(LaunchFixes)]);
        _finalizeExit = Method(typeof(VehicleEditor), "FinalizeExit", [typeof(bool)]);
        _launchVehicle = Method(typeof(VehicleLaunchMenu), "LaunchVehicle", [typeof(PartTree)]);
        _releaseCrew = Method(typeof(VehicleLaunchMenu), "ReleaseCrewReservations", [typeof(PartTree), typeof(string)]);
        var initial = Method(typeof(Vehicle), nameof(Vehicle.GetInitialKinematicStateForLocation),
            [typeof(Celestial), typeof(UniverseTime), typeof(double), typeof(double), typeof(double3), typeof(double3), typeof(double3), typeof(byte4)]);
        var teleport = Method(typeof(Vehicle), nameof(Vehicle.TeleportToLocation), [typeof(Celestial), typeof(double), typeof(double)]);
        harmony.Patch(check, prefix: Patch(nameof(BeforeLaunchCheck)));
        harmony.Patch(_finalizeExit, prefix: Patch(nameof(BeforeFinalizeExit)));
        // FinalizeExit is a very short method. Its two native callers can inline it, so also catch their
        // committed exit flag before Program's next input pass disposes the editor.
        harmony.Patch(Method(typeof(VehicleEditor), nameof(VehicleEditor.RequestExit), [typeof(bool)]), postfix: Patch(nameof(AfterRequestedExit)));
        harmony.Patch(Method(typeof(VehicleEditor), "FinalizeUnsavedConfirm", Type.EmptyTypes), postfix: Patch(nameof(AfterRequestedExit)));
        harmony.Patch(Method(typeof(VehicleEditor), nameof(VehicleEditor.Dispose), Type.EmptyTypes), prefix: Patch(nameof(BeforeEditorCreation)));
        harmony.Patch(_launchVehicle, prefix: Patch(nameof(BeforeMenuLaunch)));
        harmony.Patch(initial, prefix: Patch(nameof(BeforeInitialState)));
        harmony.Patch(Method(typeof(InputEvents.CreateVehicleData), nameof(InputEvents.CreateVehicleData.Apply), Type.EmptyTypes),
            prefix: Patch(nameof(BeforeMenuCreation)));
        // The pinned game shares the spawn initializer with TeleportToLocation. Teleporting an existing vehicle
        // must never recover a craft, move the crawler or redirect the destination to its current deck.
        harmony.Patch(teleport, prefix: Patch(nameof(BeforeTeleport)), finalizer: Patch(nameof(AfterTeleport)));
        Installed = true;
    }

    private static FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);
    private static MethodInfo Method(Type type, string name, Type[] args) => AccessTools.Method(type, name, args) ?? throw new MissingMethodException(type.Name, name);
    private static HarmonyMethod Patch(string name) => new(typeof(LaunchLocations), name);

    // Native launch menus and saves use these exact landmark keys. Only translate them for our own UI.
    internal static string? DisplayName(string? key) => key switch
    {
        LaunchComplexSystem.PadLandmark => "OWW LC-1",
        LaunchComplexSystem.VabLandmark => "VAB (Simon’s Shed)",
        _ => key
    };

    /// <summary>The landmark chosen in the open editor or launch menu, or null.</summary>
    internal static string? ChosenLocation() => ChosenLocation((object?)Program.Editor ?? Program.LaunchMenu);

    private static string? ChosenLocation(object? owner)
    {
        var field = owner is VehicleEditor ? _editorLocation : _menuLocation;
        return owner != null && field?.GetValue(owner) is LocationObject location ? location.GetKey() : null;
    }

    private static Celestial? ChosenBody(object owner)
    {
        var field = owner is VehicleEditor ? _editorBody : _menuBody;
        return field?.GetValue(owner) is CelestialObject body ? body.Celestial : null;
    }

    private static bool PlatformKey(string? key) => key is LaunchComplexSystem.VabLandmark or LaunchComplexSystem.PadLandmark;

    private static bool IsLive(LaunchRequest request) => ReferenceEquals(request.World, Universe.CurrentSystem)
        && ReferenceEquals(request.Roster, Universe.KittenRoster) && !request.Tree.IsDisposed
        && ChosenLocation(request.Owner) == request.Key
        && (request.Owner is VehicleEditor editor
            ? ReferenceEquals(editor, Program.Editor) && Program.EditorFlag && ReferenceEquals(editor.EditingSpace.Parts, request.Tree)
            : ReferenceEquals(request.Owner, Program.LaunchMenu) && Program.LaunchMenuFlag
                && ReferenceEquals(_menuTree?.GetValue(request.Owner), request.Tree));

    internal static void Reset()
    {
        _pending = null;
        _executing = false;
        _menuLaunching = false;
        if (_menuSpawn is { } spawn) _menuSpawn = spawn with { Cancelled = true };
        Last = null;
        LastMenuMarkerAge = LastMenuEpochError = null;
    }

    private static bool BeforeFinalizeExit(VehicleEditor __instance, bool launchNewVehicle)
    {
        if (!launchNewVehicle || __instance.EditingSpace.Parts is not { } tree) return true;
        return Intercept(__instance, tree, () => _finalizeExit!.Invoke(__instance, [true]));
    }

    private static void AfterRequestedExit(VehicleEditor __instance)
    {
        if (_executing || Program.EditorFlag || !__instance.LaunchNewVehicle || __instance.EditingSpace.Parts is not { } tree) return;
        if (Intercept(__instance, tree, () => _finalizeExit!.Invoke(__instance, [true]))) return;
        __instance.LaunchNewVehicle = false;
        Program.EditorFlag = true;
    }

    private static bool BeforeMenuLaunch(VehicleLaunchMenu __instance, PartTree partTree) =>
        Intercept(__instance, partTree, () => _launchVehicle!.Invoke(__instance, [partTree]));

    private static void BeforeEditorCreation(VehicleEditor __instance)
    {
        if (!__instance.LaunchNewVehicle || __instance.ExistingVehicle != null || __instance.EditingSpace.Parts is not { } tree
            || ChosenLocation(__instance) is not { } key || !PlatformKey(key) || LaunchComplexSystem.Current is not { } system
            || !system.TryGetSite(out SiteFrame site) || !ReferenceEquals(ChosenBody(__instance), site.Body)) return;
        try
        {
            string? obstacle = CheckPlatform(system, site, key, SpawnBounds.For(tree), out Vehicle? occupant);
            if (obstacle == null && occupant == null) return;
            __instance.LaunchNewVehicle = false;
            Block(key, obstacle ?? $"{occupant!.Id} is on the platform. Move it or use the native launch confirmation first.");
        }
        catch (Exception ex)
        {
            __instance.LaunchNewVehicle = false;
            Block(key, "The vehicle could not be placed: " + ex.Message);
        }
    }

    /// <summary>Reached after all of KSA's launch questions, including the editor's unsaved-tree question.</summary>
    private static bool Intercept(object owner, PartTree tree, Action launch)
    {
        if (_executing || ChosenLocation(owner) is not { } key || !PlatformKey(key)
            || LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)
            || !ReferenceEquals(ChosenBody(owner), site.Body) || Universe.CurrentSystem is not { } world) return true;
        var request = new LaunchRequest(owner, tree, key, world, Universe.KittenRoster, launch);
        // Run the final checks and action after the next input queue has applied. For the editor, the game disposes
        // it and creates the craft immediately after that safe point, with no intervening simulation or input.
        _pending = request;
        return false;
    }

    /// <summary>The safe input-queue boundary, before the game closes the editor and prepares the simulation workers.</summary>
    internal static void Tick()
    {
        if (_menuSpawn is { Cancelled: true }) _menuSpawn = null; // Any queued creation was just applied or refused.
        if (_pending is not { } request) return;
        _pending = null;
        if (!IsLive(request)) return;
        try
        {
            if (LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)
                || !ReferenceEquals(ChosenBody(request.Owner), site.Body)) return;
            var bounds = SpawnBounds.For(request.Tree);
            string? obstacle = CheckPlatform(system, site, request.Key, bounds, out Vehicle? occupant);
            if (obstacle != null) { Block(request.Key, obstacle); return; }
            if (occupant != null && !ReferenceEquals(occupant, request.Approved))
            {
                ConfirmActionPopup.Create(() =>
                {
                    if (IsLive(request)) _pending = request with { Approved = occupant };
                }, "PLATFORM OCCUPIED", $"{occupant.Id} stands on the launch platform. Recover it and launch the new craft "
                    + (request.Key == LaunchComplexSystem.VabLandmark ? "at the platform's current position?" : $"at {DisplayName(request.Key)}?"));
                return;
            }
            if (occupant != null)
            {
                // Already at the safe input boundary: apply the native recovery event here, rather than leaving
                // an approved recovery in the next frame's queue while the occupant or launch request can change.
                string recoveredId = occupant.Id;
                new InputEvents.VehicleDestroyData { Vehicle = occupant, Recovered = true }.Apply();
                Last = $"{recoveredId} was recovered from the platform for the launch at {request.Key}";
                obstacle = CheckPlatform(system, site, request.Key, bounds, out occupant);
                if (obstacle != null || occupant != null)
                {
                    Block(request.Key, obstacle ?? $"{occupant!.Id} is still on the platform. Move it clear before launching.");
                    return;
                }
                if (!IsLive(request)) return;
            }
            _executing = true;
            _menuLaunching = request.Owner is VehicleLaunchMenu;
            try { request.Launch(); }
            finally { _executing = _menuLaunching = false; }
        }
        catch (Exception ex)
        {
            _menuSpawn = null;
            Block(request.Key, "The launch could not be prepared: " + (ex.InnerException ?? ex).Message);
        }
    }

    private static void Block(string key, string obstacle)
    {
        Last = $"launch blocked at {key}: {obstacle}";
        ConfirmActionPopup.Create(null, "LAUNCH PLATFORM UNAVAILABLE", obstacle);
    }

    private static double Target(LaunchComplexSystem system, string key) =>
        key == LaunchComplexSystem.PadLandmark ? system.Run!.Length : system.Run!.Distance;

    /// <summary>Only a single resting craft on the current deck is eligible for the recovery question. Everything
    /// else in the launch space blocks the operation, including kittens and a vehicle in flight.</summary>
    private static string? CheckPlatform(LaunchComplexSystem system, SiteFrame site, string key, SpawnBounds bounds, out Vehicle? occupant)
    {
        occupant = null;
        if (system.Run is not { } run || system.Layout is not { } layout || system.Moving is not { } moving || !PlatformCarrier.Installed)
            return "The launch platform is unavailable.";
        double target = Target(system, key);
        var pose = moving.AtDistance(target);
        bool shedClearance = HudNavigation.PlatformOverlapsShed(layout, pose.X, pose.Y);
        if (!bounds.Fits(layout, shedClearance)) return "This vehicle is too large to launch on the platform. Its spawn bounds must fit within the deck and the Shed's height limit when nearby.";
        bool relocate = target != run.Distance;
        var parked = PlatformCarrier.Held ? PlatformCarrier.Craft : PlatformCarrier.FindCraft(site, layout, moving, run.Distance);
        foreach (var item in Universe.CurrentSystem!.All.AsSpan())
        {
            if (item is not Vehicle { IsDisposed: false } vehicle || !ReferenceEquals(vehicle.Parent, site.Body)) continue;
            double3 p = SiteProbe.Position(vehicle, site);
            double radius = vehicle.BoundingSphereRadiusBody;
            moving.Local(run.Distance, p.X, p.Y, out double along, out double across);
            bool centreOnDeck = Math.Abs(along) <= layout.Platform.Length / 2 && Math.Abs(across) <= layout.Platform.Width / 2;
            bool held = PlatformCarrier.Held && ReferenceEquals(vehicle, PlatformCarrier.Craft);
            if ((centreOnDeck || held) && ReferenceEquals(vehicle, parked) && vehicle is not KittenEva)
            {
                if (vehicle.ComputeLiveThrust() > 0) return $"{vehicle.Id} has engines running. Move it clear before launching.";
                doubleQuat body2Ccf = vehicle.GetBody2Cci().Concatenate(site.Body.GetCci2Ccf());
                double bottom = p.Z + PlatformEdits.BottomFromMass(vehicle, body2Ccf, site.UpCcf);
                if (held || Math.Abs(bottom - layout.DeckZ) <= 1.0 && SiteProbe.GroundVelocity(vehicle, site).LengthSquared() <= 0.25 * 0.25)
                {
                    occupant = vehicle;
                    continue;
                }
            }
            // The current deck must be empty if it is to be relocated to LC-1. At the launch destination use
            // the incoming assembly's own bounds (expanded by the other body's radius) for collision clearance.
            if ((relocate || vehicle is not KittenEva) && centreOnDeck && p.Z + radius >= layout.Platform.UndersideZ && p.Z - radius <= layout.DeckZ + layout.Vab.CraftMaxHeight)
                return $"{vehicle.Id} is on the platform. Move it clear first.";
            moving.Local(target, p.X, p.Y, out along, out across);
            double loAlong = relocate ? -layout.Platform.Length / 2 : bounds.Min.Y - bounds.Center.Y;
            double hiAlong = relocate ? layout.Platform.Length / 2 : bounds.Max.Y - bounds.Center.Y;
            double loAcross = relocate ? -layout.Platform.Width / 2 : bounds.Min.Z - bounds.Center.Z;
            double hiAcross = relocate ? layout.Platform.Width / 2 : bounds.Max.Z - bounds.Center.Z;
            if (along + radius < loAlong - .25 || along - radius > hiAlong + .25 || across + radius < loAcross - .25 || across - radius > hiAcross + .25) continue;
            double low = relocate ? layout.Platform.UndersideZ : layout.DeckZ;
            if (p.Z + radius < low - .25 || p.Z - radius > layout.DeckZ + bounds.Max.X - bounds.Min.X + .25) continue;
            return $"{vehicle.Id} is in the launch area. Move it clear before launching.";
        }
        return null;
    }

    private static bool BeforeLaunchCheck(PartTree tree, ref Action launch)
    {
        try
        {
            if (LaunchComplexSystem.Current is not { } system || ChosenLocation() != LaunchComplexSystem.ProvingLandmark
                || !system.TryGetSite(out SiteFrame grounds)) return true;
            if (!ProvingLaunchClear(tree, grounds)) return false;
            Action proceed = launch;
            // Crew and supplies confirmations can leave the launch pending while traffic moves.
            launch = () => { if (ProvingLaunchClear(tree, grounds)) proceed(); };
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("ooo-launch-complex: launch-complex: launch question failed, the game's launch goes on: " + ex.Message);
            return true;
        }
    }

    private static bool ProvingLaunchClear(PartTree tree, SiteFrame site)
    {
        if (site.Body.GetLocation(LaunchComplexSystem.ProvingLandmark) is not { } location
            || Universe.CurrentSystem is not { } universe) return true;
        double3 direction = site.Body.GetDirCcfFromLatLon(location.Latitude.ToDegrees(), location.Longitude.ToDegrees());
        double3 spawn = site.FromCcf(direction * (site.Body.MeanRadius + site.Body.GetTerrainHeightFromDirCcf(direction)));
        var (min, max) = tree.ComputeSpawnBoundingBoxAsmb();
        double width = max.Y - min.Y, length = max.Z - min.Z;
        double footprint = 0.5 * Math.Sqrt(width * width + length * length);
        foreach (Vehicle vehicle in universe.All.OfType<Vehicle>())
        {
            if (vehicle.IsDisposed || !ReferenceEquals(vehicle.Parent, site.Body)
                || ReferenceEquals(vehicle, Program.Editor?.ExistingVehicle)) continue;
            double3 delta = SiteProbe.Position(vehicle, site) - spawn;
            double other = vehicle.BoundingSphereRadiusBody;
            if (delta.Z < -other || delta.Z > max.X - min.X + other + 0.5) continue;
            double reach = footprint + other + 0.25;
            if (delta.X * delta.X + delta.Y * delta.Y >= reach * reach) continue;
            Last = $"launch blocked at {LaunchComplexSystem.ProvingLandmark} by {vehicle.Id}";
            ConfirmActionPopup.Create(null, "JAZZY ROVER PROVING GROUNDS OCCUPIED",
                $"{vehicle.Id} is in the launch area. Move it clear before launching.");
            return false;
        }
        return true;
    }

    private static void BeforeTeleport() => _teleportDepth++;
    private static void AfterTeleport() => _teleportDepth--;

    /// <summary>The native spawn helper, called only at vehicle creation or teleport in the pinned game.
    /// KSA computes the body rates and orbit at the passed-in epoch, which can differ from the frame time.</summary>
    private static bool BeforeInitialState(Celestial celestial, UniverseTime time, double latitude, double longitude,
        double3 boundsMinAsmb, double3 boundsMaxAsmb, double3 centerMassAsmb, byte4 orbitLineColor,
        ref Vehicle.InitialKinematicState __result)
    {
        if (_teleportDepth != 0 || LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)
            || !ReferenceEquals(celestial, site.Body)) return true;
        string? key = null;
        foreach (string landmark in (ReadOnlySpan<string>)[LaunchComplexSystem.VabLandmark, LaunchComplexSystem.PadLandmark])
        {
            if (celestial.GetLocation(landmark) is not { } location) continue;
            if (Math.Abs(location.Latitude.ToDegrees() - latitude) < 1e-7 && Math.Abs(location.Longitude.ToDegrees() - longitude) < 1e-7) key = landmark;
        }
        if (key == null) return true;
        var bounds = new SpawnBounds(boundsMinAsmb, boundsMaxAsmb, centerMassAsmb);
        string? obstacle = CheckPlatform(system, site, key, bounds, out Vehicle? occupant);
        if (obstacle != null || occupant != null)
        {
            // The native UI has already passed the final check. Direct spawns (e.g. a scripted spawn) have no
            // recovery confirmation, so they must explicitly clear the deck rather than destroy its occupant.
            string why = obstacle ?? $"{occupant!.Id} stands on the launch platform. Recover or move it first.";
            Last = $"launch blocked at {key}: {why}";
            throw new InvalidOperationException(why);
        }

        __result = InitialState(system, site, key, bounds, time, orbitLineColor);
        if (_menuLaunching)
        {
            // The game's menu queues creation, unlike the editor. Revalidate and calculate again at that actual
            // creation boundary; the platform and traffic are still free to move during the intervening step.
            _menuSpawn = new MenuSpawn(__result.Orbit, Universe.CurrentSystem!, Universe.KittenRoster, key, bounds, orbitLineColor);
            LastMenuMarkerAge = LastMenuEpochError = null;
        }
        else PlacePlatform(system, site, key);
        return false;
    }

    private static bool BeforeMenuCreation(ref InputEvents.CreateVehicleData __instance)
    {
        if (_menuSpawn is not { } spawn || !ReferenceEquals(__instance.Orbit, spawn.Marker)) return true;
        _menuSpawn = null;
        if (spawn.Cancelled || LaunchComplexSystem.Current is not { } system || !ReferenceEquals(Universe.CurrentSystem, spawn.World)
            || !ReferenceEquals(Universe.KittenRoster, spawn.Roster) || !ReferenceEquals(__instance.System, spawn.World)
            || !system.TryGetSite(out SiteFrame site))
        {
            DiscardMenuCraft(__instance, spawn);
            return false;
        }
        try
        {
            string? obstacle = CheckPlatform(system, site, spawn.Key, spawn.Bounds, out Vehicle? occupant);
            if (obstacle != null || occupant != null)
            {
                Block(spawn.Key, obstacle ?? $"{occupant!.Id} entered the platform before launch. Move it clear and launch again.");
                DiscardMenuCraft(__instance, spawn);
                return false;
            }
            // The input pass follows ApplyVehicleSolvers. The previous pass queued this creation before the
            // next simulation step ran, so the marker's epoch may be stale when the game consumes the event.
            UniverseTime now = Universe.GetElapsedTime();
            var state = InitialState(system, site, spawn.Key, spawn.Bounds, now, spawn.Color);
            LastMenuMarkerAge = (now - spawn.Marker.StateVectors.StateTime).Seconds();
            LastMenuEpochError = (state.Orbit.StateVectors.StateTime - now).Seconds();
            __instance.Orbit = state.Orbit;
            __instance.Body2Cce = state.Body2Cce;
            __instance.BodyRates = state.BodyRates;
            PlacePlatform(system, site, spawn.Key);
            return true;
        }
        catch (Exception ex)
        {
            Block(spawn.Key, "The vehicle could not be placed: " + ex.Message);
            DiscardMenuCraft(__instance, spawn);
            return false;
        }
    }

    private static void DiscardMenuCraft(InputEvents.CreateVehicleData data, MenuSpawn spawn)
    {
        // LaunchVehicle transferred the preview tree to this queued event. On rejection, mirror the menu's own
        // Dispose cleanup so abandoned crew reservations and preview parts cannot leak into later launches.
        if (data.Root?.Tree is not { IsDisposed: false } tree) return;
        try
        {
            if (ReferenceEquals(Universe.KittenRoster, spawn.Roster)) _releaseCrew!.Invoke(null, [tree, data.Id]);
            tree.Dispose();
        }
        catch (Exception ex) { Console.WriteLine("ooo-launch-complex: launch-complex: launch cleanup failed: " + ex.Message); }
    }

    private static Vehicle.InitialKinematicState InitialState(LaunchComplexSystem system, SiteFrame site, string key, SpawnBounds bounds,
        UniverseTime time, byte4 orbitLineColor)
    {
        var celestial = site.Body;
        double target = Target(system, key);
        double bottom = bounds.Min.X - bounds.Center.X;
        DeckLaunchPose pose = DeckLaunchPose.At(system.Rail!, target, system.Layout!.DeckZ, bottom);
        doubleQuat ccf2Cci = celestial.GetCcf2Cci(time);
        doubleQuat cci2Cce = celestial.GetCci2Cce();
        doubleQuat ccf2Cce = ccf2Cci.Concatenate(cci2Cce);
        double3 alongLeft = site.DirectionToCcf(new double3(-Math.Sin(pose.Heading), Math.Cos(pose.Heading), 0));
        doubleQuat attitude = Vehicle.ComputeBody2Cce(site.UpCcf.Transform(ccf2Cce), -alongLeft.Transform(ccf2Cce));
        double3 angularVelocity = ((IParentBody)celestial).GetAngularVelocityCci();
        double3 position = site.ToCcf(new double3(pose.X, pose.Y, pose.Z)).Transform(ccf2Cci);
        double3 velocity = double3.Cross(angularVelocity, position);
        return new Vehicle.InitialKinematicState
        {
            Orbit = Orbit.CreateFromStateCci(celestial, time, position, velocity, orbitLineColor),
            Body2Cce = attitude,
            BodyRates = angularVelocity.Transform(cci2Cce).Transform(attitude.Inverse())
        };
    }

    private static void PlacePlatform(LaunchComplexSystem system, SiteFrame site, string key)
    {
        var run = system.Run!;
        double target = Target(system, key);
        bool moved = target != run.Distance;
        bool rolling = run.State == RunState.Rolling;
        // Launching onto a moving deck stops it at its current distance, before creating the new physics body.
        // LC-1 is the separate explicit request to bring an empty platform to the pad.
        PlatformCarrier.PlaceForLaunch(system, target);
        if (SiteColliders.Current is { } colliders && ReferenceEquals(colliders.Body, site.Body))
            colliders.MovePlatform(system.Moving!, target);
        Last = $"launch at {key}: platform {(moved ? "brought to the pad" : rolling ? "stopped in place" : "already there")} at {target:F2} m";
    }

}
