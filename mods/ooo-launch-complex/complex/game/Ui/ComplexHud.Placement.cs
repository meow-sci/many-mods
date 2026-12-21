using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class ComplexHud
{
    private static ComplexHudPreferences? _preferences;

    internal static string PlacementSettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "ooo-launch-complex", "complex-hud.json");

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
        KittenHud.ResetPlacement();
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
        var corner = Placement.FloatingButtonShown
            ? KeepLauncherClear(Corner, Size, LauncherCentre - LauncherSize / 2, .35f * ImGui.GetFontSize(), viewport) : Corner;
        Placement.Panel = CaptureCorner(corner, Size, viewport, Placement.Panel);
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
        if (Placement.FloatingButtonShown) corner = KeepLauncherClear(corner, size, icon, gap, viewport);
        Placement.Panel = CaptureCorner(corner, size, viewport, Placement.Panel);
        Placement.QuickSwitchShown = !shown;
        SavePlacement();
    }

    private static bool OverlapsLauncher(float2 corner, float2 size, float2 icon) =>
        corner.X < icon.X + LauncherSize.X && corner.X + size.X > icon.X
        && corner.Y < icon.Y + LauncherSize.Y && corner.Y + size.Y > icon.Y;

    /// <summary>Move an overlapping panel just far enough to clear the launcher, whenever it fits in the work area.</summary>
    private static float2 KeepLauncherClear(float2 corner, float2 size, float2 icon, float gap, ImGuiViewportPtr viewport)
    {
        if (!OverlapsLauncher(corner, size, icon)) return corner;
        var min = viewport.WorkPos - viewport.Pos;
        var max = min + viewport.WorkSize - size;
        Span<float2> candidates = stackalloc float2[4]
        {
            new(icon.X - gap - size.X, corner.Y), new(icon.X + LauncherSize.X + gap, corner.Y),
            new(corner.X, icon.Y - gap - size.Y), new(corner.X, icon.Y + LauncherSize.Y + gap)
        };
        var best = corner;
        float nearest = float.PositiveInfinity;
        foreach (float2 candidate in candidates)
        {
            if (candidate.X < min.X || candidate.X > max.X || candidate.Y < min.Y || candidate.Y > max.Y) continue;
            float distance = MathF.Abs(candidate.X - corner.X) + MathF.Abs(candidate.Y - corner.Y);
            if (distance >= nearest) continue;
            best = candidate;
            nearest = distance;
        }
        return best;
    }

    internal static void SavePlacement()
    {
        try { Placement.Save(PlacementSettingsPath); }
        catch (Exception ex) { Console.WriteLine("ooo-launch-complex: launch-complex: could not save HUD placement: " + ex.Message); }
    }
}
