using System;
using HarmonyLib;
using KSA;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Complex.Editor;
using MeowSci.PreGame.Contracts;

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
    private static VehicleEditor? _session;
    private static KittenRosterData? _sessionRoster;
    private static Vehicle? _launched;
    private static KittenRosterData? _launchRoster;

    public static bool Installed { get; private set; }

    /// <summary>The craft launched from the last session we opened, or null.</summary>
    public static Vehicle? Launched
    {
        get
        {
            if (_launched is { IsDisposed: false } craft && ReferenceEquals(_launchRoster, Universe.KittenRoster)
                && Universe.CurrentSystem is { } world && ReferenceEquals(craft.System, world)
                && world.All.TryGet(craft.Id, out Vehicle? registered) && ReferenceEquals(craft, registered)) return craft;
            _launched = null;
            _launchRoster = null;
            return null;
        }
    }

    /// <summary>The kitten who opened the editor that is open now, or null.</summary>
    public static string? Opener => _opener?.Id;

    internal static void Reset()
    {
        _opener = null;
        _session = null;
        _sessionRoster = null;
        _launched = null;
        _launchRoster = null;
    }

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
        CheckEditor(system);
        if (Program.ControlledVehicle is not KittenEva { IsDisposed: false } kitten
            || !system.TryGetSite(out SiteFrame site) || !ReferenceEquals(kitten.Parent, site.Body))
            throw new InvalidOperationException("A kitten at the complex opens the vehicle editor.");
        OpenNew(location, kitten, site);
        return $"{kitten.Id} opened the vehicle editor; launches go to {LaunchLocations.DisplayName(LaunchLocations.ChosenLocation())}.";
    }

    /// <summary>The HUD also works without an EVA kitten. In that case KSA handles control on exit as usual.</summary>
    internal static string Build(LaunchComplexSystem system, BuildChoice choice)
    {
        CheckEditor(system);
        if (!choice.Valid) throw new ArgumentException("Choose a valid design and launch site.");
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        bool horizontal = choice.Rover;
        if (horizontal && (!BuildDirection.Installed || BuildDirection.Problem != null))
            throw new InvalidOperationException(BuildDirection.Problem ?? system.EditorProblem ?? "Horizontal building is unavailable.");
        string location = Landmark(choice.Site);
        if (site.Body.GetLocation(location) == null)
            throw new InvalidOperationException("The selected launch location is unavailable.");
        var designs = system.Contracts.Find<IRoverDesignService>();
        if (choice.Source == BuildSource.ReadyMadeRover && designs == null) throw new InvalidOperationException("Ready-made rovers are unavailable.");
        if (choice.ShowRoverSetup && designs == null) throw new InvalidOperationException("Rover setup is unavailable.");

        SiteCamera.Release();
        Program.MainViewport.SetCameraMode(CameraMode.Orbit);
        var opener = Program.ControlledVehicle is KittenEva kitten && KittenVisits.AtSite(kitten, site, out _) ? kitten : null;
        OpenNew(location, opener, site);
        BuildDirection.Horizontal = horizontal;
        if (choice.ShowRoverSetup) designs!.OpenSetup();
        if (choice.Source == BuildSource.ReadyMadeRover)
        {
            if (!designs!.TryLoad(choice.Design!, out string result)) throw new InvalidOperationException(result);
            return result;
        }
        if (choice.Source == BuildSource.SavedDesign && !VehicleSaves.IsOpen) VehicleSaves.Toggle();
        return horizontal ? "Building a rover horizontally." : "Building a rocket vertically.";
    }

    internal static string Landmark(BuildSite site) => site switch
    {
        BuildSite.Shed => LaunchComplexSystem.VabLandmark,
        BuildSite.LaunchPad => LaunchComplexSystem.PadLandmark,
        BuildSite.ProvingGrounds => LaunchComplexSystem.ProvingLandmark,
        _ => throw new ArgumentOutOfRangeException(nameof(site)),
    };

    private static void CheckEditor(LaunchComplexSystem system)
    {
        if (!Installed) throw new InvalidOperationException("The editor visit is off: " + system.LaunchProblem);
        if (Program.IsEditorOpen) throw new InvalidOperationException("The vehicle editor is open already.");
    }

    private static void OpenNew(string location, KittenEva? opener, SiteFrame site)
    {
        string before = VehicleEditor.StartingLocation;
        var controlled = Program.ControlledVehicle is { IsDisposed: false } live ? live : null;
        VehicleEditor.StartingLocation = location;
        try
        {
            // The native editor prefers the controlled vehicle's parent. Fall back to the home body for a remote craft.
            if (controlled == null || !ReferenceEquals(controlled.Parent, site.Body))
                Program.ControlledVehicle = null;
            Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
        }
        catch
        {
            Program.ControlledVehicle = controlled;
            throw;
        }
        finally
        {
            VehicleEditor.StartingLocation = before;
        }
        Program.ControlledVehicle = null;
        Program.EditorFlag = true;
        _opener = opener;
        _session = Program.Editor;
        _sessionRoster = Universe.KittenRoster;
    }

    /// <summary>Gives control to the launched craft (the window's button).</summary>
    public static string SwitchToLaunched()
    {
        if (Program.IsEditorOpen) throw new InvalidOperationException("Leave the vehicle editor first.");
        if (Launched is not { IsDisposed: false } craft) throw new InvalidOperationException("No craft was launched from the editor.");
        KittenVisits.Focus(craft);
        return $"Controlling {craft.Id}.";
    }

    private static void AfterDispose(VehicleEditor __instance)
    {
        try
        {
            if (!ReferenceEquals(__instance, _session)) return;
            var opener = _opener;
            var roster = _sessionRoster;
            _opener = null;
            _session = null;
            _sessionRoster = null;
            if (!ReferenceEquals(roster, Universe.KittenRoster)) return;
            if (__instance.LaunchNewVehicle && __instance.ExistingVehicle is { IsDisposed: false } launched)
            {
                _launched = launched;
                _launchRoster = roster;
            }
            if (opener is not { IsDisposed: false } || !ReferenceEquals(opener.System, Universe.CurrentSystem)) return;
            KittenVisits.Focus(opener);
        }
        catch (Exception ex)
        {
            Console.WriteLine("pre-game: launch-complex: giving control back after the editor failed: " + ex.Message);
        }
    }
}
