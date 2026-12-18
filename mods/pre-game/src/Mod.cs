using System;
using HarmonyLib;
using MeowSci.PreGame.Complex;
using MeowSci.PreGame.Contracts;
using MeowSci.PreGame.Rovers;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.PreGame;

/// <summary>
/// StarMap entry point (docs/overview.md, "Startup"): makes the contract registry and the clock's pace, puts the pace
/// into the game, then starts each system through the <see cref="SystemHost"/>. A system that fails is switched off
/// alone; if the pace cannot be put in, the clock simply stays free.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string HarmonyId = "MeowSci.PreGame";

    private const string MenuLabel = "Launch Complex";

    private readonly IModMenuService? _menu;
    private Harmony? _harmony;
    private IDisposable? _menuItem, _resetItem, _stopItem, _windowItem, _quickSwitchItem, _renderDiagnosticsItem;
    private IDisposable? _roverTuningItem, _complexLayoutItem;

    public Mod(IModMenuService menu) => _menu = menu;

    public bool ImmediateUnload => false;

    internal static SystemHost? Host { get; private set; }

    internal static ClockPace? Pace { get; private set; }

    internal static ContractRegistry? Contracts { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    // Before Main: the game builds its part XML reader while loading content, long before the other hooks, and rover parts
    // (docs/rovers/making-parts.md) must be readable by then.
    [StarMapBeforeMain]
    public void BeforeMain()
    {
        try { RoverPartXml.Apply(new Harmony(RoverPartXml.HarmonyId)); }
        catch (Exception ex)
        {
            new Harmony(RoverPartXml.HarmonyId).UnpatchAll(RoverPartXml.HarmonyId);
            RoverPartXml.Failed("rover part XML could not be read: " + ex.Message);
            Log("rover part XML: " + ex);
        }
    }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            var contracts = new ContractRegistry();
            var pace = new ClockPace();
            contracts.Offer<IClockPace>(pace);
            contracts.Offer(new CameraLayout());
            Contracts = contracts;
            Pace = pace;

            _harmony = new Harmony(HarmonyId);
            try { ClockPacer.Apply(_harmony, pace); }
            catch (Exception ex)
            {
                ClockPacer.Remove(_harmony);
                StartupError = "clock pace: " + ex.Message;
                Log($"clock pace not installed, the clock runs free: {ex.Message}");
            }

            // Open seats stand apart from the systems: a failure is logged once and nothing else changes.
            OpenSeats.Apply(Log);

            Host = new SystemHost([new RoverSystem(contracts, pace, Log), new LaunchComplexSystem(contracts, pace, Log)], Log);
            Host.StartAll();
            try { _menuItem = _menu?.AddModMenuItem(MenuLabel, LaunchComplexSystem.ToggleWindow); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _complexLayoutItem = _menu?.AddModMenuItem("Launch Complex: reset HUD layout", LaunchComplexSystem.ResetHudLayout); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _renderDiagnosticsItem = _menu?.AddModMenuItem("Render Diagnostics", LaunchComplexSystem.ToggleRenderDiagnostics); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _resetItem = _menu?.AddModMenuItem("Pre-game: reset rover HUD position", RoverSystem.ResetHudPlace); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _stopItem = _menu?.AddModMenuItem("Pre-game: stop all rovers", RoverSystem.StopAllRovers); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _windowItem = _menu?.AddModMenuItem("Pre-game: Rovers", RoverSystem.ToggleWindow); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _roverTuningItem = _menu?.AddModMenuItem(RoverSystem.TuningWindowTitle, RoverSystem.ToggleTuningWindow); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try
            {
                QuickVesselSwitch.Apply(_harmony);
                _quickSwitchItem = _menu?.AddModMenuItem(QuickVesselSwitch.Title, QuickVesselSwitch.ToggleWindow);
            }
            catch (Exception ex) { Log($"Quick Vessel Switch: {ex.Message}"); }
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Log($"initialization: {ex}");
        }
    }

    [StarMapAfterGui]
    public void AfterGui(double dt)
    {
        try { LaunchComplexSystem.DrawWindow(QuickVesselSwitch.DrawHud, QuickVesselSwitch.Add); }
        catch (Exception ex) { LogOnce("window", ex); }
        try { QuickVesselSwitch.Draw(); }
        catch (Exception ex) { LogOnce(QuickVesselSwitch.Title, ex); }
        try { RoverSystem.DrawTuningWindow(); }
        catch (Exception ex) { LogOnce(RoverSystem.TuningWindowTitle, ex); }
    }

    private static bool _windowFailed;

    private static void LogOnce(string what, Exception ex)
    {
        if (_windowFailed) return;
        _windowFailed = true;
        Log($"{what}: {ex}");
    }

    [StarMapUnload]
    public void Unload()
    {
        AgentCommands.Reset();
        try { _menuItem?.Dispose(); _resetItem?.Dispose(); _stopItem?.Dispose(); _windowItem?.Dispose(); _quickSwitchItem?.Dispose(); _renderDiagnosticsItem?.Dispose(); }
        catch (Exception ex) { Log($"Mods menu cleanup: {ex.Message}"); }
        _menuItem = _resetItem = _stopItem = _windowItem = _quickSwitchItem = _renderDiagnosticsItem = null;
        try { _roverTuningItem?.Dispose(); _complexLayoutItem?.Dispose(); }
        catch (Exception ex) { Log($"Mods menu cleanup: {ex.Message}"); }
        _roverTuningItem = _complexLayoutItem = null;
        try { OpenSeats.Remove(); }
        catch (Exception ex) { Log($"unpatch open seats: {ex}"); }
        try { Host?.StopAll(); }
        catch (Exception ex) { Log($"stop: {ex}"); }
        if (_harmony != null)
        {
            try { QuickVesselSwitch.Remove(_harmony); }
            catch (Exception ex) { Log($"unpatch Quick Vessel Switch: {ex}"); }
            try { ClockPacer.Remove(_harmony); }
            catch (Exception ex) { Log($"unpatch: {ex}"); }
        }
        try { new Harmony(RoverPartXml.HarmonyId).UnpatchAll(RoverPartXml.HarmonyId); }
        catch (Exception ex) { Log($"unpatch part XML: {ex}"); }
        _harmony = null;
        Host = null;
        Pace = null;
        Contracts = null;
    }

    private static void Log(string line) => Console.WriteLine("pre-game: " + line);
}
