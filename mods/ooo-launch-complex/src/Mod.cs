using System;
using HarmonyLib;
using MeowSci.OutOfOptions.LaunchComplex.Complex;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;
using MeowSci.OutOfOptions.Contracts;
using StarMap.API.Registries;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.OutOfOptions.LaunchComplex;

/// <summary>
/// StarMap entry point: connects the launch complex to the required ground-vehicle service from OutOfOptions.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string HarmonyId = "MeowSci.OutOfOptions.LaunchComplex";

    private const string MenuLabel = "Launch Complex";

    private readonly IModMenuService? _menu;
    private Harmony? _harmony;
    private IDisposable? _menuItem, _quickSwitchItem, _renderDiagnosticsItem;
    private IDisposable? _complexLayoutItem;
    private readonly IModServiceRegistry _services;
    private IOutOfOptionsService? _roverService;

    public Mod(IModMenuService menu, IModServiceRegistry services)
    {
        _menu = menu;
        _services = services;
    }

    public bool ImmediateUnload => false;

    internal static SystemHost? Host { get; private set; }

    internal static bool OutOfOptionsConnected { get; private set; }

    internal static ContractRegistry? Contracts { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    [StarMapBeforeMain]
    public void BeforeMain()
    {
        if (!KSA.ModLibrary.Manifest.Mods.Any(entry => entry.Enabled && entry.Id == "ooo-rovers" && entry.Exists()))
            throw new InvalidOperationException("The launch complex requires Out of Alignment Rovers (ooo-rovers) for its carts and displays.");
        _roverService = _services.Get<IOutOfOptionsService>();
    }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            var contracts = new ContractRegistry();
            IOutOfOptionsService roverService = _roverService ?? throw new InvalidOperationException("Out of Options rover service was not connected.");
            contracts.Offer(roverService.Rovers);
            contracts.Offer(roverService.Designs);
            contracts.Offer(roverService.Clock);
            contracts.Offer(roverService.Cameras);
            Contracts = contracts;
            OutOfOptionsConnected = true;

            _harmony = new Harmony(HarmonyId);
            Host = new SystemHost([new LaunchComplexSystem(contracts, roverService, Log)], Log);
            Host.StartAll();
            try { _menuItem = _menu?.AddModMenuItem(MenuLabel, LaunchComplexSystem.ToggleWindow); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _complexLayoutItem = _menu?.AddModMenuItem("Launch Complex: reset HUD layout", LaunchComplexSystem.ResetHudLayout); }
            catch (Exception ex) { Log($"Mods menu: {ex.Message}"); }
            try { _renderDiagnosticsItem = _menu?.AddModMenuItem("Render Diagnostics", LaunchComplexSystem.ToggleRenderDiagnostics); }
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
            throw;
        }
    }

    [StarMapAfterGui]
    public void AfterGui(double dt)
    {
        try { LaunchComplexSystem.DrawWindow(QuickVesselSwitch.DrawHud, QuickVesselSwitch.Add); }
        catch (Exception ex) { LogOnce("window", ex); }
        try { QuickVesselSwitch.Draw(); }
        catch (Exception ex) { LogOnce(QuickVesselSwitch.Title, ex); }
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
        try { _menuItem?.Dispose(); _quickSwitchItem?.Dispose(); _renderDiagnosticsItem?.Dispose(); }
        catch (Exception ex) { Log($"Mods menu cleanup: {ex.Message}"); }
        _menuItem = _quickSwitchItem = _renderDiagnosticsItem = null;
        try { _complexLayoutItem?.Dispose(); }
        catch (Exception ex) { Log($"Mods menu cleanup: {ex.Message}"); }
        _complexLayoutItem = null;
        try { Host?.StopAll(); }
        catch (Exception ex) { Log($"stop: {ex}"); }
        if (_harmony != null)
        {
            try { QuickVesselSwitch.Remove(_harmony); }
            catch (Exception ex) { Log($"unpatch Quick Vessel Switch: {ex}"); }
        }
        _roverService = null;
        _harmony = null;
        Host = null;
        OutOfOptionsConnected = false;
        Contracts = null;
    }

    private static void Log(string line) => Console.WriteLine("ooo-launch-complex: " + line);
}
