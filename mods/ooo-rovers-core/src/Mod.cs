using HarmonyLib;
using MeowSci.OutOfOptions.Contracts;
using MeowSci.OutOfOptions.Rovers;
using MeowSci.Vehicles;
using System.Xml.Linq;
using StarMap.API;
using StarMap.API.Registries;
using StarMap.API.Services;

namespace MeowSci.OutOfOptions;

/// <summary>Owns the ground-vehicle service, clock, patches and UI for this process.</summary>
[StarMapMod]
public sealed class Mod
{
    internal const string HarmonyId = "MeowSci.OutOfOptions";

    private readonly IModMenuService _menu;
    private readonly IModServiceRegistry _services;
    private readonly List<IDisposable> _menuItems = [];
    private Harmony? _harmony;

    public Mod(IModMenuService menu, IModServiceRegistry services)
    {
        _menu = menu;
        _services = services;
    }

    public bool ImmediateUnload => false;

    internal static RoverSystem? System { get; private set; }
    internal static ClockPace? Pace { get; private set; }
    internal static string? StartupError { get; private set; }

    [StarMapBeforeMain]
    public void BeforeMain()
    {
        try
        {
            RegisterVehicleTemplates();
            var content = new Harmony(RoverPartXml.HarmonyId);
            RoverPartXml.Apply(content);
            PrebuiltAssets.Apply(content);
            OpenSeats.Apply(Log);
            Pace = new ClockPace();
            System = new RoverSystem(Pace, new CameraLayout(), Log);
            _services.RegisterService<IOutOfOptionsService>(System);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Log($"initialization: {ex}");
            Cleanup(OpenSeats.Remove);
            Cleanup(() => new Harmony(RoverPartXml.HarmonyId).UnpatchAll(RoverPartXml.HarmonyId));
            System = null;
            Pace = null;
            throw;
        }
    }

    // StarMap has prepared the manifest. KSA scans Vehicles before it loads content tags,
    // so the later PrebuiltAssets catalogue cannot populate the native launch list in time.
    private static void RegisterVehicleTemplates()
    {
        foreach (var pack in KSA.ModLibrary.Manifest.Mods)
        {
            if (!pack.Enabled || pack.Core || string.IsNullOrWhiteSpace(pack.Id) ||
                pack.Id is "." or ".." || Path.GetFileName(pack.Id) != pack.Id) continue;
            try
            {
                string root = Path.Combine(KSA.ModLibrary.LocalModsFolderPath, pack.Id);
                string file = Path.Combine(root, "OutOfOptionsPrebuilts.xml");
                if (!File.Exists(file)) continue;
                foreach (var design in XDocument.Load(file).Root!.Elements("OutOfOptionsPrebuilt"))
                {
                    string? id = (string?)design.Attribute("Id");
                    if (!string.IsNullOrWhiteSpace(id) && (string?)design.Attribute("Path") == $"Vehicles/{id}")
                        VehicleRegistrar.RegisterAsset(root, id);
                }
            }
            catch (Exception ex) { Log($"Could not register vehicles for {pack.Id}: {ex.Message}"); }
        }
    }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            _harmony = new Harmony(HarmonyId);
            ClockPacer.Apply(_harmony, Pace!);
            System!.Start();
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Log($"startup: {ex}");
            try { System?.Stop(); }
            catch (Exception stop) { Log($"stop: {stop}"); }
            try { if (_harmony != null) ClockPacer.Remove(_harmony); }
            catch (Exception stop) { Log($"unpatch clock: {stop}"); }
            throw;
        }

        AddMenu("Out of Alignment Rovers", RoverSystem.ToggleWindow);
    }

    private void AddMenu(string label, Action action)
    {
        try { _menuItems.Add(_menu.AddModMenuItem(label, action)); }
        catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        AgentCommands.Reset();
        foreach (var item in _menuItems)
            Cleanup(item.Dispose);
        _menuItems.Clear();
        if (System is { IsRunning: true } system) Cleanup(system.Stop);
        Cleanup(OpenSeats.Remove);
        Cleanup(() => new Harmony(RoverPartXml.HarmonyId).UnpatchAll(RoverPartXml.HarmonyId));
        if (_harmony != null) Cleanup(() => ClockPacer.Remove(_harmony));
        _harmony = null;
        System = null;
        Pace = null;
    }

    private static void Cleanup(Action action)
    {
        try { action(); }
        catch (Exception ex) { Log($"cleanup: {ex}"); }
    }

    private static void Log(string line) => Console.WriteLine("ooo-rovers-core: " + line);
}
