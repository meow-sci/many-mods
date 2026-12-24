using System;
using MeowSci.Influenced.Game;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.Influenced;

/// <summary>
/// StarMap entry point: builds the runtime once all mods are loaded, applies the Harmony patches, drives
/// it every frame (logos before the scene renders, the window and place mode in the UI pass) and tears
/// everything down on unload. The window opens from the Mods menu.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string MenuLabel = "Influenced";

    private readonly IModMenuService _menu;
    private IDisposable? _menuItem;
    public bool ImmediateUnload => false;

    public Mod(IModMenuService menu) => _menu = menu;

    /// <summary>The running mod, or null before startup and after unload (or a failed start).</summary>
    internal static InfluencedRuntime? Runtime { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            Runtime = new InfluencedRuntime(InfluencedRuntime.DefaultDataDirectory(),
                InfluencedRuntime.ShippedBrandsDirectory());
            InfluencedProfiler.Rows.Register();
            Patcher.Patch(Runtime, Unload);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Console.WriteLine($"influenced: initialization: {ex}");
            try { Runtime?.Dispose(); }
            catch (Exception cleanup) { Console.WriteLine($"influenced: cleanup: {cleanup}"); }
            Runtime = null;
            Patcher.Unload();
        }

        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => Runtime?.Window.Toggle()); }
        catch (Exception ex) { Console.WriteLine($"influenced: Mods menu: {ex}"); }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try { Runtime?.DrawUi(); }
        catch (Exception ex) { Console.WriteLine($"influenced: UI: {ex}"); }
    }

    /// <summary>Runs twice when the game quits: from <see cref="ShutdownHook"/> while the renderer is still there, then
    /// from StarMap, when nothing is left to do.</summary>
    [StarMapUnload]
    public void Unload()
    {
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"influenced: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        Patcher.Unload();
        InfluencedProfiler.Rows.Unregister();
        try { Runtime?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"influenced: cleanup: {ex}"); }
        Runtime = null;
    }
}
