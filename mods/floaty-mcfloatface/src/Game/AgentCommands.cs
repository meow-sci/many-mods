using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;
using MeowSci.FloatyMcFloatface.Ui;
using MeowSci.KsaAbstractions;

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
            ["light"] = LightState(runtime.Lights),
            ["camera"] = CameraState(),
            ["status"] = runtime.Spawner.Status,
            ["statusIsError"] = runtime.Spawner.StatusIsError,
            ["pending"] = runtime.Spawner.Pending,
            ["spawnedTotal"] = runtime.Spawner.SpawnedTotal,
            ["wakeCount"] = runtime.Spawner.WakeCount,
            ["simulationSpeed"] = Universe.SimulationSpeed,
            ["windowVisible"] = runtime.Window.Visible,
            ["windowTarget"] = runtime.Window.Target(pods)?.Id,
            ["windowIndicator"] = runtime.Window.Indicator.Key,
            ["size"] = Math.Round(runtime.Spawner.Size, 4),
            ["indicators"] = new JsonArray(CabinLayout.Indicators.Select(i => (JsonNode)new JsonObject
            {
                ["key"] = i.Key,
                ["name"] = i.Name,
                ["part"] = i.PartId,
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
            "indicator:string - sardines-a, sardines-b, yarn-red, yarn-yellow, yarn-blue, kiwi, shark, kiwi-shark, teddy or wide-dean (default: the window's choice)",
            "count:int - with at: how many of it (1 to 6, 0.3 m apart along Y); a press without at is always one",
            "at:array - [x, y, z] in the pod's frame: place them there (0.3 m apart along y), even outside the pod, for close-up pictures",
            "still:bool - no drift, tumble or random turn",
            "size:float - scale on the default size, 0.1 to 3 (default: the window's Size slider)"])]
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
            args["still"]?.GetValue<bool>() ?? false, args["size"]?.GetValue<double>());
        return State();
    }

    [AgentCommand("floaty.puff",
        Summary = "Fires a Floaty vessel's RCS as the window's puff buttons do: pushes it one way as the seated kittens see it, for a time, then puts the flight computer's RCS and thrust mode settings back. With no direction, returns the puff state: firing vessel, direction, translate flag, puffs started, steps fired, the problem if the last one could not fire, whether the game lets it translate now (canTranslate, authority), and the vessel's RCS, RCS mode, manual thrust mode, the player's held thruster flags and the flags its last physics step read.",
        Params = ["vehicle:string - vessel id (default: the window's target)",
            "direction:string - forward, back, up, down, left or right",
            "seconds:float - how long to fire (default 0.5, at most 10)",
            "stop:bool - stop firing now"])]
    internal static string PuffCommand(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        var puffer = runtime.Puffer;
        var pod = FindPod(args, runtime);
        if (args["stop"]?.GetValue<bool>() == true)
            puffer.Release();
        if (args["direction"]?.GetValue<string>() is { } text)
        {
            if (!Puff.TryParse(text, out var direction))
                throw new ArgumentException($"no direction '{text}' (forward, back, up, down, left, right)");
            puffer.Hold(pod, direction, args["seconds"]?.GetValue<double>() ?? 0.5);
        }
        var computer = pod.FlightComputer;
        return new JsonObject
        {
            ["available"] = RcsPuffer.IsAvailable,
            ["vehicle"] = pod.Id,
            ["hasRcs"] = RcsPuffer.HasRcs(pod),
            ["canTranslate"] = RcsPuffer.CanTranslate(pod),
            ["authority"] = pod.Authority.ToString(),
            ["firing"] = puffer.Firing?.Id,
            ["direction"] = puffer.Firing != null ? puffer.Direction.ToString() : null,
            ["flag"] = puffer.Flag.ToString(),
            ["puffs"] = puffer.PuffCount,
            ["firedSteps"] = puffer.FiredSteps,
            ["problem"] = puffer.Problem,
            ["rcsMode"] = computer?.RCSMode.ToString(),
            ["manualThrustMode"] = computer?.ManualThrustMode.ToString(),
            ["heldFlags"] = pod.GetThrusterFlags().ToString(),
            ["workerFlags"] = RcsPuffer.WorkerFlags(pod).ToString(),
        }.ToJsonString();
    }

    [AgentCommand("floaty.view.cabin",
        Summary = "Opens, moves or closes the cabin view window as the window's Cabin View switch and its < 1..10 > buttons do, and returns it: shown, vehicle, view (1 to 10), name, size [w, h], problem.",
        Params = ["vehicle:string - vessel id (default: the window's target)", "show:bool - open or close it",
            "view:int - vantage point 1 to 10", "next:bool - the next one", "previous:bool - the previous one",
            "at:array - [x, y, z] pod frame: look from here instead (until the next pick)",
            "look:array - [x, y, z] pod frame: at this", "up:array - [x, y, z] pod frame (default [0, 0, -1])",
            "yaw:float - drag-to-look: degrees turned right from the vantage point's direction",
            "pitch:float - drag-to-look: degrees turned up (-85 to 85)"])]
    internal static string CabinViewCommand(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        var view = runtime.CabinView;
        if (args["view"] is { } number)
        {
            var index = CabinViews.IndexOfNumber(number.GetValue<int>());
            if (index < 0)
                throw new ArgumentException($"no view {number} (1 to {CabinViews.Count})");
            view.Select(index);
        }
        if (args["next"]?.GetValue<bool>() == true) view.Next();
        if (args["previous"]?.GetValue<bool>() == true) view.Previous();
        if (args["at"] is JsonArray at && args["look"] is JsonArray look)
        {
            static (double, double, double) V(JsonArray a) => (a[0]!.GetValue<double>(), a[1]!.GetValue<double>(), a[2]!.GetValue<double>());
            view.Override = new CabinView("Custom", V(at), V(look), args["up"] is JsonArray up ? V(up) : (0.0, 0.0, -1.0));
        }
        if (args["yaw"] is not null || args["pitch"] is not null)
            view.SetLook(args["yaw"]?.GetValue<double>() ?? view.Yaw, args["pitch"]?.GetValue<double>() ?? view.Pitch);
        if (args["show"] is { } show)
        {
            if (!show.GetValue<bool>()) view.Hide();
            else if (!view.Show(FindPod(args, runtime)))
                throw new InvalidOperationException(view.Problem);
        }
        var size = view.Size;
        return new JsonObject
        {
            ["available"] = CabinViewport.IsAvailable,
            ["shown"] = view.Shown,
            ["vehicle"] = view.Pod?.Id,
            ["view"] = view.Index + 1,
            ["name"] = view.View.Name,
            ["size"] = new JsonArray(size.X, size.Y),
            ["yaw"] = Math.Round(view.Yaw, 3),
            ["pitch"] = Math.Round(view.Pitch, 3),
            ["dragging"] = runtime.CabinViewWindow.Dragging,
            ["problem"] = view.Problem,
        }.ToJsonString();
    }

    [AgentCommand("floaty.swap",
        Summary = "Swaps a vessel's stock Mk1 Command Pod for a Floaty pod, or back, as the window's Floaty Pod button does (at the next physics step), or only reports. Returns: vehicle, kind (Stock, Floaty, None), situation, canSwap, reason, pending, status, statusIsError, swapCount, lastBuilt, the vessel's seats (seat, part, kitten, kia) and the roster's kia and onMissions counts.",
        Params = ["vehicle:string - vessel id (default: the controlled vessel)", "swap:bool - queue the swap (default false: only report)"])]
    internal static string Swap(string parameters)
    {
        var args = Parse(parameters);
        var swapper = Runtime().Swapper;
        Vehicle? vessel = Program.ControlledVehicle;
        if (args["vehicle"]?.GetValue<string>() is { } id)
        {
            vessel = Universe.CurrentSystem?.Get(id) as Vehicle
                     ?? throw new ArgumentException($"no vessel '{id}'");
        }
        var requested = false;
        if (args["swap"]?.GetValue<bool>() == true)
            requested = swapper.Request(vessel);
        var canSwap = PodSwapper.CanSwap(vessel, out var reason);
        var seats = new JsonArray();
        if (vessel is { IsDisposed: false })
        {
            foreach (var seat in vessel.Parts.Modules.Get<IVASeat>())
            {
                seats.Add(new JsonObject
                {
                    ["seat"] = seat.TemplateId,
                    ["part"] = seat.Parent.Template.Id,
                    ["kitten"] = Universe.KittenRoster.Find(seat.AssignedKittenHash)?.Name,
                    ["kia"] = Universe.KittenRoster.Find(seat.AssignedKittenHash)?.Kia,
                });
            }
        }
        var kia = 0;
        var onMissions = 0;
        foreach (var kitten in Universe.KittenRoster.Kittens)
        {
            if (kitten.Kia) kia++;
            if (kitten.AssignedToVehicle) onMissions++;
        }
        return new JsonObject
        {
            ["vehicle"] = vessel?.Id,
            ["kind"] = PodSwapper.KindOf(vessel).ToString(),
            ["situation"] = vessel?.Situation.ToString(),
            ["controlled"] = vessel != null && ReferenceEquals(vessel, Program.ControlledVehicle),
            ["requested"] = requested,
            ["canSwap"] = canSwap,
            ["reason"] = reason,
            ["pending"] = swapper.Pending,
            ["status"] = swapper.Status,
            ["statusIsError"] = swapper.StatusIsError,
            ["swapCount"] = swapper.SwapCount,
            ["lastBuilt"] = swapper.LastBuilt?.Id,
            ["seats"] = seats,
            ["kia"] = kia,
            ["onMissions"] = onMissions,
        }.ToJsonString();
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

    [AgentCommand("floaty.light",
        Summary = "Sets the Floaty cabins' light (every Floaty pod) and returns it: on, intensity, color [r, g, b] and how many cabin lights follow it.",
        Params = ["on:bool - light on or off", "intensity:float - 0 to 2 (stock 0.05)",
            "color:array - [r, g, b], 0 to 1", "reset:bool - back to the defaults first"])]
    internal static string Light(string parameters)
    {
        var args = Parse(parameters);
        var lights = Runtime().Lights;
        if (args["reset"]?.GetValue<bool>() == true) lights.Reset();
        if (args["on"] is { } on) lights.On = on.GetValue<bool>();
        if (args["intensity"] is { } intensity) lights.Intensity = intensity.GetValue<float>();
        if (args["color"] is JsonArray c && c.Count == 3)
            lights.Color = new float3(c[0]!.GetValue<float>(), c[1]!.GetValue<float>(), c[2]!.GetValue<float>());
        lights.Apply();
        return LightState(lights).ToJsonString();
    }

    private static JsonObject LightState(CabinLights lights) => new()
    {
        ["on"] = lights.On,
        ["intensity"] = Math.Round(lights.Intensity, 4),
        ["color"] = new JsonArray(Math.Round(lights.Color.X, 4), Math.Round(lights.Color.Y, 4), Math.Round(lights.Color.Z, 4)),
        ["lights"] = lights.Lights,
        ["modules"] = new JsonArray(EveryLight().ToArray()),
    };

    /// <summary>Every light module of every vessel carrying a Floaty pod, with what it draws from.</summary>
    private static IEnumerable<JsonNode> EveryLight()
    {
        var pods = new List<Vehicle>();
        Pods.Collect(pods, new List<Vehicle>());
        foreach (var pod in pods)
        {
            foreach (var part in pod.Parts.Parts.ToArray())
            {
                foreach (var light in part.Modules.Get<LightModule>().ToArray())
                {
                    var t = light.Template;
                    yield return new JsonObject
                    {
                        ["vehicle"] = pod.Id,
                        ["part"] = part.Template.Id,
                        ["type"] = t.Type.ToString(),
                        ["active"] = light.IsActive,
                        ["intensity"] = Math.Round((float)t.Intensity, 4),
                        ["range"] = Math.Round((float)t.Range, 3),
                        ["color"] = new JsonArray(Math.Round(((float3)t.ColorRgb).X, 3), Math.Round(((float3)t.ColorRgb).Y, 3), Math.Round(((float3)t.ColorRgb).Z, 3)),
                        ["disableInIva"] = t.DisableInIva,
                    };
                }
            }
        }
    }

    [AgentCommand("floaty.camera",
        Summary = "Unlocks or locks the IVA free camera, as the window's Free Camera switch does (the main camera must be in IVA on a vessel's seat), or places it in a pod's cabin as the Place Camera in IVA button does, and returns its state: available, enabled, canEnable, reason, speed, lastError.",
        Params = ["unlock:bool - true to leave the seat, false to return to it", "speed:float - metres per second, 0.01 to 100",
            "place:bool - true: follow the vessel (default: the window's target), switch to IVA, unlock and put the camera beside the seat A kitten looking across at the spawn point and window B",
            "vehicle:string - with place, the vessel id",
            "at:float[3] - with place, the camera position in the pod frame (default beside the seat A kitten)",
            "look:float[3] - with place, the point to look at in the pod frame (default across the cabin, forward of window B)",
            "up:float[3] - with place, the up direction in the pod frame (default [0, 0, -1], the windows' side)"])]
    internal static string Camera(string parameters)
    {
        var args = Parse(parameters);
        Runtime();
        if (args["speed"] is { } speed) IvaCameraUnlock.Speed = speed.GetValue<double>();
        if (args["place"]?.GetValue<bool>() == true)
        {
            var pod = FindPod(args, Runtime());
            if (!CabinCamera.Place(pod, Vector(args["at"]), Vector(args["look"]), Vector(args["up"]), out var error))
                throw new InvalidOperationException(error);
        }
        if (args["unlock"] is { } unlock)
        {
            if (!unlock.GetValue<bool>()) IvaCameraUnlock.Disable();
            else if (!IvaCameraUnlock.Enable())
                throw new InvalidOperationException(IvaCameraUnlock.LastError ?? "the IVA camera did not unlock");
        }
        return CameraState().ToJsonString();
    }

    private static double3? Vector(JsonNode? node) =>
        node is JsonArray { Count: 3 } a ? new double3(a[0]!.GetValue<double>(), a[1]!.GetValue<double>(), a[2]!.GetValue<double>()) : null;

    [AgentCommand("floaty.crew",
        Summary = "Seats kittens from the roster (making new ones if it runs short) in a vessel's empty seats, as boarding does, so a test can see them against the kitten colliders. Returns the seats: seat, part, kitten.",
        Params = ["vehicle:string - the vessel id (default: the window's target)", "count:int - kittens to seat, default every empty seat"])]
    internal static string Crew(string parameters)
    {
        var args = Parse(parameters);
        // Any vessel named (a stock pod too, for the pod swap's test), else the window's Floaty pod.
        var pod = args["vehicle"]?.GetValue<string>() is { } named && Universe.CurrentSystem?.Get(named) is Vehicle any
            ? any
            : FindPod(args, Runtime());
        var wanted = args["count"]?.GetValue<int>() ?? int.MaxValue;
        var roster = Universe.KittenRoster;
        var aboard = new HashSet<KeyHash>();
        foreach (var seat in pod.Parts.Modules.Get<IVASeat>())
            aboard.Add(seat.AssignedKittenHash);
        var seated = 0;
        var results = new JsonArray();
        foreach (var seat in pod.Parts.Modules.Get<IVASeat>())
        {
            // A seat can hold a kitten the roster no longer knows (the vessel file's crew): the game draws no one there.
            if (seated >= wanted || roster.Find(seat.AssignedKittenHash) != null)
                continue;
            var kitten = roster.Kittens.FirstOrDefault(k => !k.Kia && !k.Retired && !k.AssignedToVehicle && !aboard.Contains(k.NameHash))
                         ?? roster.CreateKitten();
            aboard.Add(kitten.NameHash);
            var result = Vehicle.SetSeatCrew(seat, kitten.NameHash, pod.Id, pod.HasLaunched);
            results.Add($"{kitten.Name}: {result}");
            if (result == CrewSeatResult.Seated)
                seated++;
        }
        var seats = new JsonArray();
        foreach (var seat in pod.Parts.Modules.Get<IVASeat>())
        {
            seats.Add(new JsonObject
            {
                ["seat"] = seat.TemplateId,
                ["part"] = seat.Parent.Template.Id,
                ["kitten"] = roster.Find(seat.AssignedKittenHash)?.Name,
            });
        }
        return new JsonObject { ["seated"] = seated, ["results"] = results, ["seats"] = seats }.ToJsonString();
    }

    private static JsonObject CameraState()
    {
        var canEnable = IvaCameraUnlock.CanEnable(out var reason);
        return new JsonObject
        {
            ["available"] = IvaCameraUnlock.IsAvailable,
            ["enabled"] = IvaCameraUnlock.Enabled,
            ["canEnable"] = canEnable,
            ["reason"] = reason,
            ["speed"] = Math.Round(IvaCameraUnlock.Speed, 4),
            ["lastError"] = IvaCameraUnlock.LastError,
        };
    }

    [AgentCommand("floaty.view",
        Summary = "Sets the window's switches and shows or hides it. Returns floaty.state.",
        Params = ["floaty:bool - draw Floaty cabins from outside", "every:bool - draw every cabin from outside",
            "keepAwake:bool - keep loose indicators and their pod off rails", "window:bool - show the window",
            "indicator:string - the window's indicator (a key from floaty.state's indicators)",
            "size:float - the window's Size slider, 0.1 to 3"])]
    internal static string View(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        if (args["floaty"] is { } floaty) runtime.ShowFloatyInteriors = floaty.GetValue<bool>();
        if (args["every"] is { } every) runtime.ShowEveryInterior = every.GetValue<bool>();
        if (args["keepAwake"] is { } awake) runtime.Spawner.KeepAwake = awake.GetValue<bool>();
        if (args["window"] is { } window) runtime.Window.Visible = window.GetValue<bool>();
        if (args["size"] is { } size) runtime.Spawner.Size = size.GetValue<double>();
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
            ["scale"] = Math.Round(sardine.Parts.Parts[0].Scale.X, 4),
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
