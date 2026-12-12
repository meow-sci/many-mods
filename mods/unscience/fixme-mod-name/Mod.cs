using System;
using Brutal.ImGuiApi;
using StarMap.API;
using MeowSci.FixmeModNameLib;
using MeowSci.KsaAbstractions;

namespace MeowSci.FixmeModName;

[StarMapMod]
public class Mod
{
  public bool ImmediateUnload => false;

  private bool _isInitialized = false;
  private bool _isDisposed = false;
  private bool _windowVisible = false;
  private readonly FixmeModNameSubmod _submod = new();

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
    }
    catch (Exception ex)
    {
      Console.WriteLine($"fixme-mod-name: Error during initialization: {ex.Message}");
    }
  }

  [StarMapBeforeGui]
  public void OnBeforeUi(double dt)
  {
    if (_isInitialized && !_isDisposed) _submod.Update(dt);
  }

  [StarMapAfterGui]
  public void OnAfterUi(double dt)
  {
    try
    {
      if (!_isInitialized || _isDisposed) return;

      if (ImGui.IsKeyPressed(ImGuiKey.F11))
        _windowVisible = !_windowVisible;

      SubmodWindow.Render(_submod, ref _windowVisible);
    }
    catch (Exception ex)
    {
      Console.WriteLine($"fixme-mod-name: Error in OnAfterUi: {ex.Message}");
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
      Console.WriteLine($"fixme-mod-name: Error during unload: {ex.Message}");
    }
  }
}
