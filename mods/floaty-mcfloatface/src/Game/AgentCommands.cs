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
        Summary = "Floaty McFloatface's state: whether its parts loaded, the view switches, the spawner (status, pending requests, tins spawned, wake count), every vessel carrying a Floaty pod (situation, on rails, tins near it), every loose tin (its pod, position in the pod's frame, whether it is inside the hull, situation, speed relative to the pod) and the totals looseTins, tinsInsideHull and maxRelativeSpeed.")]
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
                CabinLayout.PodPartId, CabinLayout.InteriorPartId, CabinLayout.SardinePartIdA, CabinLayout.SardinePartIdB,
            }.Select(id => new KeyValuePair<string, JsonNode?>(id, Pods.Template(id) != null))),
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
            ["ui"] = new JsonObject(SpawnerWindow.UiPoints.Select(kv =>
                new KeyValuePair<string, JsonNode?>(kv.Key, new JsonArray(Math.Round(kv.Value.X), Math.Round(kv.Value.Y))))),
            ["pods"] = new JsonArray(pods.Select(pod => (JsonNode)new JsonObject
            {
                ["id"] = pod.Id,
                ["situation"] = pod.Situation.ToString(),
                ["onRails"] = pod.Situation.IsOnRails(),
                ["controlled"] = ReferenceEquals(pod, Program.ControlledVehicle),
                ["tins"] = sardines.Count(s => ReferenceEquals(Pods.NearestPod(s, pods, SardineSpawner.PodReach), pod)),
            }).ToArray()),
            ["sardines"] = new JsonArray(sardines.Select(s => Describe(s, pods)).ToArray()),
        };
        // Totals, so a scenario can check every tin at once.
        var described = state["sardines"]!.AsArray();
        state["looseTins"] = described.Count;
        state["tinsInsideHull"] = described.Count(n => n?["insideHull"]?.GetValue<bool>() == true);
        state["maxRelativeSpeed"] = described.Select(n => n?["relativeSpeed"]?.GetValue<double>() ?? 0).DefaultIfEmpty(0).Max();
        return state.ToJsonString();
    }

    [AgentCommand("floaty.spawn",
        Summary = "Queues a batch of tins (two of each kind) into a Floaty pod's cabin, as the window's button does; they appear at the next physics step. Returns floaty.state.",
        Params = ["vehicle:string - vessel id (default: the window's target: the controlled vessel when it carries a pod)",
            "count:int - tins (1 to 6, default 4)"])]
    internal static string Spawn(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        var pod = FindPod(args, runtime);
        runtime.Spawner.RequestSpawn(pod, args["count"]?.GetValue<int>() ?? 4);
        return State();
    }

    [AgentCommand("floaty.clear",
        Summary = "Queues removing the loose tins of one pod, or every loose tin. Returns floaty.state.",
        Params = ["vehicle:string - vessel id (default: every tin)"])]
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
            "keepAwake:bool - keep tins and their pod off rails", "window:bool - show the window"])]
    internal static string View(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        if (args["floaty"] is { } floaty) runtime.ShowFloatyInteriors = floaty.GetValue<bool>();
        if (args["every"] is { } every) runtime.ShowEveryInterior = every.GetValue<bool>();
        if (args["keepAwake"] is { } awake) runtime.Spawner.KeepAwake = awake.GetValue<bool>();
        if (args["window"] is { } window) runtime.Window.Visible = window.GetValue<bool>();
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
        if (Pods.NearestPod(sardine, pods, SardineSpawner.PodReach) is { } pod && Pods.FindPod(pod) is { } podPart)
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
