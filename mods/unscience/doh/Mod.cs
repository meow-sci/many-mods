using System;
using Brutal.ImGuiApi;
using StarMap.API;
using MeowSci.DohLib;
using MeowSci.KsaAbstractions;

namespace MeowSci.Doh;

[StarMapMod]
public class Mod
{
    public bool ImmediateUnload => false;

    private bool _isInitialized;
    private bool _isDisposed;
    private bool _windowVisible;

    private readonly DohSubmod _submod = new();

    [StarMapImmediateLoad]
    public void OnImmediateLoad() { }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            Patcher.Patch();
            _submod.Initialize();
            _isInitialized = true;
            Console.WriteLine("doh: Initialized");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"doh: Error during initialization: {ex.Message}");
        }
    }

    [StarMapBeforeGui]
    public void OnBeforeUi(double dt)
    {
        try
        {
            if (_isInitialized && !_isDisposed)
                _submod.Update(dt);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"doh: Error in OnBeforeUi: {ex.Message}");
        }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try
        {
            if (!_isInitialized || _isDisposed) return;

            if (ImGui.IsKeyPressed(ImGuiKey.F8))
                _windowVisible = !_windowVisible;

            SubmodWindow.Render(_submod, ref _windowVisible);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"doh: Error in OnAfterUi: {ex.Message}");
        }
    }

    [StarMapUnload]
    public void Unload()
    {
        try
        {
            _submod.Dispose();
            Patcher.Unload();
            _isDisposed = true;
            Console.WriteLine("doh: Unloaded");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"doh: Error during unload: {ex.Message}");
        }
    }
}
