using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.PreGame.Complex.Core;

namespace MeowSci.PreGame.Complex.Ui;

internal static partial class ComplexHud
{
    private static ComplexHudPreferences? _preferences;

    internal static string PlacementSettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "pre-game", "complex-hud.json");

    internal static ComplexHudPreferences Placement
    {
        get
        {
            if (_preferences == null)
            {
                _preferences = ComplexHudPreferences.Load(PlacementSettingsPath);
                Scale = _preferences.Scale;
            }
            return _preferences;
        }
    }

    internal static void ResetLayout()
    {
        Placement.ResetLayout();
        _launcher = _panel = null;
        Scale = 1;
        SavePlacement();
    }

    private static float2 StoredCorner(HudCorner? chosen, float2 fallback, float2 size, ImGuiViewportPtr viewport)
    {
        if (chosen is not { } position) return fallback;
        var area = viewport.WorkPos - viewport.Pos;
        var room = viewport.WorkSize;
        var (x, y) = position.Place(area.X, area.Y, room.X, room.Y, size.X, size.Y);
        return new float2(x, y);
    }

    private static HudCorner CaptureCorner(float2 corner, float2 size, ImGuiViewportPtr viewport, HudCorner? previous)
    {
        var area = viewport.WorkPos - viewport.Pos;
        var room = viewport.WorkSize;
        return HudCorner.From(corner.X, corner.Y, area.X, area.Y, room.X, room.Y, size.X, size.Y, previous);
    }

    private static void FinishLauncherDrag(ImGuiViewportPtr viewport, float2 corner)
    {
        Placement.Launcher = CaptureCorner(corner, LauncherSize, viewport, Placement.Launcher);
        _launcher = null;
        SavePlacement();
    }

    private static void FinishPanelDrag(ImGuiViewportPtr viewport)
    {
        Placement.Panel = CaptureCorner(Corner, Size, viewport, Placement.Panel);
        _panel = null;
        Placement.Scale = Scale;
        SavePlacement();
    }

    private static void SavePlacement()
    {
        try { Placement.Save(PlacementSettingsPath); }
        catch (Exception ex) { Console.WriteLine("pre-game: launch-complex: could not save HUD placement: " + ex.Message); }
    }
}
