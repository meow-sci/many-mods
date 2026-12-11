using System;
using MeowSci.WingWalker.Ui;
using MeowSci.WingWalkerLib;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.WingWalker;

/// <summary>
/// Standalone StarMap entry point. Does what the unscience host did for the Wing Walker submod:
/// initializes it, applies its Harmony patches (plus the shared hotkey guard) once all mods are loaded,
/// ticks it every frame, shows its information window (console style, <see cref="InfoWindow"/>) and removes
/// everything on unload. The window opens from StarMap's Mods menu (unscience keeps F11 for its own toolbox window).
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string MenuLabel = "Wing Walker: Info";

    private readonly WingWalkerSubmod _submod = new();
    private readonly IModMenuService _menu;
    private IDisposable? _menuItem;
    private bool _initialized;
    public bool ImmediateUnload => false;

    /// <summary>The information window, for the harness's wingwalker.window; null before the mod is built.</summary>
    internal static InfoWindow? Window { get; private set; }

    public Mod(IModMenuService menu)
    {
        _menu = menu;
        Window = new InfoWindow(_submod);
    }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            _submod.Initialize();
            Patcher.Patch();
            _initialized = true;
            if (Window != null) Window.Initialized = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"wing-walker: initialization: {ex}");
            try { _submod.Dispose(); }
            catch (Exception cleanupEx) { Console.WriteLine($"wing-walker: cleanup: {cleanupEx}"); }
        }

        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => Window?.Toggle()); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: Mods menu: {ex}"); }
    }

    [StarMapBeforeGui]
    public void OnBeforeUi(double dt)
    {
        try { if (_initialized) _submod.Update(dt); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: update: {ex}"); }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try { Window?.Draw(); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: UI: {ex}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        _initialized = false;
        if (Window != null)
        {
            Window.Visible = false;
            Window.Initialized = false;
        }
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        try { _submod.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: cleanup: {ex}"); }
        finally { Patcher.Unload(); }
    }
}
