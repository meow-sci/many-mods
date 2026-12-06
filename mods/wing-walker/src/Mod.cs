using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.WingWalkerLib;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.WingWalker;

/// <summary>
/// Standalone StarMap entry point. Does what the unscience host did for the Wing Walker submod:
/// initializes it, applies its Harmony patches (plus the shared hotkey guard) once all mods are loaded,
/// ticks it every frame, shows its information panel and removes everything on unload.
/// The panel opens from the shared Mods menu (unscience keeps F11 for its own toolbox window).
/// </summary>
[StarMapMod]
public sealed class Mod
{
    private const string MenuLabel = "Wing Walker: Info";

    private readonly WingWalkerSubmod _submod = new();
    private readonly IModMenuService _menu;
    private IDisposable? _menuItem;
    private bool _initialized;
    private bool _visible;
    public bool ImmediateUnload => false;

    public Mod(IModMenuService menu) => _menu = menu;

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            _submod.Initialize();
            Patcher.Patch();
            _initialized = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"wing-walker: initialization: {ex}");
            try { _submod.Dispose(); }
            catch (Exception cleanupEx) { Console.WriteLine($"wing-walker: cleanup: {cleanupEx}"); }
        }

        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => _visible = !_visible); }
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
        if (!_visible) return;
        try
        {
            ImGui.SetNextWindowSize(new float2(500, 400), ImGuiCond.FirstUseEver);
            bool open = ImGui.Begin("Wing Walker###wing-walker"u8, ref _visible);
            try
            {
                if (!open) return;
                if (_initialized) _submod.RenderContent();
                else ImGui.TextWrapped("Wing Walker failed to start. Check the game log."u8);
            }
            finally { ImGui.End(); }
        }
        catch (Exception ex) { Console.WriteLine($"wing-walker: UI: {ex}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        _initialized = false;
        _visible = false;
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        try { _submod.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"wing-walker: cleanup: {ex}"); }
        finally { Patcher.Unload(); }
    }
}
