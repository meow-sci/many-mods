using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;
using MeowSci.FloatyMcFloatface.Ui;

namespace MeowSci.FloatyMcFloatface.Game;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>What a test run can ask and tell Floaty McFloatface (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    [AgentCommand("floaty.state",
        Summary = "Floaty McFloatface's state: whether its parts loaded, the view switches, the window's indicator, the spawner (status, pending requests, parts spawned, wake count), the indicators (key, name, batch), every vessel carrying a Floaty pod (situation, on rails, loose indicators near it), every loose indicator (part, its pod, position in the pod's frame, whether it is inside the hull, situation, speed relative to the pod) and the totals looseCount, looseInsideHull and maxRelativeSpeed.")]
    internal static string State()
    {
        var runtime = Runtime();
        var pods = new List<Vehicle>();
        var sardines = new List<Vehicle>();
        Pods.Collect(pods, sardines);
        var state = new JsonObject
        {
            ["partsLoaded"] = new JsonObject(new[]
            {
                CabinLayout.PodPartId, CabinLayout.InteriorPartId,
            }.Concat(CabinLayout.LooseParts).Select(id => new KeyValuePair<string, JsonNode?>(id, Pods.Template(id) != null))),
            ["showFloatyInteriors"] = runtime.ShowFloatyInteriors,
            ["showEveryInterior"] = runtime.ShowEveryInterior,
            ["keepAwake"] = runtime.Spawner.KeepAwake,
            ["status"] = runtime.Spawner.Status,
            ["statusIsError"] = runtime.Spawner.StatusIsError,
            ["pending"] = runtime.Spawner.Pending,
            ["spawnedTotal"] = runtime.Spawner.SpawnedTotal,
            ["wakeCount"] = runtime.Spawner.WakeCount,
            ["simulationSpeed"] = Universe.SimulationSpeed,
            ["windowVisible"] = runtime.Window.Visible,
            ["windowTarget"] = runtime.Window.Target(pods)?.Id,
            ["windowIndicator"] = runtime.Window.Indicator.Key,
            ["indicators"] = new JsonArray(CabinLayout.Indicators.Select(i => (JsonNode)new JsonObject
            {
                ["key"] = i.Key,
                ["name"] = i.Name,
                ["batch"] = new JsonArray(i.Batch.Select(b => (JsonNode)JsonValue.Create(b)!).ToArray()),
            }).ToArray()),
            ["ui"] = new JsonObject(SpawnerWindow.UiPoints.Select(kv =>
                new KeyValuePair<string, JsonNode?>(kv.Key, new JsonArray(Math.Round(kv.Value.X), Math.Round(kv.Value.Y))))),
            ["pods"] = new JsonArray(pods.Select(pod => (JsonNode)new JsonObject
            {
                ["id"] = pod.Id,
                ["situation"] = pod.Situation.ToString(),
                ["onRails"] = pod.Situation.IsOnRails(),
                ["controlled"] = ReferenceEquals(pod, Program.ControlledVehicle),
                ["loose"] = sardines.Count(s => ReferenceEquals(Pods.NearestPod(s, pods, IndicatorSpawner.PodReach), pod)),
            }).ToArray()),
            ["loose"] = new JsonArray(sardines.Select(s => Describe(s, pods)).ToArray()),
        };
        // Totals, so a scenario can check every loose indicator at once.
        var described = state["loose"]!.AsArray();
        state["looseCount"] = described.Count;
        state["looseInsideHull"] = described.Count(n => n?["insideHull"]?.GetValue<bool>() == true);
        state["maxRelativeSpeed"] = described.Select(n => n?["relativeSpeed"]?.GetValue<double>() ?? 0).DefaultIfEmpty(0).Max();
        return state.ToJsonString();
    }

    [AgentCommand("floaty.spawn",
        Summary = "Queues one press of an indicator into a Floaty pod's cabin, as the window's Release button does; they appear at the next physics step. Returns floaty.state.",
        Params = ["vehicle:string - vessel id (default: the window's target: the controlled vessel when it carries a pod)",
            "indicator:string - sardines, yarn, kiwi, shark or kiwi-shark (default: the window's choice)",
            "count:int - parts, cycling through the indicator's batch (1 to 6, default the batch)",
            "at:array - [x, y, z] in the pod's frame: place them there (0.3 m apart along y), even outside the pod, for close-up pictures",
            "still:bool - no drift, tumble or random turn"])]
    internal static string Spawn(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        var pod = FindPod(args, runtime);
        var key = args["indicator"]?.GetValue<string>();
        var indicator = key == null ? runtime.Window.Indicator
            : CabinLayout.FindIndicator(key) ?? throw new ArgumentException(
                $"no indicator '{key}' (indicators: {string.Join(", ", CabinLayout.Indicators.Select(i => i.Key))})");
        double3? at = args["at"] is JsonArray a && a.Count == 3
            ? new double3(a[0]!.GetValue<double>(), a[1]!.GetValue<double>(), a[2]!.GetValue<double>())
            : null;
        runtime.Spawner.RequestSpawn(pod, indicator, args["count"]?.GetValue<int>() ?? 0, at,
            args["still"]?.GetValue<bool>() ?? false);
        return State();
    }

    [AgentCommand("floaty.clear",
        Summary = "Queues removing the loose indicators of one pod, or every one. Returns floaty.state.",
        Params = ["vehicle:string - vessel id (default: all of them)"])]
    internal static string Clear(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        runtime.Spawner.RequestClear(args["vehicle"] is null ? null : FindPod(args, runtime));
        return State();
    }

    [AgentCommand("floaty.view",
        Summary = "Sets the window's switches and shows or hides it. Returns floaty.state.",
        Params = ["floaty:bool - draw Floaty cabins from outside", "every:bool - draw every cabin from outside",
            "keepAwake:bool - keep loose indicators and their pod off rails", "window:bool - show the window",
            "indicator:string - the window's indicator (sardines, yarn, kiwi, shark, kiwi-shark)"])]
    internal static string View(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        if (args["floaty"] is { } floaty) runtime.ShowFloatyInteriors = floaty.GetValue<bool>();
        if (args["every"] is { } every) runtime.ShowEveryInterior = every.GetValue<bool>();
        if (args["keepAwake"] is { } awake) runtime.Spawner.KeepAwake = awake.GetValue<bool>();
        if (args["window"] is { } window) runtime.Window.Visible = window.GetValue<bool>();
        if (args["indicator"]?.GetValue<string>() is { } key)
            runtime.Window.Indicator = CabinLayout.FindIndicator(key) ?? throw new ArgumentException($"no indicator '{key}'");
        return State();
    }

    private static JsonNode Describe(Vehicle sardine, List<Vehicle> pods)
    {
        var node = new JsonObject
        {
            ["id"] = sardine.Id,
            ["part"] = sardine.Parts.Parts[0].Template.Id,
            ["situation"] = sardine.Situation.ToString(),
            ["onRails"] = sardine.Situation.IsOnRails(),
            ["isDebris"] = sardine.IsDebris,
            ["mass"] = Math.Round(sardine.TotalMass, 4),
        };
        if (Pods.NearestPod(sardine, pods, IndicatorSpawner.PodReach) is { } pod && Pods.FindPod(pod) is { } podPart)
        {
            var p = Pods.WorldToPod(pod, podPart, sardine);
            node["pod"] = pod.Id;
            node["positionPod"] = new JsonArray(Math.Round(p.X, 3), Math.Round(p.Y, 3), Math.Round(p.Z, 3));
            node["insideHull"] = CabinLayout.InsideHull(p.X, p.Y, p.Z);
            var time = Universe.GetElapsedTime();
            var relative = sardine.GetVelocityEcl(time) - pod.GetVelocityEcl(time);
            node["relativeSpeed"] = Math.Round(relative.Length(), 4);
        }
        return node;
    }

    private static Vehicle FindPod(JsonObject args, FloatyRuntime runtime)
    {
        var pods = new List<Vehicle>();
        Pods.Collect(pods, new List<Vehicle>());
        if (args["vehicle"]?.GetValue<string>() is { } id)
        {
            return pods.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal))
                   ?? throw new ArgumentException($"no vessel '{id}' carrying a Floaty pod (pods: {string.Join(", ", pods.Select(p => p.Id))})");
        }
        return runtime.Window.Target(pods) ?? throw new ArgumentException("no vessel carrying a Floaty pod is in flight");
    }

    private static JsonObject Parse(string parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters))
            return new JsonObject();
        try { return JsonNode.Parse(parameters) as JsonObject ?? new JsonObject(); }
        catch (JsonException ex) { throw new ArgumentException($"parameters are not JSON: {ex.Message}"); }
    }

    private static FloatyRuntime Runtime() =>
        Mod.Runtime ?? throw new InvalidOperationException(
            "floaty-mcfloatface is not running: " + (Mod.StartupError ?? "it has not started or was unloaded"));
}
