using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class HudNavigationTests
{
    public static void Local_spacecraft_excludes_high_and_distant_traffic()
    {
        var layout = ModFiles.Layout;
        Check.That(HudNavigation.SpacecraftAtComplex(layout, 0, 0, 8), "craft on LC-1");
        Check.That(HudNavigation.SpacecraftAtComplex(layout, -340, -20, 120), "tall craft at the VAB");
        Check.That(!HudNavigation.SpacecraftAtComplex(layout, 0, 0, 500), "flyby above the site");
        Check.That(!HudNavigation.SpacecraftAtComplex(layout, 1800, 0, 0), "distant surface craft");
        Check.That(!HudNavigation.SpacecraftAtComplex(layout, 0, 0, -100), "craft far below the site");
    }

    public static void Shed_clearance_depends_on_where_the_platform_stands()
    {
        var layout = ModFiles.Layout;
        var rail = new RailPath(layout);
        var run = new PlatformRun(rail.Length, layout.Platform.Speed, layout.Platform.Acceleration);
        run.Go(run.Length);
        var inside = rail.Platform(run.Distance).Position;
        Check.That(HudNavigation.PlatformOverlapsShed(layout, inside.X, inside.Y), "target pad, deck still at VAB");
        run.Advance(45);
        var outside = rail.Platform(run.Distance).Position;
        Check.That(!HudNavigation.PlatformOverlapsShed(layout, outside.X, outside.Y), "deck clear before reaching pad");
        run.Go(0);
        Check.That(!HudNavigation.PlatformOverlapsShed(layout, outside.X, outside.Y), "return target does not put deck in VAB");
    }

    public static void Destination_groups_include_existing_and_extension_places()
    {
        Check.Equal(HudNavigation.Facility.Shed, HudNavigation.Group("vab-deck"), "VAB work deck");
        Check.Equal(HudNavigation.Facility.Control, HudNavigation.Group("mission-control"), "control gallery");
        Check.Equal(HudNavigation.Facility.AstronautHall, HudNavigation.Group("crew-quarters"), "crew quarters");
        Check.Equal(HudNavigation.Facility.Engines, HudNavigation.Group("engine-stand-3"), "engine stand");
        Check.Equal(HudNavigation.Facility.Other, HudNavigation.Group("extension-hut"), "user-supplied location");
    }
}
