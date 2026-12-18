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
        // Round to the displayed pixel so the normalized divide and multiply cannot move an anchored window by one pixel.
        return new float2(MathF.Round(x), MathF.Round(y));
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

    private static void ToggleQuickSwitchPlacement(ImGuiViewportPtr viewport, float2 icon, float gap, bool shown)
    {
        // The map keeps its top-left pixel position when the right-hand column changes the window width.
        // Capture the new normalized corner so its placement remains correct on a different work area or after restart.
        var size = MapSize + ((shown ? PanelUnits : FullWindowUnits) - MapUnits) * ActionEm;
        var corner = Clamp(Corner, size, viewport);
        if (OverlapsLauncher(corner, size, icon) && !OverlapsLauncher(Corner, Size, icon))
        {
            // If an edge clamp or an expanding column would cover a previously accessible launcher, keep that
            // launcher reachable whenever there is room at either side without disturbing the panel's height.
            var area = viewport.WorkPos - viewport.Pos;
            float left = icon.X - gap - size.X, right = icon.X + LauncherSize.X + gap;
            bool fitsLeft = left >= area.X, fitsRight = right + size.X <= area.X + viewport.WorkSize.X;
            if (fitsLeft && (!fitsRight || MathF.Abs(left - corner.X) <= MathF.Abs(right - corner.X))) corner.X = left;
            else if (fitsRight) corner.X = right;
        }
        Placement.Panel = CaptureCorner(corner, size, viewport, Placement.Panel);
        Placement.QuickSwitchShown = !shown;
        SavePlacement();
    }

    private static bool OverlapsLauncher(float2 corner, float2 size, float2 icon) =>
        corner.X < icon.X + LauncherSize.X && corner.X + size.X > icon.X
        && corner.Y < icon.Y + LauncherSize.Y && corner.Y + size.Y > icon.Y;

    private static void SavePlacement()
    {
        try { Placement.Save(PlacementSettingsPath); }
        catch (Exception ex) { Console.WriteLine("pre-game: launch-complex: could not save HUD placement: " + ex.Message); }
    }
}
