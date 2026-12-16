using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.PreGame.Contracts;

namespace MeowSci.PreGame.Complex;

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

    private static double Number(JsonElement p, string name, double? fallback = null)
    {
        if (p.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number) return value.GetDouble();
        return fallback ?? throw new ArgumentException($"{name} is required (a number)");
    }
}
