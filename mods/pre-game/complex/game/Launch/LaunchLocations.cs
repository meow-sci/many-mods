using System;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.PreGame.Complex.Platform;

namespace MeowSci.PreGame.Complex.Launch;

/// <summary>
/// Launch checks for the platform stops and the rover proving grounds.
/// <list type="bullet">
/// <item><c>LaunchCheck.Run(PartTree, Action, LaunchFixes)</c>, prefix: when the location chosen in the editor or the launch
/// menu is ours and a craft stands on the platform, the player chooses first: recover that craft and launch, or cancel.</item>
/// <item><c>Vehicle.GetInitialKinematicStateForLocation</c>, prefix: a craft made at one of our landmarks needs the platform
/// there, so an empty platform is put there at once, before the new craft's first contact step. A craft still on it here
/// (the question was not asked: a launch by another way) is recovered with a line in the log.</item>
/// </list>
/// Both are launch-time methods, not hot ones. Main thread.
/// </summary>
internal static class LaunchLocations
{
    private static FieldInfo? _editorLocation, _menuLocation;
    private static bool _asking;
    private static Action? _pending;
    private static int _pendingFrames;

    public static bool Installed { get; private set; }

    /// <summary>The last launch at one of ours: where and what happened to the platform.</summary>
    public static string? Last { get; private set; }

    public static void Install(Harmony harmony)
    {
        _editorLocation = AccessTools.Field(typeof(VehicleEditor), "_selectedLocation") ?? throw new MissingFieldException("VehicleEditor._selectedLocation is gone");
        _menuLocation = AccessTools.Field(typeof(VehicleLaunchMenu), "_selectedLocation") ?? throw new MissingFieldException("VehicleLaunchMenu._selectedLocation is gone");
        var check = AccessTools.Method(typeof(LaunchCheck), nameof(LaunchCheck.Run), [typeof(PartTree), typeof(Action), typeof(LaunchFixes)])
            ?? throw new MissingMethodException("LaunchCheck.Run(PartTree, Action, LaunchFixes) is gone");
        var initial = AccessTools.Method(typeof(Vehicle), nameof(Vehicle.GetInitialKinematicStateForLocation))
            ?? throw new MissingMethodException("Vehicle.GetInitialKinematicStateForLocation is gone");
        harmony.Patch(check, prefix: new HarmonyMethod(typeof(LaunchLocations), nameof(BeforeLaunchCheck)));
        harmony.Patch(initial, prefix: new HarmonyMethod(typeof(LaunchLocations), nameof(BeforeInitialState)));
        Installed = true;
    }

    // Native launch menus and saves use these exact landmark keys. Only translate them for our own UI.
    internal static string? DisplayName(string? key) => key switch
    {
        LaunchComplexSystem.PadLandmark => "PSSPS LC-1",
        LaunchComplexSystem.VabLandmark => "Simon’s Shed",
        LaunchComplexSystem.ProvingLandmark => "Jazzy Proving Grounds",
        _ => key
    };

    /// <summary>The landmark chosen in the open editor or launch menu, or null.</summary>
    internal static string? ChosenLocation()
    {
        object? holder = Program.Editor != null ? Program.Editor : Program.LaunchMenu;
        var field = Program.Editor != null ? _editorLocation : _menuLocation;
        if (holder == null || field == null) return null;
        return field.GetValue(holder) is LocationObject location ? location.GetKey() : null;
    }

    /// <summary>Called once a frame (main thread): a launch the player confirmed runs a few frames after the recovery it waited for.</summary>
    internal static void Tick()
    {
        if (_pending == null || --_pendingFrames > 0) return;
        var action = _pending;
        _pending = null;
        action();
    }

    private static bool BeforeLaunchCheck(PartTree tree, ref Action launch, LaunchFixes fixes)
    {
        try
        {
            if (_asking || LaunchComplexSystem.Current is not { } system || ChosenLocation() is not { } key) return true;
            if (key == LaunchComplexSystem.ProvingLandmark && system.TryGetSite(out SiteFrame grounds))
            {
                if (!ProvingLaunchClear(tree, grounds)) return false;
                Action proceed = launch;
                // Crew and supplies confirmations can leave the launch pending while traffic moves.
                launch = () => { if (ProvingLaunchClear(tree, grounds)) proceed(); };
                return true;
            }
            if (key is not (LaunchComplexSystem.VabLandmark or LaunchComplexSystem.PadLandmark)) return true;
            if (!system.TryGetSite(out SiteFrame site) || system.Run is not { } run || system.Layout is not { } layout || system.Moving is not { } moving) return true;
            var craft = PlatformCarrier.Craft ?? PlatformCarrier.FindCraft(site, layout, moving, run.Distance);
            if (craft == null) return true;
            Action launchAfterRecovery = launch;
            ConfirmActionPopup.Create(() =>
            {
                Recover(craft);
                Last = $"{craft.Id} was recovered from the platform for the launch at {key}";
                // The recovery happens at the start of the next frame; the launch waits two so the two never overlap.
                _pending = () =>
                {
                    _asking = true;
                    try { LaunchCheck.Run(tree, launchAfterRecovery, fixes); }
                    finally { _asking = false; }
                };
                _pendingFrames = 3;
            }, "PLATFORM OCCUPIED", $"{craft.Id} stands on the launch platform. Recover it and launch the new craft at {DisplayName(key)}?");
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine("pre-game: launch-complex: launch question failed, the game's launch goes on: " + ex.Message);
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
            ConfirmActionPopup.Create(null, "JAZZY PROVING GROUNDS OCCUPIED",
                $"{vehicle.Id} is in the launch area. Move it clear before launching.");
            return false;
        }
        return true;
    }

    private static void BeforeInitialState(Celestial celestial, double latitude, double longitude)
    {
        try
        {
            if (LaunchComplexSystem.Current is not { } system || system.Run is not { } run || !system.TryGetSite(out SiteFrame site)
                || !ReferenceEquals(celestial, site.Body)) return;
            string? which = null;
            foreach (string key in (ReadOnlySpan<string>)[LaunchComplexSystem.VabLandmark, LaunchComplexSystem.PadLandmark])
            {
                if (celestial.GetLocation(key) is not { } location) continue;
                if (Math.Abs(location.Latitude.ToDegrees() - latitude) < 1e-7 && Math.Abs(location.Longitude.ToDegrees() - longitude) < 1e-7) which = key;
            }
            if (which == null) return;
            double target = which == LaunchComplexSystem.VabLandmark ? 0 : run.Length;
            var craft = PlatformCarrier.Craft;
            if (craft == null && system.Layout is { } layout && system.Moving is { } moving)
                craft = PlatformCarrier.FindCraft(site, layout, moving, run.Distance);
            if (craft != null)
            {
                Recover(craft);
                Console.WriteLine($"pre-game: launch-complex: {craft.Id} stood on the platform at a launch at {which}; recovered");
            }
            bool moved = run.Distance != target || run.State == Core.RunState.Rolling;
            PlatformCarrier.Place(system, target);
            Last = $"launch at {which}: platform {(moved ? "brought" : "already")} there" + (craft != null ? $", {craft.Id} recovered" : "");
        }
        catch (Exception ex)
        {
            Console.WriteLine("pre-game: launch-complex: placing the platform for a launch failed: " + ex.Message);
        }
    }

    /// <summary>Recovers a craft through the game's own queue, as its Recover button does: the crew go home.</summary>
    internal static void Recover(Vehicle craft) =>
        InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = craft, Recovered = true });
}
