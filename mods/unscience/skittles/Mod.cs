using System;
using Brutal.ImGuiApi;
using StarMap.API;
using MeowSci.SkittlesLib;
using MeowSci.KsaAbstractions;

namespace MeowSci.Skittles;

[StarMapMod]
public class Mod
{
    public bool ImmediateUnload => false;

    private bool _isInitialized;
    private bool _isDisposed;
    private bool _windowVisible;
    private SkittlesSubmod _submod = null!;

    [StarMapImmediateLoad]
    public void OnImmediateLoad() { }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            _submod = new SkittlesSubmod();
            Patcher.Patch();
            _submod.Initialize();
            _isInitialized = true;
            Console.WriteLine("skittles: Initialized successfully");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"skittles: Error during initialization: {ex.Message}");
        }
    }

    [StarMapBeforeGui]
    public void OnBeforeUi(double dt) { }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try
        {
            if (!_isInitialized || _isDisposed) return;
            if (ImGui.IsKeyPressed(ImGuiKey.F11)) _windowVisible = !_windowVisible;
            SubmodWindow.Render(_submod, ref _windowVisible);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"skittles: Error in OnAfterUi: {ex.Message}");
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
        }
        catch (Exception ex)
        {
            Console.WriteLine($"skittles: Error during unload: {ex.Message}");
        }
    }
}
