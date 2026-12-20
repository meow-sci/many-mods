namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>Map bounds, physical Shed clearance and destination groups, independent of the game's actors.</summary>
public static class HudNavigation
{
    // Include takeoffs and the tallest craft around the facilities, without showing flybys or traffic elsewhere.
    public static bool SpacecraftAtComplex(SiteLayout layout, double x, double y, double z)
    {
        double east = x - layout.Flatten.Centre.X, north = y - layout.Flatten.Centre.Y;
        return east * east + north * north <= layout.Flatten.Radius * layout.Flatten.Radius
            && z >= -10 && z <= Math.Max(250, layout.Vab.TopZ + 100);
    }

    public static bool PlatformOverlapsShed(SiteLayout layout, double x, double y)
    {
        double east = x - layout.Vab.Centre.X, north = y - layout.Vab.Centre.Y;
        double halfDiagonal = Math.Sqrt(layout.Platform.Length * layout.Platform.Length + layout.Platform.Width * layout.Platform.Width) / 2;
        double clearance = layout.Vab.BaseRadius + halfDiagonal;
        return east * east + north * north <= clearance * clearance;
    }

    public enum Facility { Shed, Pad, Control, Science, AstronautHall, Grounds, Dish, Proving, Engines, Other }

    public static Facility Group(string placeId)
    {
        if (placeId.StartsWith("vab-", StringComparison.Ordinal)) return Facility.Shed;
        if (placeId.StartsWith("engine-stand-", StringComparison.Ordinal)) return Facility.Engines;
        return placeId switch
        {
            "pad" => Facility.Pad,
            "reception" or "mission-control" => Facility.Control,
            "science" => Facility.Science,
            "astronaut-hall" or "crew-quarters" => Facility.AstronautHall,
            "plaza" => Facility.Grounds,
            "dish" => Facility.Dish,
            "proving" => Facility.Proving,
            "engines-bunker" or "engines" => Facility.Engines,
            _ => Facility.Other,
        };
    }
}
