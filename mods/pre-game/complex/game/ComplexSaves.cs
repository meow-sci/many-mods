using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using KSA;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Complex.Drawing;
using MeowSci.PreGame.Complex.Platform;

namespace MeowSci.PreGame.Complex;

/// <summary>
/// Saving (docs/complex/integration.md, "Saving"): section <c>launchComplex</c> of <c>pre-game.json</c> in a save's folder, written
/// after the game wrote the save and read when that save's world is in place, through the game save hooks
/// (<c>UncompressedSave.Write</c>, <c>Universe.CreateSystem</c>, <c>Universe.DeserializeSave</c>, <c>UncompressedSave.ApplyLoaded</c>).
/// Loading sets the platform first: put at its distance, and rolling on with the craft standing on it if it was rolling. A save
/// without the section starts as a new game: platform in the VAB, dish stowed. Main thread.
/// </summary>
internal static class ComplexSaves
{
    public static bool Installed { get; private set; }

    /// <summary>The last thing saving or loading did, for the window and the harness.</summary>
    public static string? Last { get; private set; }

    public static void Install(Harmony harmony)
    {
        Patch(harmony, AccessTools.Method(typeof(UncompressedSave), nameof(UncompressedSave.Write), Type.EmptyTypes), nameof(AfterWrite));
        Patch(harmony, AccessTools.Method(typeof(Universe), nameof(Universe.CreateSystem), [typeof(string)]), nameof(AfterWorldReplaced));
        Patch(harmony, AccessTools.Method(typeof(Universe), nameof(Universe.DeserializeSave), [typeof(UniverseData)]),
            nameof(AfterWorldLoaded), nameof(BeforeWorldLoaded));
        Patch(harmony, AccessTools.Method(typeof(UncompressedSave), "ApplyLoaded", Type.EmptyTypes), nameof(AfterApplyLoaded));
        Installed = true;
    }

    private static void Patch(Harmony harmony, MethodInfo? target, string postfix, string? prefix = null)
    {
        if (target == null) throw new MissingMethodException("save hook for " + postfix + " is gone");
        harmony.Patch(target, prefix: prefix == null ? null : new HarmonyMethod(typeof(ComplexSaves), prefix),
            postfix: new HarmonyMethod(typeof(ComplexSaves), postfix));
    }

    private static void AfterWrite(UncompressedSave __instance, bool __result)
    {
        if (!__result) return;
        Guard("save", () => Save(__instance.Directory.FullName));
    }

    private static void AfterWorldReplaced() => Guard("new world", Reset);

    private static void BeforeWorldLoaded(UniverseData __0) => Guard("restore cart liveries", () => Carts.CartFleet.RestoreLegacyLiveries(__0));

    private static void AfterWorldLoaded(UniverseData __0)
    {
        AfterWorldReplaced();
        Guard("restore cart crew", () => Carts.CartFleet.RestoreLegacyPassengers(__0));
    }

    private static void AfterApplyLoaded(UncompressedSave __instance) => Guard("load", () => Load(__instance.Directory.FullName));

    /// <summary>The state now, as saved.</summary>
    internal static ComplexSave Capture(LaunchComplexSystem system)
    {
        var save = new ComplexSave();
        if (system.Run is { } run)
        {
            save.PlatformDistance = run.Distance;
            save.PlatformTarget = run.Target;
            save.PlatformState = run.State.ToString();
            save.Craft = PlatformCarrier.Craft?.Id;
        }
        var dish = system.Dish;
        save.DishAzimuth = dish.Motion.Azimuth;
        save.DishZenith = dish.Motion.Zenith;
        save.DishTargetAzimuth = dish.Motion.TargetAzimuth;
        save.DishTargetZenith = dish.Motion.TargetZenith;
        save.DishTracking = dish.Tracking;
        save.Options["site"] = ComplexOptions.Site;
        save.Options["draw"] = ComplexOptions.Draw;
        save.Options["shader"] = ComplexOptions.Shader;
        save.Options["shadows"] = ComplexOptions.Shadows;
        save.Options["lights"] = ComplexOptions.Lights;
        save.Options["dishLights"] = dish.LightsEnabled;
        save.Options["collide"] = ComplexOptions.Collide;
        save.Options["kittensOnVehicles"] = ComplexOptions.KittensOnVehicles;
        save.Options["editorRoom"] = ComplexOptions.EditorRoom;
        save.Options["editorRoomEverywhere"] = ComplexOptions.EditorRoomEverywhere;
        save.Options["buildHorizontal"] = Editor.BuildDirection.Horizontal;
        save.CartsPlaced.AddRange(Carts.CartFleet.PlacedIds);
        return save;
    }

    internal static void Save(string folder)
    {
        if (LaunchComplexSystem.Current is not { } system) return;
        string path = Path.Combine(folder, ComplexSave.FileName);
        string? existing = File.Exists(path) ? File.ReadAllText(path) : null;
        var save = Capture(system);
        File.WriteAllText(path, save.WriteInto(existing));
        Last = $"saved: platform {save.PlatformState} at {save.PlatformDistance:F2} m" + (save.Craft != null ? $" with {save.Craft}" : "");
    }

    internal static void Load(string folder)
    {
        if (LaunchComplexSystem.Current is not { } system) return;
        string path = Path.Combine(folder, ComplexSave.FileName);
        if (!File.Exists(path))
        {
            Reset();
            Last = "loaded a save without the launch complex's section: platform in the VAB";
            return;
        }
        var save = ComplexSave.Read(File.ReadAllText(path), out string? note);
        if (save == null)
        {
            Reset();
            Last = note ?? "loaded a save without the launch complex's section: platform in the VAB";
            if (note != null) Console.WriteLine("pre-game: launch-complex: " + note);
            return;
        }
        Apply(system, save);
    }

    internal static void Apply(LaunchComplexSystem system, ComplexSave save)
    {
        foreach (var (name, on) in save.Options)
            switch (name)
            {
                case "site": ComplexOptions.Site = on; break;
                case "draw": ComplexOptions.Draw = on; break;
                case "shader": ComplexOptions.Shader = on; break;
                case "shadows": ComplexOptions.Shadows = on; break;
                case "lights": ComplexOptions.Lights = on; break;
                case "collide": ComplexOptions.Collide = on; break;
                case "kittensOnVehicles": ComplexOptions.KittensOnVehicles = on; break;
                case "editorRoom": ComplexOptions.EditorRoom = on; break;
                case "editorRoomEverywhere": ComplexOptions.EditorRoomEverywhere = on; break;
                case "buildHorizontal": Editor.BuildDirection.Horizontal = on; break;
            }

        Carts.CartFleet.Restore(save.CartsPlaced);
        var dish = system.Dish;
        dish.LightsEnabled = !save.Options.TryGetValue("dishLights", out bool lights) || lights;
        dish.Motion.Azimuth = save.DishAzimuth;
        dish.Motion.Zenith = save.DishZenith;
        dish.Aim(save.DishTargetAzimuth, save.DishTargetZenith);
        dish.Track(save.DishTracking);

        string platform = "";
        if (system.Run is { } run)
        {
            // The platform first, where it was: the craft was saved standing on it there.
            PlatformCarrier.Place(system, save.PlatformDistance);
            platform = $"platform {run.State} at {run.Distance:F2} m";
            if (save.PlatformState == nameof(RunState.Rolling))
            {
                Vehicle? craft = null;
                if (save.Craft != null)
                    foreach (var item in Universe.CurrentSystem!.All.AsSpan())
                        if (item is Vehicle { IsDisposed: false } v && v is not KittenEva && v.Id == save.Craft) { craft = v; break; }
                bool rolling = PlatformCarrier.TryGo(system, save.PlatformTarget, out string? obstacle, craft);
                platform += rolling ? $", rolling on to {save.PlatformTarget:F0} m" : $", not rolling on: {obstacle}";
            }
        }
        Last = $"loaded: {save.CartsPlaced.Count} carts placed before, " + platform + (save.Craft != null ? $", saved with {save.Craft} on it" : "");
    }

    private static void Reset()
    {
        if (LaunchComplexSystem.Current is not { } system) return;
        Carts.CartFleet.Reset();
        if (system.Run != null) PlatformCarrier.Place(system, 0);
        system.Dish.Track(false);
        system.Dish.LightsEnabled = true;
        system.Dish.Motion.Azimuth = 0;
        system.Dish.Motion.Zenith = 0;
        system.Dish.Aim(0, 0);
    }

    private static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Last = $"{what} failed: {ex.Message}";
            Console.WriteLine("pre-game: launch-complex: " + Last);
        }
    }
}
