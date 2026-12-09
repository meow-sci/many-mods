using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.Influenced.Ui;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Everything Influenced runs: the brands on disk, the settings, the logos on vessels, place mode,
/// auto-branding at launch and the window. Created once all mods are loaded; game thread only.
/// </summary>
internal sealed class InfluencedRuntime : IDisposable
{
    /// <summary>Frames to wait after a launch before branding, so the new vessel's parts have transforms and meshes.</summary>
    private const int LaunchSettleFrames = 3;

    private readonly List<(string VehicleId, int Frames)> _pendingLaunches = new();
    private InfluencedSettings _settings;

    /// <param name="dataDirectory">The player's data folder (<see cref="DefaultDataDirectory"/>).</param>
    /// <param name="shippedBrands">The mod's own <c>brands</c> folder (<see cref="ShippedBrandsDirectory"/>), or null.</param>
    public InfluencedRuntime(string dataDirectory, string? shippedBrands = null)
    {
        DataDirectory = dataDirectory;
        Directory.CreateDirectory(dataDirectory);
        _settings = InfluencedSettings.Load(SettingsPath, out var error);
        if (error != null)
            Console.WriteLine($"influenced: {error}");
        Brands = new BrandStore(Path.Combine(dataDirectory, "brands"));
        Brands.Refresh();
        if (shippedBrands != null && BuiltInBrands.Install(shippedBrands, Brands, _settings.InstalledBuiltInBrands) is
                { Count: > 0 } installed)
        {
            Console.WriteLine($"influenced: installed built-in brand(s): {string.Join(", ", installed)}");
            SaveSettings();
        }
        if (Brands.Find(_settings.CurrentBrand) == null && Brands.Brands.Count > 0)
            _settings.CurrentBrand = Brands.Brands[0].Name;
        Layer = new BrandingLayer(Brands.Root, ImageCacheDirectory)
        {
            FindBrandImage = (brand, file) => Brands.Find(brand) is { } found
                ? found.Logos.FirstOrDefault(l => string.Equals(l.FileName, file, StringComparison.OrdinalIgnoreCase))?.Path
                : null,
        };
        Placement = new PlacementMode(Layer, () => _settings);
        Thumbnails = new ThumbnailCache();
        Window = new MainWindow(this);
        Placement.Ended += status => Window.OnPlacementEnded(status);
        Placement.Placed += _ => SaveSettings();
        LaunchHooks.Launched += OnLaunched;
        LaunchHooks.CreatingVehicle += OnCreatingVehicle;
        LaunchHooks.EditorClosed += Layer.OnEditorClosed;
        DesignHooks.Saved += Layer.OnDesignSaved;
        DesignHooks.Loaded += Layer.OnDesignLoaded;
        SaveHooks.Written += Layer.OnGameSaved;
        SaveHooks.Loaded += Layer.OnGameLoaded;
        SaveHooks.WorldReplaced += OnWorldReplaced;
        InputHooks.IsPlacing = () => Placement.Active;
        InputHooks.OnPlacementKey = Placement.OnKey;
        InputHooks.OnCancel = () => Placement.Cancel();
    }

    /// <summary>The mod's data folder: settings.json, brands/. Placed logos are stored with each game save.</summary>
    public string DataDirectory { get; }

    public string SettingsPath => Path.Combine(DataDirectory, "settings.json");

    /// <summary>Where logo images are kept once built (BC7 with mips, every GIF frame): rebuilt when missing.</summary>
    public string ImageCacheDirectory => Path.Combine(DataDirectory, "cache", "images");

    public InfluencedSettings Settings => _settings;
    public BrandStore Brands { get; }
    public BrandingLayer Layer { get; }
    public PlacementMode Placement { get; }
    public ThumbnailCache Thumbnails { get; }
    public MainWindow Window { get; }

    /// <summary>The last auto-brand result, for the window and the test harness.</summary>
    public string LastAutoBrand { get; private set; } = "";

    /// <summary>
    /// Default location: <c>influenced</c> in the game's user-data folder (Documents/My Games/Kitten Space Agency).
    /// Asks the game rather than building the path, because StarMap's <c>-InstancePath</c> moves that folder
    /// (the test harness runs every game in an instance folder of its own).
    /// </summary>
    public static string DefaultDataDirectory() => Path.Combine(Constants.DocumentsFolderPath, "influenced");

    /// <summary>The brands shipped beside the mod's DLL.</summary>
    public static string ShippedBrandsDirectory()
        => Path.Combine(Path.GetDirectoryName(typeof(InfluencedRuntime).Assembly.Location) ?? AppContext.BaseDirectory,
            "brands");

    public void SaveSettings()
    {
        try { _settings.Save(SettingsPath); }
        catch (Exception ex) { Console.WriteLine($"influenced: saving settings failed: {ex.Message}"); }
    }

    /// <summary>Before the scene renders: launches, the place-mode preview, then every logo's matrices.</summary>
    public void Update(double dt)
    {
        using var zone = InfluencedProfiler.Cpu(CpuRow.Frame);
        Thumbnails.Tick();
        ProcessLaunches();
        Placement.UpdatePreview();
        Placement.HandleInput();
        using (InfluencedProfiler.Cpu(CpuRow.Logos))
            Layer.Update(dt);
    }

    /// <summary>The UI pass (only while the game's interface is shown): the window.</summary>
    public void DrawUi()
    {
        using var zone = InfluencedProfiler.Cpu(CpuRow.Window);
        Window.Draw();
    }

    /// <summary>Brands <paramref name="vehicle"/> with the current brand at <paramref name="level"/> (or the setting).</summary>
    public int AutoBrand(Vehicle vehicle, Brand? brand = null, BrandingLevel? level = null)
        => AutoBrand(BrandTarget.Of(vehicle), brand, level);

    /// <summary>Brands <paramref name="target"/> (a vessel, or the editor's craft) like <see cref="AutoBrand(Vehicle, Brand?, BrandingLevel?)"/>.</summary>
    /// <param name="seed">The layout's random seed (tests); null for a fresh one.</param>
    public int AutoBrand(BrandTarget target, Brand? brand = null, BrandingLevel? level = null, int? seed = null)
    {
        brand ??= Brands.Find(_settings.CurrentBrand);
        if (brand == null)
        {
            LastAutoBrand = "No brand chosen: create one and set it as the current brand.";
            return 0;
        }
        var count = AutoBrander.Apply(Layer, target, brand, level ?? _settings.AutoApplyLevel, seed ?? Random.Shared.Next(),
            out var message);
        LastAutoBrand = message;
        return count;
    }

    /// <summary>The brand target the window and agent commands act on: the editor's craft while it is open.</summary>
    public static BrandTarget? EditorTarget()
        => Program.EditorFlag && Program.Editor is { } editor ? BrandTarget.Of(editor) : null;

    private void OnWorldReplaced()
    {
        Placement.Cancel("Placing ended: the game loaded another world.");
        _pendingLaunches.Clear();
        Layer.OnWorldReplaced();
    }

    private void OnCreatingVehicle(string vehicleId, Part? root) => Layer.OnVehicleCreated(vehicleId, root);

    private void OnLaunched(Vehicle vehicle)
    {
        // A design saved with logos launches wearing them; auto apply is for craft without any.
        if (Layer.TakeDesignLaunch(vehicle.Id))
        {
            LastAutoBrand = Layer.LastDesignEvent;
            return;
        }
        if (!_settings.AutoApplyEnabled)
            return;
        Console.WriteLine($"influenced: {vehicle.Id} launched; branding it in {LaunchSettleFrames} frames");
        _pendingLaunches.Add((vehicle.Id, LaunchSettleFrames));
    }

    private void ProcessLaunches()
    {
        for (var i = _pendingLaunches.Count - 1; i >= 0; i--)
        {
            var (id, frames) = _pendingLaunches[i];
            if (--frames > 0)
            {
                _pendingLaunches[i] = (id, frames);
                continue;
            }
            _pendingLaunches.RemoveAt(i);
            if (Universe.CurrentSystem?.Get(id) is Vehicle { IsDisposed: false } vehicle && !Program.EditorFlag)
                AutoBrand(vehicle);
        }
    }

    public void Dispose()
    {
        LaunchHooks.Launched -= OnLaunched;
        LaunchHooks.CreatingVehicle -= OnCreatingVehicle;
        LaunchHooks.EditorClosed -= Layer.OnEditorClosed;
        DesignHooks.Saved -= Layer.OnDesignSaved;
        DesignHooks.Loaded -= Layer.OnDesignLoaded;
        SaveHooks.Written -= Layer.OnGameSaved;
        SaveHooks.Loaded -= Layer.OnGameLoaded;
        SaveHooks.WorldReplaced -= OnWorldReplaced;
        InputHooks.IsPlacing = null;
        InputHooks.OnPlacementKey = null;
        InputHooks.OnCancel = null;
        Placement.Cancel();
        SaveSettings();
        // The layer waits for the device to go idle; thumbnails are freed after that.
        Layer.Dispose();
        Thumbnails.Dispose();
    }
}
