using System;
using Brutal.ImGuiApi;
using MeowSci.HotPursuitLib;
using StarMap.API;
using MeowSci.KsaAbstractions;

namespace MeowSci.HotPursuit;

[StarMapMod]
public sealed class Mod
{
    public bool ImmediateUnload => false;

    private HotPursuitSubmod _submod = null!;
    private bool _initialized;
    private bool _disposed;
    private bool _windowVisible;

    [StarMapImmediateLoad]
    public void OnImmediateLoad() { }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            _submod = new HotPursuitSubmod();
            _submod.Initialize();
            Patcher.Patch();
            _initialized = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"hot-pursuit: Error during initialization: {ex.Message}");
        }
    }

    [StarMapBeforeGui]
    public void OnBeforeUi(double dt)
    {
        if (!_initialized || _disposed)
            return;
        try { _submod.Update(dt); }
        catch (Exception ex) { Console.WriteLine($"hot-pursuit: Update error: {ex.Message}"); }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try
        {
            if (!_initialized || _disposed)
                return;
            if (ImGui.IsKeyPressed(ImGuiKey.F11))
                _windowVisible = !_windowVisible;
            SubmodWindow.Render(_submod, ref _windowVisible);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"hot-pursuit: Error in OnAfterUi: {ex.Message}");
        }
    }

    [StarMapUnload]
    public void Unload()
    {
        try
        {
            Patcher.Unload();
            _submod?.Dispose();
            _disposed = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"hot-pursuit: Error during unload: {ex.Message}");
        }
    }
}
