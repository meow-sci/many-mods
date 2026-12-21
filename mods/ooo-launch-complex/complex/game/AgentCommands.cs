using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the system references no
// harness. A present harness calls these on the main thread with JSON text; without one they are never called.

/// <summary>What a test run can ask the launch complex (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    [AgentCommand("complex.state",
        Summary = "The launch complex: whether it runs, the layout (rail length), the scene (counts, or why there is none), the site on "
            + "the loaded world (latitude, longitude, height of the paths over the mean radius, or why there is none), the platform's "
            + "place and the contract's status.")]
    internal static string State()
    {
        var system = LaunchComplexSystem.Current;
        if (system == null) return new JsonObject { ["running"] = false }.ToJsonString();
        var site = system.TryGetSite(out SiteFrame frame)
            ? new JsonObject
            {
                ["latitude"] = Math.Round(frame.Latitude, 7),
                ["longitude"] = Math.Round(frame.Longitude, 7),
                ["originHeight"] = Math.Round(frame.OriginHeight, 3),
                ["terrainAtPad"] = Math.Round(frame.TerrainHeight(0, 0), 3),
            }
            : null;
        var scene = system.Scene;
        var pads = new JsonArray();
        if (Universe.CurrentSystem?.Get(LaunchComplexSystem.EarthId) is Celestial earth && earth.BodyTemplate is { } template)
            foreach (var location in template.Locations)
                if (location is LandmarkReference { IsLaunchPad: true } pad) pads.Add(pad.Key);
        var status = system.Contracts.Find<ILaunchComplexService>()?.Status;
        return new JsonObject
        {
            ["running"] = system.State == SystemState.Running,
            ["layout"] = new JsonObject { ["railLength"] = Math.Round(system.Rail?.Length ?? 0, 3), ["bays"] = system.Bays?.Count },
            ["scene"] = scene == null
                ? new JsonObject { ["loaded"] = false, ["problem"] = system.SceneProblem }
                : new JsonObject
                {
                    ["loaded"] = true, ["pieces"] = scene.Pieces.Count, ["props"] = scene.Props.Count, ["lights"] = scene.Lights.Count,
                    ["interactables"] = scene.Interactables.Count, ["places"] = scene.Places.Count, ["colliders"] = scene.Colliders.Count,
                },
            ["site"] = site,
            ["siteReason"] = system.SiteReason,
            ["earthLaunchPads"] = pads,
            ["drawing"] = Drawing(),
            ["clutterZones"] = new JsonObject
            {
                ["installed"] = ClutterZones.Installed, ["refreshing"] = ClutterZones.Refreshing,
                ["refreshes"] = ClutterZones.Refreshes, ["problem"] = ClutterZones.Problem,
            },
            ["platform"] = new JsonObject
            {
                ["state"] = system.Run?.State.ToString(),
                ["distance"] = system.Run?.Distance,
                ["speed"] = system.Run?.Speed,
            },
            ["service"] = status == null ? null : new JsonObject
            {
                ["place"] = status.Value.Place.ToString(),
                ["vehicle"] = status.Value.VehicleId,
                ["distanceToPad"] = status.Value.DistanceToPad,
                ["canRoll"] = status.Value.CanRoll,
                ["obstacle"] = status.Value.Obstacle,
            },
        }.ToJsonString();
    }

    [AgentCommand("complex.survey",
        Summary = "Measures Earth's ground for the complex. With latitude and longitude (the pad, degrees): the disc of radius around the "
            + "layout's flatten centre from it (heights, range, slope, plane residuals), the decal's disc, the sea's distance, biomes and the "
            + "nearest stock pads, and whether the site rule passes. With south, north, west, east: every candidate pad spacing metres apart "
            + "in that area from one height grid of step metres, best first by the rule.",
        Params = ["latitude:number - pad latitude, degrees", "longitude:number - pad longitude, degrees",
            "radius:number - of the flat disc, metres (350)", "step:number - between samples, metres (25; 50 for an area)",
            "seaSearch:number - how far to look for the sea, metres (6000)",
            "south:number", "north:number", "west:number", "east:number - an area to search, degrees",
            "spacing:number - between candidates in an area, metres (500)", "top:number - candidates to return (10)"])]
    internal static string Survey(string parameters)
    {
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (Universe.CurrentSystem?.Get(LaunchComplexSystem.EarthId) is not Celestial earth)
            throw new InvalidOperationException("no Earth in the loaded solar system");
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var p = document.RootElement;
        double radius = Number(p, "radius", 350);
        if (p.TryGetProperty("south", out _))
        {
            return SiteSurvey.Search(earth, system.Layout!, Number(p, "south"), Number(p, "north"), Number(p, "west"), Number(p, "east"),
                Number(p, "spacing", 500), Number(p, "step", 50), radius, (int)Number(p, "top", 10)).ToJsonString();
        }
        return SiteSurvey.Place(earth, system.Layout!, Number(p, "latitude"), Number(p, "longitude"), radius, Number(p, "step", 25),
            Number(p, "seaSearch", 6000)).ToJsonString();
    }

    [AgentCommand("complex.zones",
        Summary = "Ground clutter exclusion zones on Earth: whether the fill is in place and follows the camera, how often it was uploaded "
            + "again, the pads competing for the six zones, the six chosen (pad, radius in metres), and what the game's clutter data of each "
            + "ecotype holds now (null with ground clutter off; the six are then chosen for the camera on each call). With rival first or last, a copy of another mod's fill (one that returns "
            + "false and writes the first six pads in list order, as KSA-AndoyaSpaceport's does) is patched in before or after ours for the "
            + "one read, then removed.",
        Params = ["rival:string - first or last (none)"])]
    internal static string Zones(string parameters)
    {
        if (Universe.CurrentSystem?.Get(LaunchComplexSystem.EarthId) is not Celestial earth)
            throw new InvalidOperationException("no Earth in the loaded solar system");
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        string? rival = document.RootElement.TryGetProperty("rival", out var r) ? r.GetString() : null;
        if (rival is not (null or "first" or "last")) throw new ArgumentException("rival is first or last");

        var clutter = Program.GetPlanetRenderer()?.GroundClutterRenderer;
        if (clutter == null) ClutterZones.ChooseForCamera(earth);
        var ours = new JsonArray();
        foreach (var (pad, radius) in ClutterZones.Describe(earth)) ours.Add(new JsonObject { ["pad"] = pad, ["radius"] = Math.Round(radius, 1) });
        JsonNode? game = null;
        bool? agree = null;
        bool rivalRan = false;
        if (clutter != null && clutter.PlanetPlacementData.TryGetValue(earth.Hash, out var placements))
        {
            Harmony? rivalHarmony = null;
            if (rival != null)
            {
                rivalHarmony = new Harmony("MeowSci.OutOfOptions.LaunchComplex.Complex.RivalTest");
                rivalHarmony.Patch(AccessTools.Method(typeof(GroundClutterPlacementData), "PopulateLaunchPadExclusionZones"),
                    prefix: new HarmonyMethod(typeof(AgentCommands), nameof(RivalFill)) { priority = rival == "first" ? Priority.First + 1 : Priority.Last - 1 });
                _rivalRan = false;
            }
            try
            {
                var ecotypes = new JsonArray();
                agree = true;
                foreach (var placement in placements)
                {
                    var zones = placement.BuildEcotypeData().Placement.ExclusionZones;
                    var list = new JsonArray();
                    for (int i = 0; i < 6; i++)
                    {
                        var zone = zones[i];
                        string? pad = zone.W > 0 ? ClutterZones.PadOf(earth, zone) ?? "(unknown)" : null;
                        list.Add(pad == null ? null : new JsonObject { ["pad"] = pad, ["radius"] = Math.Round(zone.W * earth.MeanRadius, 1) });
                        if (pad != (i < ours.Count ? (string?)ours[i]!["pad"] : null)) agree = false;
                    }
                    ecotypes.Add(list);
                }
                game = ecotypes;
            }
            finally
            {
                rivalRan = _rivalRan;
                rivalHarmony?.UnpatchAll("MeowSci.OutOfOptions.LaunchComplex.Complex.RivalTest");
            }
        }
        return new JsonObject
        {
            ["installed"] = ClutterZones.Installed,
            ["refreshing"] = ClutterZones.Refreshing,
            ["refreshes"] = ClutterZones.Refreshes,
            ["problem"] = ClutterZones.Problem,
            ["groundClutter"] = clutter != null,
            ["candidates"] = ClutterZones.CandidateCount(earth),
            ["ours"] = ours,
            ["game"] = game,
            ["gameAgrees"] = agree,
            ["rival"] = rival,
            ["rivalRan"] = rival == null ? null : rivalRan,
            // Everything as it should be, with ground clutter on or off.
            ["ok"] = ClutterZones.Installed && ClutterZones.Problem == null && ours.Count > 0 && (game == null || agree == true),
        }.ToJsonString();
    }

    private static bool _rivalRan;

    // A stand-in for another mod's answer to the same throw, written like KSA-AndoyaSpaceport's: the first six pads in list
    // order, the rest dropped, and false so the game's fill is skipped.
    private static bool RivalFill(ref GroundClutterGpuResources.ExclusionZoneArray zones, Celestial ____celestial)
    {
        _rivalRan = true;
        int i = 0;
        foreach (var location in ____celestial.BodyTemplate?.Locations ?? [])
        {
            if (i >= 6) break;
            if (location is not LandmarkReference { IsLaunchPad: true } pad || pad.GetStaticObject() is not { FootprintRadius: > 0 } so) continue;
            zones[i++] = new float4(float3.Pack(pad.ForwardCcf), (float)((so.FootprintRadius + LocationReference.CLUTTER_CLEARANCE_METERS) / ____celestial.MeanRadius));
        }
        for (; i < 6; i++) zones[i] = float4.Zero;
        return false;
    }

    /// <summary>The proving grounds' height decal in the site frame (centre of layout.json's proving, decal radius 140 m).</summary>
    private static readonly (double X, double Y) ProvingCentre = (-300, -345);
    private const double ProvingRadius = 140;

    [AgentCommand("complex.ground",
        Summary = "Measures the flattened ground in the site frame: terrain z every step metres over the decal's flat core (radius x (1 - "
            + "smooth) around flatten.centre), against the layout's terrainZ; the worst point; and how far the layout reaches "
            + "from flatten.centre (domes, VAB, pad, tanks, dish, paths, plaza, parking bays) against the flat core (withinFlat), and the art pieces by their bounding spheres (sceneReach, an over-estimate).",
        Params = ["step:number - between samples, metres (5)"])]
    internal static string Ground(string parameters)
    {
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        double step = Number(document.RootElement, "step", 5);
        if (!(step >= 0.5)) throw new ArgumentException("step is 0.5 m or more");
        var layout = system.Layout!;
        var flatten = layout.Flatten;
        double flat = flatten.FlatRadius, cx = flatten.Centre.X, cy = flatten.Centre.Y;
        double worst = -1, worstX = 0, worstY = 0, low = double.MaxValue, high = double.MinValue, sum = 0;
        int count = 0, proving = 0;
        for (double y = -flat; y <= flat; y += step)
        for (double x = -flat; x <= flat; x += step)
        {
            if (x * x + y * y > flat * flat) continue;
            // The proving grounds' hills are meant (their decal, assets/PreGameComplexSite.xml; complex.heights checks them).
            double px = cx + x - ProvingCentre.X, py = cy + y - ProvingCentre.Y;
            if (px * px + py * py < ProvingRadius * ProvingRadius) { proving++; continue; }
            double z = TerrainZ(site, cx + x, cy + y);
            low = Math.Min(low, z);
            high = Math.Max(high, z);
            sum += z;
            count++;
            double off = Math.Abs(z - layout.TerrainZ);
            if (off > worst) { worst = off; worstX = cx + x; worstY = cy + y; }
        }

        // How far the site reaches from the decal's centre, and with what.
        double reach = 0;
        string reachBy = "";
        void Reach(string what, double x, double y, double radius)
        {
            double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) + radius;
            if (d > reach) { reach = d; reachBy = what; }
        }
        foreach (var (name, dome) in layout.Domes) Reach("dome " + name, dome.Centre.X, dome.Centre.Y, dome.Radius);
        Reach("vab", layout.Vab.Centre.X, layout.Vab.Centre.Y, layout.Vab.BulgeRadius);
        Reach("pad berm", 0, 0, layout.Pad.BermRadius);
        foreach (var tank in layout.Pad.Tanks) Reach("pad tank", tank.Centre.X, tank.Centre.Y, tank.Radius);
        Reach("dish", layout.Dish.Centre.X, layout.Dish.Centre.Y, layout.Dish.ClearRadius);
        foreach (var p in layout.Paths.Loop) Reach("path loop", p.X, p.Y, layout.Paths.Width / 2);
        foreach (var p in layout.Paths.Hall) Reach("path hall", p.X, p.Y, layout.Paths.Width / 2);
        foreach (var spur in layout.Paths.Spurs) foreach (var p in spur) Reach("path spur", p.X, p.Y, layout.Paths.Width / 2);
        foreach (var p in layout.Plaza) Reach("plaza", p.X, p.Y, 0);
        foreach (var bay in system.Bays!.All) Reach("parking bay " + bay.Row + bay.Index, bay.Centre.X, bay.Centre.Y, layout.Parking.BayLength / 2);
        // The art's pieces only by their bounding spheres, which over-reach (the pad's tank group, pipes to the pad
        // included, has a 106 m sphere): reported, not part of withinFlat, which the layout's own shapes decide.
        double layoutReach = reach;
        string layoutReachBy = reachBy;
        if (system.Scene != null)
            foreach (var piece in system.Scene.Pieces) Reach(piece.Object, piece.SphereCentre.X, piece.SphereCentre.Y, piece.SphereRadius);

        return new JsonObject
        {
            ["terrainZ"] = layout.TerrainZ,
            ["samples"] = count,
            ["step"] = step,
            ["flatRadius"] = Math.Round(flat, 2),
            ["low"] = Math.Round(low, 4),
            ["high"] = Math.Round(high, 4),
            ["mean"] = Math.Round(sum / count, 4),
            ["worst"] = Math.Round(worst, 4),
            ["provingSkipped"] = proving,
            ["worstAt"] = new JsonArray(Math.Round(worstX, 1), Math.Round(worstY, 1)),
            ["terrainUnderPad"] = Math.Round(TerrainZ(site, 0, 0), 4),
            ["terrainUnderVab"] = Math.Round(TerrainZ(site, layout.Vab.Centre.X, layout.Vab.Centre.Y), 4),
            ["originHeight"] = Math.Round(site.OriginHeight, 3),
            ["reach"] = Math.Round(layoutReach, 1),
            ["reachBy"] = layoutReachBy,
            ["sceneReach"] = Math.Round(reach, 1),
            ["sceneReachBy"] = reachBy,
            ["clearRadius"] = flatten.ClearRadius,
            ["withinFlat"] = layoutReach <= flat,
        }.ToJsonString();
    }

    // The terrain's height in the site frame under a site point: z of the ground point, so the curve of the body counts.
    private static double TerrainZ(SiteFrame site, double x, double y)
    {
        double3 direction = site.ToCcf(new double3(x, y, 0)).Normalized();
        double height = site.TerrainHeight(x, y);
        return site.FromCcf(direction * (site.Body.MeanRadius + height)).Z;
    }

    private static JsonObject Drawing()
    {
        var r = SiteRenderer.Current;
        return new JsonObject
        {
            ["options"] = Options(),
            ["problem"] = SiteRenderer.Problem ?? LaunchComplexSystem.Current?.DrawingProblem,
            ["renderer"] = r != null,
            ["cameraDistance"] = r == null ? null : Math.Round(r.CameraDistance, 1),
            ["pieces"] = r?.PiecesDrawn,
            ["props"] = r?.PropsDrawn,
            ["propCells"] = r?.CellsVisible,
            ["propCellsReused"] = r?.PropCellsReused,
            ["missingObjects"] = r?.MissingObjects,
            ["firstMissing"] = r?.FirstMissing,
            ["frames"] = r?.Frames,
            ["cpuMsPerFrame"] = r == null || r.Frames == 0 ? null : Math.Round(r.Ticks * 1000.0 / Stopwatch.Frequency / r.Frames, 4),
            ["cpuMsMax"] = r == null ? null : Math.Round(r.MaxTicks * 1000.0 / Stopwatch.Frequency, 4),
            ["bytesPerFrame"] = r == null || r.Frames == 0 ? null : (double)r.AllocatedBytes / r.Frames,
            ["siteCamera"] = SiteCamera.Held,
            ["lights"] = r == null ? null : new JsonObject
            {
                ["count"] = r.Lights.Count,
                ["sent"] = r.Lights.Sent,
                ["ranked"] = r.Lights.Ranked,
                ["most"] = SiteLights.MostLights,
                ["night"] = Math.Round(r.Lights.Night, 3),
                ["sunHeight"] = Math.Round(r.Lights.SunHeight, 2),
                ["cameraBuilding"] = r.Lights.CameraBuilding,
            },
            ["shadows"] = new JsonObject
            {
                ["installed"] = SiteShadows.Installed,
                ["casterModels"] = SiteShadows.CasterModels,
                ["sphereRadius"] = Math.Round(SiteShadows.SphereRadius, 1),
                ["cascadesDrawn"] = SiteShadows.CascadesDrawn,
                ["shadowOnlyPieces"] = r?.ShadowOnlyPieces,
                ["cascadeCulling"] = SiteShadows.CullPerCascade,
                ["rayCulling"] = SiteShadows.CullOffscreenRays,
                ["testedBatches"] = SiteShadows.TestedBatches,
                ["rejectedBatches"] = SiteShadows.RejectedBatches,
                ["testedInstances"] = SiteShadows.TestedInstances,
                ["rejectedInstances"] = SiteShadows.RejectedInstances,
                ["cascadeCullMs"] = Math.Round(SiteShadows.CullMilliseconds, 4),
                ["problem"] = SiteShadows.Problem,
            },
            ["shader"] = new JsonObject
            {
                ["installed"] = StaticShader.Installed,
                ["active"] = StaticShader.Active,
                ["pending"] = StaticShader.RebuildPending,
                ["rebuilds"] = StaticShader.Rebuilds,
                ["problem"] = StaticShader.Problem,
            },
        };
    }

    private static JsonObject Options() => new()
    {
        ["site"] = ComplexOptions.Site,
        ["draw"] = ComplexOptions.Draw,
        ["shader"] = ComplexOptions.Shader,
        ["shadows"] = ComplexOptions.Shadows,
        ["lights"] = ComplexOptions.Lights,
        ["trenchSmoke"] = ComplexOptions.TrenchSmoke,
        ["outdoorGain"] = ComplexOptions.OutdoorGain,
        ["indoorGain"] = ComplexOptions.IndoorGain,
    };

    [AgentCommand("complex.options",
        Summary = "The launch complex's drawing switches, each alone, so pictures with and without can be compared: site (the whole complex), draw (pieces and props), "
            + "shader (glow and glass), shadows, lights, trenchSmoke; outdoorGain and indoorGain scale the outdoor lamps and the room lights live. Sets those given, returns all. resetCounters true starts the drawing's time and "
            + "allocation counters (complex.state drawing) afresh. With cascadeCulling on, rayCulling also tests offscreen pieces before submission.",
        Params = ["site:boolean", "draw:boolean", "shader:boolean", "shadows:boolean", "lights:boolean", "trenchSmoke:boolean", "outdoorGain:number", "indoorGain:number", "resetCounters:boolean", "cascadeCulling:boolean", "rayCulling:boolean"])]
    internal static string SetOptions(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var p = document.RootElement;
        if (Flag(p, "site") is { } on) ComplexOptions.Site = on;
        if (Flag(p, "draw") is { } draw) ComplexOptions.Draw = draw;
        if (Flag(p, "shader") is { } shader && shader != ComplexOptions.Shader)
        {
            if (shader && !StaticShader.Installed) throw new InvalidOperationException(StaticShader.Problem ?? "the shader change is not installed");
            ComplexOptions.Shader = shader;
            StaticShader.RebuildPending = true;
        }
        if (Flag(p, "shadows") is { } shadows)
        {
            if (shadows && !SiteShadows.Installed) throw new InvalidOperationException(SiteShadows.Problem ?? "shadows are not installed");
            ComplexOptions.Shadows = shadows;
        }
        if (Flag(p, "lights") is { } lights) ComplexOptions.Lights = lights;
        if (Flag(p, "trenchSmoke") is { } smoke) ComplexOptions.TrenchSmoke = smoke;
        if (Flag(p, "cascadeCulling") is { } culling) SiteShadows.CullPerCascade = culling;
        if (Flag(p, "rayCulling") is { } rays) SiteShadows.CullOffscreenRays = rays;
        if (p.TryGetProperty("outdoorGain", out var og)) ComplexOptions.OutdoorGain = (float)Math.Clamp(og.GetDouble(), 0, 100);
        if (p.TryGetProperty("indoorGain", out var ig)) ComplexOptions.IndoorGain = (float)Math.Clamp(ig.GetDouble(), 0, 100);
        if (Flag(p, "resetCounters") == true) SiteRenderer.Current?.ResetCounters();
        return Drawing().ToJsonString();
    }

    [AgentCommand("complex.camera",
        Summary = "Holds the main camera at a place given in site coordinates (metres: x east, y north, z up from the pad's centre at path "
            + "level), looking at another, so that pictures stay comparable while the site changes. place names a visit place of "
            + "scene.json instead of pos: the camera stands there at eye height (1.0 m over the floor) and looks along its yaw unless at "
            + "is given. fov in degrees (given back on release). release true lets the game's camera go again.",
        Params = ["pos:array - [x, y, z]", "at:array - [x, y, z]", "place:string - a scene place id", "fov:number - degrees",
            "release:boolean"])]
    internal static string Camera(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var p = document.RootElement;
        if (Flag(p, "release") == true)
        {
            SiteCamera.Release();
            return new JsonObject { ["held"] = false }.ToJsonString();
        }
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (!system.TryGetSite(out _)) throw new InvalidOperationException(system.SiteObstacle);
        double3 position, target = default;
        if (p.TryGetProperty("place", out var placeId))
        {
            string id = placeId.GetString() ?? "";
            var place = system.Scene?.Places.FirstOrDefault(x => x.Id == id)
                ?? throw new ArgumentException($"no place \"{id}\" in scene.json");
            position = new double3(place.Position.X, place.Position.Y, place.Position.Z + 1.0);
            target = position + new double3(Math.Cos(place.Yaw), Math.Sin(place.Yaw), 0) * 10;
        }
        else position = Point(p, "pos");
        if (p.TryGetProperty("at", out _)) target = Point(p, "at");
        else if (!p.TryGetProperty("place", out _)) throw new ArgumentException("at is required with pos");
        float? fov = p.TryGetProperty("fov", out var f) && f.ValueKind == JsonValueKind.Number ? (float)f.GetDouble() : null;
        SiteCamera.Hold(position, target, fov);
        return new JsonObject
        {
            ["held"] = true,
            ["pos"] = new JsonArray(position.X, position.Y, position.Z),
            ["at"] = new JsonArray(target.X, target.Y, target.Z),
        }.ToJsonString();
    }

    [AgentCommand("complex.sun",
        Summary = "Local solar time at the launch complex (12: sun on the meridian) and the sun's height there. hours runs the clock to "
            + "that solar time (fast, slowing as it nears, then the speed is put back); running says it is on the way, so a shot list "
            + "settles on running equals false. warp: the fastest speed used (30000).",
        Params = ["hours:number - 0 to 24", "warp:number"])]
    internal static string Sun(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var p = document.RootElement;
        var system = LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        if (p.TryGetProperty("hours", out var h))
        {
            double hours = h.GetDouble();
            if (!(hours >= 0 && hours <= 24)) throw new ArgumentException("hours is 0 to 24");
            double warp = p.TryGetProperty("warp", out var w) ? w.GetDouble() : 30000;
            if (!(warp >= 1)) throw new ArgumentException("warp is at least 1");
            SiteSun.Start(hours, warp);
        }
        return new JsonObject
        {
            ["solarHours"] = Math.Round(SiteSun.SolarHours(site), 3),
            ["elevation"] = Math.Round(SiteSun.Elevation(site), 2),
            ["target"] = SiteSun.Target,
            ["running"] = SiteSun.Running,
            ["speed"] = Universe.GetSimulationSpeed(),
        }.ToJsonString();
    }

    private static double3 Point(JsonElement p, string name)
    {
        if (!p.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 3)
            throw new ArgumentException($"{name} is [x, y, z] in metres");
        return new double3(value[0].GetDouble(), value[1].GetDouble(), value[2].GetDouble());
    }

    private static bool? Flag(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static double Number(JsonElement p, string name, double? fallback = null)
    {
        if (p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number) return value.GetDouble();
        return fallback ?? throw new ArgumentException($"{name} is required (a number)");
    }
}
