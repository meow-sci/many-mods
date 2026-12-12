using System;
using MeowSci.TheDish.Game;
using MeowSci.TheDish.Ui;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.TheDish;

/// <summary>
/// StarMap entry point: installs the patches that turn the dishes once all mods are loaded, adds the Mods menu entry
/// that opens the window, draws it, and takes everything down on unload. Without the code the part still works as an
/// antenna (assets/TheDish.xml); it just points at the zenith.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string MenuLabel = "The Dish";

    private readonly IModMenuService _menu;
    private IDisposable? _menuItem;
    public bool ImmediateUnload => false;

    public Mod(IModMenuService menu) => _menu = menu;

    internal static DishController? Controller { get; private set; }

    internal static DishWindow? Window { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            var controller = new DishController();
            DishProfiler.Rows.Register();
            Patcher.Patch(controller);
            Controller = controller;
            Window = new DishWindow(controller);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Console.WriteLine($"the-dish: initialization: {ex}");
        }

        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => Window?.Toggle()); }
        catch (Exception ex) { Console.WriteLine($"the-dish: Mods menu: {ex}"); }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try { Window?.Draw(); }
        catch (Exception ex) { Console.WriteLine($"the-dish: UI: {ex}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"the-dish: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        Window = null;
        Controller = null;
        Patcher.Unload();
        DishProfiler.Rows.Unregister();
    }
}
