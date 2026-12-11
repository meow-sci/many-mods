using System;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// StarMap entry point: installs the patches once all mods are loaded, keeps the controller up to date after every
/// frame, draws the Spacecat Spiff window after it and tears everything down on unload. The window opens from the
/// Mods menu.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string MenuLabel = "Spacecat Spiff";

    private readonly IModMenuService _menu;
    private IDisposable? _menuItem;
    private bool _updateFailed;
    public bool ImmediateUnload => false;

    public Mod(IModMenuService menu) => _menu = menu;

    /// <summary>The running controller, or null before startup, after unload or after a failed start.</summary>
    internal static SpiffController? Controller { get; private set; }

    internal static SpiffWindow? Window { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            var controller = new SpiffController();
            controller.Initialize();
            Patcher.Patch();
            Controller = controller;
            Window = new SpiffWindow(controller);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Console.WriteLine($"spacecat-spiff: initialization: {ex}");
        }

        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => Window?.Toggle()); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: Mods menu: {ex}"); }
    }

    /// <summary>Every frame, the UI shown or hidden (F2 hides it, and StarMapBeforeGui with it): load restore, the
    /// switch after the editor closes, the stability assist and the Thug Life slides (real time).</summary>
    [StarMapAfterOnFrame]
    public void OnAfterFrame(double currentPlayerTime, double dtPlayer)
    {
        SpiffThugLife.Instance?.Update();
        try { Controller?.Update(dtPlayer); }
        catch (Exception ex)
        {
            if (!_updateFailed) Console.WriteLine($"spacecat-spiff: update: {ex}");
            _updateFailed = true;
        }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try { Window?.Draw(); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: UI: {ex}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        Window = null;
        try { Controller?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: cleanup: {ex}"); }
        finally
        {
            Controller = null;
            SpiffModeStore.Capturer = null;
            SpiffModeStore.Clear();
            Patcher.Unload();
        }
    }
}
