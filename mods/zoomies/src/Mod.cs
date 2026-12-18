using HarmonyLib;
using MeowSci.Zoomies.Contracts;
using MeowSci.Zoomies.Rovers;
using StarMap.API;
using StarMap.API.Registries;
using StarMap.API.Services;

namespace MeowSci.Zoomies;

/// <summary>Owns the ground-vehicle service, clock, patches and UI for this process.</summary>
[StarMapMod]
public sealed class Mod
{
    internal const string HarmonyId = "MeowSci.Zoomies";

    private readonly IModMenuService _menu;
    private readonly IModServiceRegistry _services;
    private readonly List<IDisposable> _menuItems = [];
    private IDisposable? _designs;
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
            RoverPartXml.Apply(new Harmony(RoverPartXml.HarmonyId));
            OpenSeats.Apply(Log);
            Pace = new ClockPace();
            System = new RoverSystem(Pace, new CameraLayout(), Log);
            _designs = System.RegisterDesignRoot(Path.Combine(Path.GetDirectoryName(typeof(Mod).Assembly.Location)!, "Vehicles"));
            _services.RegisterService<IZoomiesService>(System);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Log($"initialization: {ex}");
            Cleanup(OpenSeats.Remove);
            Cleanup(() => new Harmony(RoverPartXml.HarmonyId).UnpatchAll(RoverPartXml.HarmonyId));
            if (_designs != null) Cleanup(_designs.Dispose);
            _designs = null;
            System = null;
            Pace = null;
            throw;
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

        AddMenu("Zoomies: reset rover HUD position", RoverSystem.ResetHudPlace);
        AddMenu("Zoomies: stop all rovers", RoverSystem.StopAllRovers);
        AddMenu("Zoomies: Rovers", RoverSystem.ToggleWindow);
        AddMenu(RoverSystem.TuningWindowTitle, RoverSystem.ToggleTuningWindow);
    }

    private void AddMenu(string label, Action action)
    {
        try { _menuItems.Add(_menu.AddModMenuItem(label, action)); }
        catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
    }

    private bool _windowFailed;

    [StarMapAfterGui]
    public void AfterGui(double dt)
    {
        try { RoverSystem.DrawTuningWindow(); }
        catch (Exception ex)
        {
            if (!_windowFailed) Log($"{RoverSystem.TuningWindowTitle}: {ex}");
            _windowFailed = true;
        }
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
        if (_designs != null) Cleanup(_designs.Dispose);
        _harmony = null;
        _designs = null;
        System = null;
        Pace = null;
    }

    private static void Cleanup(Action action)
    {
        try { action(); }
        catch (Exception ex) { Log($"cleanup: {ex}"); }
    }

    private static void Log(string line) => Console.WriteLine("zoomies: " + line);
}
