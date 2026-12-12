using System;
using Brutal.ImGuiApi;
using StarMap.API;
using MeowSci.CameraControllerOverrideLib;
using MeowSci.KsaAbstractions;

namespace MeowSci.CameraControllerOverride;

[StarMapMod]
public class Mod
{
    public bool ImmediateUnload => false;

    private bool _isInitialized;
    private bool _isDisposed;
    private bool _windowVisible;
    private CameraControllerOverrideSubmod _submod = null!;

    [StarMapImmediateLoad]
    public void OnImmediateLoad() { }

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            _submod = new CameraControllerOverrideSubmod();
            _submod.Initialize();
            Patcher.Patch(_submod.SequencePlayer);
            _isInitialized = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"camera-controller-override: Error during initialization: {ex.Message}");
        }
    }

    [StarMapBeforeGui]
    public void OnBeforeUi(double dt)
    {
        if (!_isInitialized || _isDisposed) return;
        _submod.Update(dt);
    }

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
            Console.WriteLine($"camera-controller-override: Error in OnAfterUi: {ex.Message}");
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
            Console.WriteLine($"camera-controller-override: Error during unload: {ex.Message}");
        }
    }
}
