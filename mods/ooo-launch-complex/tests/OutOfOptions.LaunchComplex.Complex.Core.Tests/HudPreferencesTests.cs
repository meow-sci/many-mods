using System;
using System.IO;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class HudPreferencesTests
{
    public static void Hud_corners_follow_free_work_area_and_clamp()
    {
        var corner = HudCorner.From(200, 325, 20, 25, 1000, 900, 400, 300);
        Check.Near(.3, corner.X, 1e-7, "horizontal fraction");
        Check.Near(.5, corner.Y, 1e-7, "vertical fraction");
        var resized = corner.Place(40, 60, 800, 650, 400, 300);
        Check.Near(160, resized.X, 1e-4, "new work area horizontal position");
        Check.Near(235, resized.Y, 1e-4, "new work area vertical position");
        var clamped = HudCorner.From(-20, 9000, 40, 60, 800, 650, 400, 300);
        Check.That(clamped.X == 0 && clamped.Y == 1, "drag outside the view clamps to the edge");
        var tight = HudCorner.From(40, 60, 40, 60, 300, 200, 400, 300, corner);
        Check.Equal(corner, tight, "a window with no free room keeps the old normalized position");
    }

    public static void Hud_preferences_round_trip_and_reset_layout()
    {
        string path = TempPath();
        try
        {
            var defaults = ComplexHudPreferences.Load(path);
            Check.That(defaults.Launcher == null && defaults.Panel == null && defaults.Scale == 1 && !defaults.GuideSeen
                && defaults.QuickSwitchShown && defaults.FloatingButtonShown && defaults.KittenHudShown && defaults.TrenchSmokeEnabled
                && defaults.KittenPanel == null && defaults.KittenScale == 1, "fresh install shows both HUDs");
            defaults.Launcher = new HudCorner(.25f, .4f);
            defaults.Panel = new HudCorner(.55f, .6f);
            defaults.Scale = 1.35f;
            defaults.GuideSeen = true;
            defaults.QuickSwitchShown = false;
            defaults.FloatingButtonShown = false;
            defaults.KittenHudShown = false;
            defaults.TrenchSmokeEnabled = false;
            defaults.KittenPanel = new HudCorner(.1f, .7f);
            defaults.KittenScale = 1.5f;
            defaults.Save(path);
            var restored = ComplexHudPreferences.Load(path);
            Check.Equal(defaults.Launcher, restored.Launcher, "launcher");
            Check.Equal(defaults.Panel, restored.Panel, "panel");
            Check.Near(1.35, restored.Scale, 1e-6, "map scale");
            Check.That(restored.GuideSeen, "guide acknowledgment survives a restart");
            Check.That(!restored.FloatingButtonShown && !restored.QuickSwitchShown, "hidden switch column survives a restart");
            Check.That(!restored.KittenHudShown && restored.KittenPanel == defaults.KittenPanel && restored.KittenScale == 1.5f,
                "kitten visibility, position and scale persist");
            Check.That(!restored.TrenchSmokeEnabled, "disabled flame trench smoke persists across restarts");
            restored.ResetLayout();
            restored.Save(path);
            var reset = ComplexHudPreferences.Load(path);
            Check.That(reset.Launcher == null && reset.Panel == null && reset.Scale == 1 && reset.GuideSeen
                && reset.QuickSwitchShown && reset.KittenPanel == null && reset.KittenScale == 1 && !reset.KittenHudShown
                && !reset.TrenchSmokeEnabled,
                "reset layout restores both HUD placements and preserves visibility and guide preferences");
        }
        finally { File.Delete(path); }
    }

    public static void Hud_preferences_preserve_newer_schema_and_recover_invalid_data()
    {
        string path = TempPath();
        try
        {
            const string future = "{\"schema\":99,\"launcher\":\"future-format\"}";
            File.WriteAllText(path, future);
            var unsupported = ComplexHudPreferences.Load(path);
            Check.That(!unsupported.CanSave && unsupported.Scale == 1 && unsupported.Launcher == null, "unsupported schema uses defaults");
            unsupported.Scale = 1.5f;
            unsupported.Save(path);
            Check.Equal(future, File.ReadAllText(path), "future data untouched even after a layout change");
            File.WriteAllText(path, "{\"schema\":1,\"launcher\":{\"x\":-3,\"y\":8},\"scale\":99}");
            var clamped = ComplexHudPreferences.Load(path);
            Check.That(clamped.CanSave && clamped.Launcher is { X: 0, Y: 1 } && clamped.Scale == 1.8f
                && clamped.QuickSwitchShown && clamped.FloatingButtonShown && clamped.KittenHudShown && clamped.KittenScale == 1
                && clamped.TrenchSmokeEnabled,
                "out-of-range fields clamped, and older files default to showing both HUDs");
            File.WriteAllText(path, "{ broken file");
            var repaired = ComplexHudPreferences.Load(path);
            Check.That(repaired.CanSave && repaired.Launcher == null && repaired.Panel == null && repaired.Scale == 1, "corrupt preferences reset to defaults");
        }
        finally { File.Delete(path); }
    }

    private static string TempPath() => Path.Combine(Path.GetTempPath(), "ooo-launch-complex-complex-hud-" + Guid.NewGuid() + ".json");
}
