using System;
using HarmonyLib;
using KSA;

namespace MeowSci.PreGame.Complex.Launch;

/// <summary>
/// "Open the vehicle editor" at the design station or in the window (docs/complex/integration.md, "Launch and editor"):
/// opens the game's editor as its own menu does, <c>new VehicleEditor(controlled, newVehicle: true)</c>, with the VAB
/// landmark chosen as the launch location. A postfix on <c>VehicleEditor.Dispose</c> gives control and the camera back to the
/// kitten who opened it, if it still lives, however the editor was left (launch, exit, a loaded save); the launched craft
/// is remembered for the window's "Switch to" button. Main thread.
/// </summary>
internal static class EditorVisit
{
    private static KittenEva? _opener;

    public static bool Installed { get; private set; }

    /// <summary>The craft launched from the last session we opened, or null.</summary>
    public static Vehicle? Launched { get; private set; }

    /// <summary>The kitten who opened the editor that is open now, or null.</summary>
    public static string? Opener => _opener?.Id;

    public static void Install(Harmony harmony)
    {
        var dispose = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.Dispose))
            ?? throw new MissingMethodException("VehicleEditor.Dispose is gone");
        _ = AccessTools.Field(typeof(VehicleEditor), nameof(VehicleEditor.StartingLocation))
            ?? throw new MissingFieldException("VehicleEditor.StartingLocation is gone");
        harmony.Patch(dispose, postfix: new HarmonyMethod(typeof(EditorVisit), nameof(AfterDispose)));
        Installed = true;
    }

    /// <summary>Opens the editor for the controlled kitten at the site; the result line, or throws with why not.</summary>
    public static string Open(LaunchComplexSystem system, string location = LaunchComplexSystem.VabLandmark)
    {
        if (!Installed) throw new InvalidOperationException("The editor visit is off: " + system.LaunchProblem);
        if (Program.Editor != null) throw new InvalidOperationException("The vehicle editor is open already.");
        if (Program.ControlledVehicle is not KittenEva kitten || !system.TryGetSite(out SiteFrame site) || !ReferenceEquals(kitten.Parent, site.Body))
            throw new InvalidOperationException("A kitten at the complex opens the vehicle editor.");
        string before = VehicleEditor.StartingLocation;
        VehicleEditor.StartingLocation = location;
        try
        {
            Program.Editor = new VehicleEditor(kitten, newVehicle: true);
        }
        finally
        {
            VehicleEditor.StartingLocation = before;
        }
        Program.ControlledVehicle = null;
        Program.EditorFlag = true;
        _opener = kitten;
        Launched = null;
        return $"{kitten.Id} opened the vehicle editor; launches go to {LaunchLocations.DisplayName(LaunchLocations.ChosenLocation())}.";
    }

    /// <summary>Gives control to the launched craft (the window's button).</summary>
    public static string SwitchToLaunched()
    {
        if (Launched is not { IsDisposed: false } craft) throw new InvalidOperationException("No craft was launched from the editor.");
        Program.ControlledVehicle = craft;
        Program.MainViewport.BaseCamera.SetFollow(craft, tidalLocking: false, changeControl: true, alert: false);
        return $"Controlling {craft.Id}.";
    }

    private static void AfterDispose(VehicleEditor __instance)
    {
        try
        {
            var opener = _opener;
            _opener = null;
            if (opener is not { IsDisposed: false }) return;
            if (__instance.ExistingVehicle is { IsDisposed: false } launched && !ReferenceEquals(launched, opener)) Launched = launched;
            Program.ControlledVehicle = opener;
            Program.MainViewport.MapCamera.SetFollow(opener, tidalLocking: false, changeControl: true, alert: false);
            Program.MainViewport.BaseCamera.SetFollow(opener, tidalLocking: false, changeControl: true, alert: false);
        }
        catch (Exception ex)
        {
            Console.WriteLine("pre-game: launch-complex: giving control back after the editor failed: " + ex.Message);
        }
    }
}
