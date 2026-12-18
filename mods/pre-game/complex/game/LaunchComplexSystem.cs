using System;
using System.IO;
using HarmonyLib;
using KSA;
using MeowSci.PreGame.Complex.Drawing;
using MeowSci.PreGame.Complex.Physics;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Complex;

/// <summary>
/// The launch complex system (docs/systems/launch-complex.md). Reads the layout and, when there is one, the scene;
/// finds its site on Earth by the LC-1 landmark when a world is loaded; offers <see cref="ILaunchComplexService"/>.
/// Without a scene, a landmark or Earth it idles: nothing drawn, nothing patched, nothing logged per frame.
/// Drawing, collision, the platform and the rest join it in later steps, each undone by <see cref="Stop"/>.
/// </summary>
public sealed class LaunchComplexSystem(IContractRegistry contracts, IClockPace clock, Action<string> log, string? contentFolder = null) : ISystem
{
    public const string EarthId = "Earth";
    public const string PadLandmark = "Meow Space Center LC-1";
    public const string VabLandmark = "Meow Space Center VAB";
    public const string ProvingLandmark = "Jazzy Rover Proving Grounds";
    private const string FormerProvingLandmark = "Meow Space Center Rover Proving Grounds";

    private const string HarmonyId = "MeowSci.PreGame.Complex";

    private ComplexService? _service;
    private Harmony? _harmony;
    private CelestialSystem? _siteSystem;
    private SiteFrame? _site;
    private string _siteReason = "no world loaded";

    public string Id => "launch-complex";

    public string Title => "Launch complex";

    public SystemState State { get; private set; } = SystemState.Stopped;

    public string? Problem { get; private set; }

    /// <summary>The running system, for the harness commands; null while stopped.</summary>
    internal static LaunchComplexSystem? Current { get; private set; }

    internal IClockPace Clock => clock;

    internal IContractRegistry Contracts => contracts;

    internal SiteLayout? Layout { get; private set; }

    internal RailPath? Rail { get; private set; }

    internal PlatformRun? Run { get; private set; }

    /// <summary>Where pieces that ride the platform stand for its rail distance; drawing and collision both ask it.</summary>
    internal MovingPose? Moving { get; private set; }

    internal ParkingBays? Bays { get; private set; }

    /// <summary>The ground station's dish.</summary>
    internal DishControl Dish { get; } = new();

    /// <summary>The contract offered to missions, for the platform's events; null while stopped.</summary>
    internal ComplexService? Service => _service;

    /// <summary>Why the platform cannot roll, the launch locations or the editor visit are off, when a patch failed; null otherwise.</summary>
    internal string? PlatformProblem { get; private set; }

    internal string? LaunchProblem { get; private set; }

    internal string? EditorProblem { get; private set; }

    internal string? SaveProblem { get; private set; }

    /// <summary>The site's models and places; null without scene.json, and then nothing is drawn.</summary>
    internal SceneFile? Scene { get; private set; }

    /// <summary>Why there is no scene, or null.</summary>
    internal string? SceneProblem { get; private set; }

    internal ZoneCuller? Culler { get; private set; }

    internal string ContentFolder { get; } = contentFolder
        ?? Path.Combine(Path.GetDirectoryName(typeof(LaunchComplexSystem).Assembly.Location) ?? ".", "Content");

    /// <summary>Landmarks of ours, which are no stock pads.</summary>
    internal static bool IsOurs(string key) => key is PadLandmark or VabLandmark or ProvingLandmark;

    public void Start()
    {
        // The native new-game settings store the landmark key, even when the start menu is skipped.
        var systemSettings = GameSettings.Current.System;
        if (systemSettings.StartParent == EarthId && systemSettings.StartSituation == FormerProvingLandmark)
            systemSettings.StartSituation = ProvingLandmark;

        Problem = null;
        Exception? layoutError = null;
        try
        {
            string layoutPath = Path.Combine(ContentFolder, "layout.json");
            if (!File.Exists(layoutPath)) throw new FileNotFoundException("the launch complex layout is missing: " + layoutPath);
            Layout = SiteLayout.Load(File.ReadAllText(layoutPath));
            Rail = new RailPath(Layout);
            Run = new PlatformRun(Rail.Length, Layout.Platform.Speed, Layout.Platform.Acceleration);
            Moving = new MovingPose(Rail);
            Bays = new ParkingBays(Layout);
        }
        catch (Exception ex)
        {
            layoutError = ex;
        }

        // First and whatever else fails: the landmarks are XML and load anyway, and without this patch the game stops
        // while it builds the ground clutter (nine pads on Earth, room for six).
        try
        {
            ClutterZones.Install(Layout?.Flatten, log);
        }
        catch (Exception ex)
        {
            Problem = "Launch complex switched off: its ground clutter patch failed (" + ex.Message + "). Switch ground clutter off "
                + "in the graphics settings, or the game cannot load Earth with this mod.";
            State = SystemState.Unavailable;
            log("launch-complex: !!! " + Problem);
            throw;
        }

        if (layoutError != null)
        {
            Problem = "Launch complex switched off: " + layoutError.Message;
            State = SystemState.Unavailable;
            throw layoutError;
        }

        LoadScene();
        StartDrawing();
        StartPhysics();
        StartPlatform();
        _service = new ComplexService(this);
        contracts.Offer<ILaunchComplexService>(_service);
        Current = this;
        State = SystemState.Running;
        log($"launch-complex: rail {Rail!.Length:F1} m, {(Scene == null ? SceneProblem : $"{Scene.Pieces.Count} pieces, {Scene.Places.Count} places")}");
    }

    public void Stop()
    {
        Ui.ComplexHud.Reset();
        Ui.KittenHud.Reset();
        Launch.EditorVisit.Reset();
        SiteViews.Clear();
        Ui.RenderDiagnosticsWindow.Close();
        SiteRenderer.Current = null;
        SiteCamera.Release();
        SiteColliders.Withdraw();
        Platform.PlatformCarrier.Reset();
        _harmony?.UnpatchAll(HarmonyId);
        _harmony = null;
        if (_service != null)
        {
            contracts.Withdraw<ILaunchComplexService>(_service);
            _service = null;
        }
        if (ReferenceEquals(Current, this)) Current = null;
        _site = null;
        _siteSystem = null;
        // A failed start stays Unavailable so the player sees why; only a running system goes back to Stopped.
        if (State == SystemState.Running)
        {
            State = SystemState.Stopped;
            log("launch-complex: stopped");
        }
    }

    /// <summary>
    /// The site on the loaded world: Earth and our LC-1 landmark. Looked up again only when another world is loaded;
    /// a missing piece is logged once per world, never per frame.
    /// </summary>
    internal bool TryGetSite(out SiteFrame site)
    {
        if (!ComplexOptions.Site)
        {
            _site = null;
            _siteSystem = null; // switched on again: looked up afresh
            _siteReason = "switched off in the options";
            SiteObstacle = "The launch complex is switched off.";
            site = null!;
            return false;
        }
        var system = Universe.CurrentSystem;
        if (!ReferenceEquals(system, _siteSystem))
        {
            _siteSystem = system;
            _site = null;
            string before = _siteReason;
            _siteReason = FindSite(system, out _site);
            SiteObstacle = "No launch complex here: " + _siteReason;
            if (_site != null) log($"launch-complex: site at {_site.Latitude:F5}, {_site.Longitude:F5}, paths {_site.OriginHeight:F2} m over the mean radius");
            else if (_siteReason != before) log($"launch-complex: idle, {_siteReason}");
        }
        site = _site!;
        return _site != null;
    }

    /// <summary>One line for the player while there is no site.</summary>
    internal string SiteObstacle { get; private set; } = "No launch complex here: no world loaded";

    /// <summary>Why there is no site, or null when there is one.</summary>
    internal string? SiteReason => _site == null ? _siteReason : null;

    private string FindSite(CelestialSystem? system, out SiteFrame? site)
    {
        site = null;
        if (system == null) return "no world loaded";
        if (system.Get(EarthId) is not Celestial earth) return "no Earth in this solar system";
        if (earth.GetLocation(PadLandmark) is not { } landmark) return $"no landmark \"{PadLandmark}\" on Earth";
        try
        {
            site = SiteFrame.AtLandmark(earth, landmark, Layout!.TerrainZ);
            return "";
        }
        catch (Exception ex)
        {
            return "the site could not be placed: " + ex.Message;
        }
    }

    /// <summary>The drawing features, each alone: one that cannot be patched is off with a line in the log.</summary>
    internal string? DrawingProblem { get; private set; }

    private void StartDrawing()
    {
        _harmony = new Harmony(HarmonyId);
        try
        {
            SiteCamera.Install(_harmony);
        }
        catch (Exception ex)
        {
            log("launch-complex: no site camera for the harness: " + ex.Message);
        }
        if (Scene == null || Culler == null) return;
        try
        {
            SiteRenderer.Install(_harmony);
            SiteRenderer.Current = new SiteRenderer(this, Scene, Culler);
            StaticShader.Install(_harmony);
            SiteShadows.Install(_harmony, Scene);
        }
        catch (Exception ex)
        {
            ComplexOptions.Draw = false;
            DrawingProblem = "drawing off: " + ex.Message;
            log("launch-complex: " + DrawingProblem);
        }
        try { RenderDiagnostics.Install(_harmony); }
        catch (Exception ex) { log("launch-complex: render diagnostic profiler hooks unavailable: " + ex.Message); }
        try { SiteViews.Install(_harmony); }
        catch (Exception ex) { log("launch-complex: camera windows unavailable: " + ex.Message); }
        try { SiteCamera.InstallFlyCapture(_harmony); }
        catch (Exception ex) { log("launch-complex: free-flight capture unavailable: " + ex.Message); }
    }

    /// <summary>Shows or hides the floating launcher (Mods > Launch Complex).</summary>
    public static void ToggleWindow()
    {
        if (Current is { State: SystemState.Running }) Ui.ComplexHud.Toggle();
    }

    public static void ResetHudLayout()
    {
        if (Current is { State: SystemState.Running }) Ui.ComplexHud.ResetLayout();
    }

    public static void ToggleRenderDiagnostics()
    {
        if (Current is { State: SystemState.Running }) Ui.RenderDiagnosticsWindow.Toggle();
    }

    /// <summary>The window, when open and the system runs; called after the game's interface every frame.</summary>
    public static void DrawWindow(Action<float> drawQuickSwitch, Func<Vehicle, bool> addQuickSwitch)
    {
        if (Current is not { State: SystemState.Running } system) return;
        Ui.SiteMenus.Draw(system);
        if (system.TryGetSite(out SiteFrame site)) Launch.KittenVisits.CatchFall(site);
        Ui.ComplexHud.Draw(system, drawQuickSwitch, addQuickSwitch);
        Ui.KittenHud.Draw(system);
        SiteViews.Draw();
        Ui.ComplexWindow.Draw();
        try { Ui.RenderDiagnosticsWindow.Draw(); }
        catch
        {
            Ui.RenderDiagnosticsWindow.Close();
            throw;
        }
    }

    /// <summary>Why kittens do not stand on vehicles, when that patch failed; null otherwise.</summary>
    internal string? KittensOnVehiclesProblem { get; private set; }

    /// <summary>
    /// The site's colliders and, alone, kittens on vehicles. A collision patch that fails makes the whole system
    /// unavailable: a complex one falls through is worse than none (integration.md, "Failure").
    /// </summary>
    private void StartPhysics()
    {
        if (Scene == null) return;
        try
        {
            SitePhysicsPatches.Install(_harmony!);
        }
        catch (Exception ex)
        {
            Problem = "Launch complex switched off: its collision patches failed (" + ex.Message + ").";
            log("launch-complex: !!! " + Problem);
            Stop();
            State = SystemState.Unavailable;
            throw;
        }
        try
        {
            KittensOnVehicles.Install(_harmony!);
        }
        catch (Exception ex)
        {
            ComplexOptions.KittensOnVehicles = false;
            KittensOnVehiclesProblem = "kittens on vehicles off: " + ex.Message;
            log("launch-complex: " + KittensOnVehiclesProblem);
        }
    }

    /// <summary>
    /// The platform, the launch locations and the editor visit, each alone: one whose patch fails is off with a line in
    /// the window and the log (integration.md, "Failure"); the site still stands.
    /// </summary>
    private void StartPlatform()
    {
        if (Scene != null)
            foreach (var piece in Scene.Pieces)
                if (piece.Moves == "dish-bowl")
                {
                    Dish.BowlPivot = new Brutal.Numerics.double3(piece.Pivot.X, piece.Pivot.Y, piece.Pivot.Z);
                    break;
                }
        try
        {
            Platform.PlatformCarrier.Install(_harmony!);
        }
        catch (Exception ex)
        {
            PlatformProblem = "the platform cannot roll: " + ex.Message;
            log("launch-complex: " + PlatformProblem);
        }
        try
        {
            Platform.PlatformEdits.Install(_harmony!);
        }
        catch (Exception ex)
        {
            log("launch-complex: could not enable deck clearance after vehicle editing: " + ex.Message);
        }
        try
        {
            Launch.LaunchLocations.Install(_harmony!);
            Launch.EditorVisit.Install(_harmony!);
        }
        catch (Exception ex)
        {
            LaunchProblem = "launching at the complex is not looked after: " + ex.Message;
            log("launch-complex: " + LaunchProblem);
        }
        try
        {
            Editor.VabRoom.Install(_harmony!);
        }
        catch (Exception ex)
        {
            ComplexOptions.EditorRoom = false;
            EditorProblem = "the vehicle editor keeps the game's own room: " + ex.Message;
            log("launch-complex: " + EditorProblem);
        }
        try
        {
            ComplexSaves.Install(_harmony!);
        }
        catch (Exception ex)
        {
            SaveProblem = "the launch complex is not saved with the game: " + ex.Message;
            log("launch-complex: " + SaveProblem);
        }
        try
        {
            Carts.CartFleet.Install(_harmony!);
        }
        catch (Exception ex)
        {
            CartProblem = "no \"Drive\" in a cart's menu (the board key still works): " + ex.Message;
            log("launch-complex: " + CartProblem);
        }
        try
        {
            Editor.BuildDirection.Install(_harmony!);
        }
        catch (Exception ex)
        {
            EditorProblem = (EditorProblem == null ? "" : EditorProblem + "; ") + "no horizontal building: " + ex.Message;
            log("launch-complex: " + EditorProblem);
        }
    }

    /// <summary>Why carts lack something, when a patch failed; null otherwise.</summary>
    internal string? CartProblem { get; private set; }

    /// <summary>The platform at the pad (rail distance at its end).</summary>
    internal bool PlatformAtPad => Run != null && Rail != null && Run.Distance >= Rail.Length;

    /// <summary>What other mods' ComplexScenes/*.json added or why one was skipped, one line each (window, harness).</summary>
    internal System.Collections.Generic.List<string> Extensions { get; } = [];

    /// <summary>
    /// ComplexScenes/*.json of every enabled mod, in load order, added to the site in our schema (docs/complex/integration.md,
    /// "Extending with data"). A broken or clashing file is logged with its mod and name and skipped; the site loads anyway.
    /// </summary>
    private SceneFile MergeExtensions(SceneFile scene)
    {
        Extensions.Clear();
        foreach (var (mod, folder) in ModFolders.Enabled())
        {
            string dir = Path.Combine(folder, "ComplexScenes");
            if (!Directory.Exists(dir)) continue;
            string[] files = Directory.GetFiles(dir, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                string name = $"{mod}/ComplexScenes/{Path.GetFileName(file)}";
                try
                {
                    var extra = SceneFile.Load(File.ReadAllText(file), name);
                    scene = scene.Merge(extra, name);
                    string line = $"{name}: {extra.Pieces.Count} pieces, {extra.Props.Count} props, {extra.Lights.Count} lights, "
                        + $"{extra.Colliders.Count} colliders, {extra.Interactables.Count} interactables, {extra.Places.Count} places, {extra.Carts.Count} carts";
                    Extensions.Add(line);
                    log("launch-complex: added " + line);
                }
                catch (Exception ex)
                {
                    string line = $"{name} skipped: {ex.Message}";
                    Extensions.Add(line);
                    log("launch-complex: " + line);
                }
            }
        }
        return scene;
    }

    private void LoadScene()
    {
        Scene = null;
        Culler = null;
        string path = Path.Combine(ContentFolder, "scene.json");
        if (!File.Exists(path))
        {
            SceneProblem = "no scene.json: nothing to draw";
            return;
        }
        try
        {
            var scene = SceneFile.Load(File.ReadAllText(path));
            string actions = Path.Combine(ContentFolder, "scene-actions.json");
            if (File.Exists(actions)) scene = scene.Merge(SceneFile.Load(File.ReadAllText(actions), "scene-actions.json"), "scene-actions.json");
            Scene = MergeExtensions(scene);
            Culler = new ZoneCuller(Scene);
            SceneProblem = null;
        }
        catch (Exception ex)
        {
            // A bad scene costs the drawing, not the system: the layout, the platform and the contract still work.
            SceneProblem = ex.Message;
            log("launch-complex: " + ex.Message);
        }
    }
}
