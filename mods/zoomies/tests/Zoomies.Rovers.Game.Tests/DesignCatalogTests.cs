namespace MeowSci.Zoomies.Rovers.Game.Tests;

internal static class DesignCatalogTests
{
    public static readonly (string, Action)[] All =
    [
        ("Design catalog: separate roots combine in name order and unregister cleanly", CombinedRoots),
        ("Design catalog: duplicate names rejected atomically", DuplicateNames),
        ("Design catalog: unregistered paths and relative roots refused", RegisteredPathsOnly),
    ];

    private static void CombinedRoots()
    {
        string mods = ModsRoot();
        var catalog = new DesignCatalog();
        using var own = catalog.Register(Path.Combine(mods, "zoomies", "assets", "Vehicles"));
        Check.Equal(7, catalog.Names.Count, "standalone designs");
        string temporary = Path.Combine(Path.GetTempPath(), "zoomies-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(temporary);
        try
        {
            foreach (string name in new[] { "ContributorOne", "ContributorTwo", "ContributorThree" })
            {
                string design = Path.Combine(temporary, name);
                Directory.CreateDirectory(design);
                File.WriteAllText(Path.Combine(design, "vehicle.xml"), "<vehicle/>");
            }
            int version = catalog.Version;
            using var contributed = catalog.Register(temporary);
            Check.Equal(10, catalog.Names.Count, "combined designs");
            Check.True(catalog.Version > version, "registration invalidates missing-part cache");
            Check.True(catalog.Names.SequenceEqual(catalog.Names.Order(StringComparer.Ordinal)), "designs sorted");
            Check.Equal(Path.Combine(temporary, "ContributorOne"), catalog.Find("ContributorOne"), "design resolves to contributor");
            version = catalog.Version;
            contributed.Dispose();
            Check.Equal(7, catalog.Names.Count, "remove contribution");
            Check.True(catalog.Find("ContributorOne") == null && catalog.Version > version, "removed name and cache invalidation");
        }
        finally { Directory.Delete(temporary, true); }
    }

    private static void DuplicateNames()
    {
        var catalog = new DesignCatalog();
        using var own = catalog.Register(Path.Combine(ModsRoot(), "zoomies", "assets", "Vehicles"));
        string temporary = Path.Combine(Path.GetTempPath(), "zoomies-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(temporary);
        try
        {
            foreach (string name in new[] { "Extra", "Scout" })
            {
                string design = Path.Combine(temporary, name);
                Directory.CreateDirectory(design);
                File.WriteAllText(Path.Combine(design, "vehicle.xml"), "<vehicle/>");
            }
            int version = catalog.Version;
            bool rejected = false;
            try { using var duplicate = catalog.Register(temporary); }
            catch (InvalidOperationException) { rejected = true; }
            Check.True(rejected, "duplicate design name must be rejected");
            Check.Equal(version, catalog.Version, "failed registration does not alter version");
            Check.Equal(7, catalog.Names.Count, "failed registration does not add unrelated designs");
        }
        finally { Directory.Delete(temporary, true); }
    }

    private static void RegisteredPathsOnly()
    {
        var catalog = new DesignCatalog();
        using var own = catalog.Register(Path.Combine(ModsRoot(), "zoomies", "assets", "Vehicles"));
        Check.True(catalog.Find("../Scout") == null && catalog.Find("GolfCart") == null, "unregistered paths not resolved");
        bool rejected = false;
        try { using var relative = catalog.Register("Vehicles"); }
        catch (ArgumentException) { rejected = true; }
        Check.True(rejected, "relative roots rejected");
    }

    private static string ModsRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "zoomies", "Zoomies.csproj"))) return dir.FullName;
        throw new DirectoryNotFoundException("mods/");
    }
}
