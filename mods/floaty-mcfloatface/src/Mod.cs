using System;
using MeowSci.FloatyMcFloatface.Game;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.FloatyMcFloatface;

/// <summary>
/// StarMap entry point: builds the runtime once all mods are loaded, applies the Harmony patches, draws the
/// spawner window in the UI pass and tears everything down on unload. The window opens from the Mods menu.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string MenuLabel = "Floaty McFloatface";

    private readonly IModMenuService _menu;
    private IDisposable? _menuItem;
    private bool _updateFailed;
    public bool ImmediateUnload => false;

    public Mod(IModMenuService menu) => _menu = menu;

    /// <summary>The running mod, or null before startup and after unload (or a failed start).</summary>
    internal static FloatyRuntime? Runtime { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            Runtime = new FloatyRuntime();
            Patcher.Patch(Runtime);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            Console.WriteLine($"floaty-mcfloatface: initialization: {ex}");
            try { Runtime?.Dispose(); }
            catch (Exception cleanup) { Console.WriteLine($"floaty-mcfloatface: cleanup: {cleanup}"); }
            Runtime = null;
        }

        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => Runtime?.Window.Toggle()); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: Mods menu: {ex}"); }
    }

    /// <summary>Every frame, the UI shown or hidden: the cabin light and the free camera's checks (the frame after
    /// a change draws it).</summary>
    [StarMapAfterOnFrame]
    public void OnAfterFrame(double currentPlayerTime, double dtPlayer)
    {
        try { Runtime?.Update(); }
        catch (Exception ex)
        {
            // Every frame: log the first failure only.
            if (!_updateFailed) Console.WriteLine($"floaty-mcfloatface: update: {ex}");
            _updateFailed = true;
        }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try { Runtime?.DrawUi(); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: UI: {ex}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        Patcher.Unload(Runtime);
        try { Runtime?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: cleanup: {ex}"); }
        Runtime = null;
    }
}
