using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>A point on the site plan: metres east and north of the pad's centre.</summary>
public readonly record struct SitePoint(double X, double Y);

/// <summary>
/// The flattening decal: flat inside <see cref="FlatRadius"/>, blending back to the natural ground at <see cref="Radius"/>.
/// Ground clutter is kept out to <see cref="ClearRadius"/>, which lies between the two.
/// </summary>
public sealed record FlattenLayout(SitePoint Centre, double Radius, double Smooth, double ClearRadius)
{
    /// <summary>Radius x (1 - smooth), as the game's decal computes its flat core.</summary>
    public double FlatRadius => Radius * (1 - Smooth);
}

/// <summary>The railway's centre line (docs/complex/design.md "Railway and platform"); angles in degrees.</summary>
public sealed record RailLayout(
    double TopZ, double TrackSpacing, double Gauge, double BehindVab, SitePoint Vab, double Axis, double Tangent, SitePoint Pad, double EndX);

public sealed record PlatformLayout(
    double Length, double Width, double Gap, double UndersideZ, double FlameHole, double BogieBack, double BogieFront, double Speed, double Acceleration);

public sealed record DoorLayout(double Azimuth, double Width, double Height);

public sealed record VabGalleryLayout(double Z, double Inner, double Outer, double West);

public sealed record VabLayout(
    SitePoint Centre, double Axis, double BaseRadius, double BulgeRadius, double BulgeZ, double TopZ, DoorLayout Door,
    double CraftMaxHeight, double CraftMaxWidth, VabGalleryLayout Gallery);

public sealed record DomeLayout(string Title, SitePoint Centre, double Radius, double SphereZ, double Axis, double StepsFrom, double StepsTo);

public sealed record StepsLayout(int Count, double Rise, double Tread);

public sealed record PadBayLayout(double West, double East, double Width);

public sealed record PadLayout(
    double Radius, double BermRadius, double TopZ, PadBayLayout Bay, double TrenchWidth, double TrenchEast,
    SitePoint ServiceTower, double ServiceTowerHeight, double LightningRadius, IReadOnlyList<double> LightningAzimuths, double LightningHeight,
    SitePoint Deluge, double DelugeHeight, IReadOnlyList<(SitePoint Centre, double Radius)> Tanks);

public sealed record DishLayout(SitePoint Centre, double ClearRadius, double TowerRadius);

public sealed record ParkingRow(string Id, SitePoint From, double Heading, double Along, int Bays, int Carts);

public sealed record ParkingLayout(double BayWidth, double BayLength, IReadOnlyList<ParkingRow> Rows);

public sealed record PathsLayout(double Width, IReadOnlyList<SitePoint> Loop, IReadOnlyList<IReadOnlyList<SitePoint>> Spurs, IReadOnlyList<SitePoint> Hall);

/// <summary>The two outdoor test areas and their semi-axes on the plan; the rover tracks use the same site coordinates.</summary>
public sealed record TestAreaLayout(SitePoint Centre, SitePoint Semi);

public sealed record ProvingLayout(TestAreaLayout Area, IReadOnlyList<SitePoint> Main, IReadOnlyList<SitePoint> Link,
    IReadOnlyList<SitePoint> Inner, IReadOnlyList<SitePoint> Outer);

/// <summary>
/// Typed copy of <c>complex/game/Content/layout.json</c>, the one source of sizes and places of the launch complex.
/// Site frame: metres, x east, y north, z up, origin on the ground under the pad's centre; angles in degrees
/// counter-clockwise from east, as in the file. The art-only <c>admin</c> interior details are not read here.
/// </summary>
public sealed class SiteLayout
{
    public const int Schema = 1;
    private const string File = "layout.json";

    private SiteLayout() { }

    public double TerrainZ { get; private init; }
    public FlattenLayout Flatten { get; private init; } = null!;
    public double FloorZ { get; private init; }
    public double DeckZ { get; private init; }
    public RailLayout Rail { get; private init; } = null!;
    public PlatformLayout Platform { get; private init; } = null!;
    public VabLayout Vab { get; private init; } = null!;
    public IReadOnlyDictionary<string, DomeLayout> Domes { get; private init; } = null!;
    public StepsLayout Steps { get; private init; } = null!;
    public IReadOnlyList<(string A, string B)> Portals { get; private init; } = null!;
    public PadLayout Pad { get; private init; } = null!;
    public DishLayout Dish { get; private init; } = null!;
    public PathsLayout Paths { get; private init; } = null!;
    public ProvingLayout? Proving { get; private init; }
    public TestAreaLayout? EngineTest { get; private init; }
    public IReadOnlyList<SitePoint> Plaza { get; private init; } = null!;
    public ParkingLayout Parking { get; private init; } = null!;

    /// <summary>Reads the file; throws <see cref="SiteDataException"/> naming the path of the first bad value.</summary>
    public static SiteLayout Load(string json)
    {
        var root = JsonFields.Root(File, json, out var document);
        using (document)
        {
            double schema = root.Number("schema");
            if (schema != Schema) throw root.Bad("schema", $"this build reads schema {Schema}, the file has {JsonFields.Format(schema)}");
            var layout = new SiteLayout
            {
                TerrainZ = root.Number("terrainZ"),
                Flatten = ReadFlatten(root.Object("flatten")),
                FloorZ = root.Number("floorZ"),
                DeckZ = root.Number("deckZ"),
                Rail = ReadRail(root.Object("rail")),
                Platform = ReadPlatform(root.Object("platform")),
                Vab = ReadVab(root.Object("vab")),
                Domes = root.Properties("domes").ToDictionary(d => d.Name, d => ReadDome(d.Fields)),
                Steps = ReadSteps(root.Object("steps")),
                Portals = ReadPortals(root),
                Pad = ReadPad(root.Object("pad")),
                Dish = ReadDish(root.Object("dish")),
                Paths = ReadPaths(root.Object("paths")),
                Proving = root.Has("proving") ? ReadProving(root.Object("proving")) : null,
                EngineTest = root.Has("engineTest") ? ReadTestArea(root.Object("engineTest")) : null,
                Plaza = root.Points("plaza"),
                Parking = ReadParking(root.Object("parking")),
            };
            return layout;
        }
    }

    private static FlattenLayout ReadFlatten(JsonFields f)
    {
        double radius = f.Positive("radius"), smooth = f.Between("smooth", 0, 1);
        double clear = f.Between("clearRadius", radius * (1 - smooth), radius);
        return new(f.Point("centre"), radius, smooth, clear);
    }

    private static RailLayout ReadRail(JsonFields f)
    {
        double axis = f.Number("axis");
        if (!(axis > 0 && axis < 90)) throw f.Bad("axis", $"must be between 0 and 90 degrees, got {JsonFields.Format(axis)}");
        var rail = new RailLayout(
            f.Number("topZ"), f.Positive("trackSpacing"), f.Positive("gauge"), f.NotNegative("behindVab"), f.Point("vab"), axis,
            f.Positive("tangent"), f.Point("pad"), f.Number("endX"));
        if (!(rail.Vab.Y < rail.Pad.Y))
            throw f.Bad("vab", "must lie south of the pad: the line turns left out of the VAB and right onto the pad");
        // The geometry of RailPath: both straights must be at least as long as the arc's tangent.
        double a = axis * Math.PI / 180;
        double cornerX = rail.Vab.X + (rail.Pad.Y - rail.Vab.Y) / Math.Tan(a);
        double run = Math.Sqrt((cornerX - rail.Vab.X) * (cornerX - rail.Vab.X) + (rail.Pad.Y - rail.Vab.Y) * (rail.Pad.Y - rail.Vab.Y));
        if (rail.Tangent > run) throw f.Bad("tangent", $"{JsonFields.Format(rail.Tangent)} m is longer than the straight out of the VAB ({JsonFields.Format(run)} m)");
        if (rail.Tangent > rail.Pad.X - cornerX) throw f.Bad("tangent", $"{JsonFields.Format(rail.Tangent)} m is longer than the straight onto the pad ({JsonFields.Format(rail.Pad.X - cornerX)} m)");
        if (rail.EndX < rail.Pad.X) throw f.Bad("endX", "the track must end at or beyond the pad");
        return rail;
    }

    private static PlatformLayout ReadPlatform(JsonFields f)
    {
        double[] bogies = f.Numbers("bogieX", 2);
        if (!(bogies[0] < bogies[1])) throw f.Bad("bogieX", "the back bogie group comes first: [back, front] with back < front");
        return new PlatformLayout(
            f.Positive("length"), f.Positive("width"), f.NotNegative("gap"), f.Number("undersideZ"), f.Positive("flameHole"),
            bogies[0], bogies[1], f.Positive("speed"), f.Positive("acceleration"));
    }

    private static VabLayout ReadVab(JsonFields f)
    {
        var door = f.Object("door");
        var gallery = f.Object("gallery");
        return new VabLayout(
            f.Point("centre"), f.Number("axis"), f.Positive("baseRadius"), f.Positive("bulgeRadius"), f.Positive("bulgeZ"), f.Positive("topZ"),
            new DoorLayout(door.Number("azimuth"), door.Positive("width"), door.Positive("height")),
            f.Positive("craftMaxHeight"), f.Positive("craftMaxWidth"),
            new VabGalleryLayout(gallery.Number("z"), gallery.Positive("inner"), gallery.Positive("outer"), gallery.Number("west")));
    }

    private static DomeLayout ReadDome(JsonFields f)
    {
        double[] steps = f.Numbers("steps", 2);
        return new DomeLayout(f.Text("title"), f.Point("centre"), f.Positive("radius"), f.Number("sphereZ"), f.Number("axis"), steps[0], steps[1]);
    }

    private static StepsLayout ReadSteps(JsonFields f) => new(f.Integer("count", 0, 100), f.Positive("rise"), f.Positive("tread"));

    private static List<(string, string)> ReadPortals(JsonFields root)
    {
        var portals = new List<(string, string)>();
        int i = 0;
        foreach (var item in root.Array("portals").EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 2
                || item[0].ValueKind != JsonValueKind.String || item[1].ValueKind != JsonValueKind.String)
                throw root.Bad($"portals[{i}]", "expected two building names");
            portals.Add((item[0].GetString()!, item[1].GetString()!));
            i++;
        }
        return portals;
    }

    private static PadLayout ReadPad(JsonFields f)
    {
        var bay = f.Object("bay");
        var trench = f.Object("trench");
        var tower = f.Object("serviceTower");
        var lightning = f.Object("lightning");
        var deluge = f.Object("deluge");
        var tanks = new List<(SitePoint, double)>();
        int i = 0;
        foreach (var tank in f.Array("tanks").EnumerateArray())
        {
            if (tank.ValueKind != JsonValueKind.Array || tank.GetArrayLength() != 3 || tank.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number))
                throw f.Bad($"tanks[{i}]", "expected [x, y, radius]");
            tanks.Add((new SitePoint(tank[0].GetDouble(), tank[1].GetDouble()), tank[2].GetDouble()));
            i++;
        }
        return new PadLayout(
            f.Positive("radius"), f.Positive("bermRadius"), f.Number("topZ"),
            new PadBayLayout(bay.Number("west"), bay.Number("east"), bay.Positive("width")),
            trench.Positive("width"), trench.Number("east"),
            tower.Point("centre"), tower.Positive("height"),
            lightning.Positive("radius"), lightning.Numbers("azimuths"), lightning.Positive("height"),
            deluge.Point("centre"), deluge.Positive("height"), tanks);
    }

    private static DishLayout ReadDish(JsonFields f) => new(f.Point("centre"), f.Positive("clearRadius"), f.Positive("towerRadius"));

    private static PathsLayout ReadPaths(JsonFields f)
    {
        var spurs = new List<IReadOnlyList<SitePoint>>();
        int i = 0;
        foreach (var spur in f.Array("spurs").EnumerateArray())
        {
            var points = new List<SitePoint>();
            foreach (var point in spur.EnumerateArray())
            {
                if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() != 2)
                    throw f.Bad($"spurs[{i}]", "expected a list of points [x, y]");
                points.Add(new SitePoint(point[0].GetDouble(), point[1].GetDouble()));
            }
            spurs.Add(points);
            i++;
        }
        return new PathsLayout(f.Positive("width"), f.Points("loop"), spurs, f.Points("hall"));
    }

    private static TestAreaLayout ReadTestArea(JsonFields f) => new(f.Point("centre"), f.Point("semi"));

    private static ProvingLayout ReadProving(JsonFields f) => new(ReadTestArea(f), f.Points("main"), f.Points("link"),
        f.Points("inner"), f.Points("outer"));

    private static ParkingLayout ReadParking(JsonFields f)
    {
        double[] bay = f.Numbers("bay", 2);
        if (!(bay[0] > 0 && bay[1] > 0)) throw f.Bad("bay", "width and length must be above 0");
        var rows = new List<ParkingRow>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in f.Objects("rows"))
        {
            string id = row.Text("id");
            if (!ids.Add(id)) throw row.Bad("id", $"\"{id}\" is used by another row");
            int bays = row.Integer("bays", 1, 1000);
            rows.Add(new ParkingRow(id, row.Point("from"), row.Number("heading"), row.Number("along"), bays, row.Integer("carts", 0, bays)));
        }
        return new ParkingLayout(bay[0], bay[1], rows);
    }
}
