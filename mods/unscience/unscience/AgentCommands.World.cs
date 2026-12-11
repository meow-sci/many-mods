using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.DohLib;
using MeowSci.DohLib.Spawning;
using MeowSci.HotPursuitLib;
using MeowSci.IronManLib;
using MeowSci.KsaAbstractions;
using MeowSci.PebblesLib;

namespace MeowSci.Unscience;

// Kittens, cameras, clutter and content: DOH (kittens for the other tests), Iron Man, Hot Pursuit, Pebbles and the
// Beverage Cooler. See AgentCommands.cs for how the harness calls these.
internal static partial class AgentCommands
{
    [AgentCommand("unscience.doh",
        Summary = "DOH's kitten spawner, as its panel's Spawn button does: spawns EVA kittens beside a vehicle (the other kitten tests use it, since a launched design has no crew). Returns the spawn result (success, error, warning, the new kittens' ids) and every live KittenEva.",
        Params = ["vehicle:string - spawn beside this vehicle (default: the controlled vehicle)", "count:int - kittens (default 1)",
            "name:string - name or numbering prefix (default Kitten_doh_)", "offset:array - [x, y, z] metres in the vehicle's body frame (default [1, 1, -2])"])]
    internal static string Doh(string parameters)
    {
        var args = Parse(parameters);
        var spawner = RequireSubmod<DohSubmod>().Spawner ?? throw new InvalidOperationException("DOH's spawner is not up");
        JsonObject? result = null;
        if (args.ContainsKey("count") || args.ContainsKey("name") || args.ContainsKey("vehicle") || args.ContainsKey("offset"))
        {
            var target = FindVehicle(args);
            var spawned = spawner.Spawn(new SpawnRequest
            {
                ReferenceVehicle = target,
                ReferenceVehicleId = target.Id,
                Count = Int(args, "count") ?? 1,
                VehicleName = Text(args, "name"),
                OffsetBodyFrame = Vector(args, "offset") ?? SpawnRequest.DefaultOffsetBodyFrame,
            });
            result = new JsonObject
            {
                ["success"] = spawned.Success,
                ["error"] = spawned.Error,
                ["warning"] = spawned.Warning,
                ["kittens"] = Strings(spawned.SpawnedKittens.Select(k => k.KittenId)),
                ["first"] = spawned.SpawnedKittens.FirstOrDefault()?.KittenId,
            };
        }
        return new JsonObject
        {
            ["spawned"] = result,
            ["kittens"] = Strings(VehicleProvider.GetAllVehicles(includeDebris: true).OfType<KittenEva>().Select(k => k.Id)),
        }.ToJsonString();
    }

    [AgentCommand("unscience.ironMan",
        Summary = "Iron Man, driven as its panel's 'iron man' / 'eva mode' buttons do (queued to the next physics step). Returns readiness, the panel's status, the kitten's mode, and what the game's own GaugeCanvas.IsVisibleInAll answers for the controlled vehicle's EVA and Vehicle gauge contexts (an enabled kitten answers like a vessel: KSA 6067 moved this check there), plus equipment submissions and those skipped inside the kitten's own reflection probe (KSA 6016).",
        Params = ["vehicle:string - the kitten (default: the controlled vehicle)", "rocket:bool - iron man (true) or eva mode (false)"])]
    internal static string IronMan(string parameters)
    {
        var args = Parse(parameters);
        var submod = IronManSubmod.Instance ?? throw new InvalidOperationException("Iron Man is not initialized");
        var vehicle = Text(args, "vehicle") != null || Bool(args, "rocket") != null ? FindVehicle(args) : Program.ControlledVehicle;
        var kitten = vehicle as KittenEva;
        if (Bool(args, "rocket") is { } rocket)
            submod.RequestMode(kitten ?? throw new ArgumentException($"'{vehicle?.Id}' is not a kitten"), rocket);
        return new JsonObject
        {
            ["ready"] = IronManPatches.Ready,
            ["status"] = submod.Status,
            ["vehicle"] = vehicle?.Id,
            ["isKitten"] = kitten != null,
            ["enabled"] = kitten != null && submod.IsEnabled(kitten),
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["gauges"] = new JsonObject
            {
                ["eva"] = GaugeCanvas.IsVisibleInAll(new List<GaugeVisibilityFlag> { GaugeVisibilityFlag.EVA }),
                ["vehicle"] = GaugeCanvas.IsVisibleInAll(new List<GaugeVisibilityFlag> { GaugeVisibilityFlag.Vehicle }),
            },
            ["equipmentSubmissions"] = IronManRenderPatches.EquipmentSubmissions,
            ["probeSkips"] = IronManRenderPatches.ProbeSkips,
        }.ToJsonString();
    }

    [AgentCommand("unscience.hotPursuit",
        Summary = "Hot Pursuit's part-mounted cameras. The panel places one with a mouse pick on a part; this mounts one on a part directly through the same code (a pick cannot be scripted), sets a camera's requested feed size as its size fields and Resize button do, or removes cameras. Returns the main viewport's size and every camera (id, vehicle, part, requested size, the size KSA 6067's FitWithin gives it in this window, the viewport's actual and pending size, visible, status).",
        Params = ["mount:bool - mount a new camera", "vehicle:string - with mount (default: the controlled vehicle)",
            "point:array - with mount: [x, y, z] on the root part, part frame (default [0, 0, 0])",
            "normal:array - with mount: surface normal, part frame (default [1, 0, 0]); the camera sits 15 cm out along it",
            "rotation:array - [x, y, z] degrees for the camera (the panel's rotation fields)",
            "translation:array - [x, y, z] metres for the camera (the panel's offset fields)",
            "camera:int - camera id for width/height/remove (default: the newest)",
            "width:int - requested feed width (64 to 2048)", "height:int - requested feed height (64 to 2048)",
            "remove:bool - remove the camera", "removeAll:bool - remove every camera"])]
    internal static string HotPursuit(string parameters)
    {
        var args = Parse(parameters);
        var submod = HotPursuitSubmod.Instance ?? throw new InvalidOperationException("Hot Pursuit is not initialized");
        string? error = null;
        if (Bool(args, "removeAll") == true)
            foreach (var camera in submod.Cameras.ToArray()) submod.RemoveCamera(camera);
        HotPursuitCamera? entry = null;
        if (Bool(args, "mount") == true)
        {
            var vehicle = FindVehicle(args);
            var normal = Vector(args, "normal") ?? new double3(1, 0, 0);
            if (normal.LengthSquared() <= 0) throw new ArgumentException("normal must not be zero");
            entry = submod.Mount(vehicle, vehicle.Parts.Root, Vector(args, "point") ?? double3.Zero, normal / normal.Length());
            if (entry == null) error = "The normal has no usable tangent basis.";
        }
        else if (Int(args, "camera") is { } id)
            entry = submod.Cameras.FirstOrDefault(c => c.Id == id) ?? throw new ArgumentException($"no camera {id}");
        else entry = submod.Cameras.LastOrDefault();

        if (entry != null)
        {
            if (Vector(args, "rotation") is { } rotation) entry.RotationDeg = rotation;
            if (Vector(args, "translation") is { } translation) entry.Translation = translation;
            if (Int(args, "width") != null || Int(args, "height") != null)
                HotPursuitSubmod.Resize(entry, Int(args, "width") ?? entry.Width, Int(args, "height") ?? entry.Height);
            if (Bool(args, "remove") == true) submod.RemoveCamera(entry);
        }
        return new JsonObject
        {
            ["error"] = error,
            ["main"] = Numbers(ViewportRegistry.MainViewport.Size),
            ["cameras"] = new JsonArray(submod.Cameras.Select(c => (JsonNode)new JsonObject
            {
                ["id"] = c.Id,
                ["vehicle"] = c.VehicleId,
                ["part"] = c.Part?.Id,
                ["requested"] = new JsonArray(c.Width, c.Height),
                ["fitted"] = Numbers(HotPursuitSubmod.FittedSize(c)),
                ["size"] = c.Viewport == null ? null : Numbers(c.Viewport.Size),
                ["pending"] = c.Viewport == null ? null : Numbers(c.Viewport.PendingSize),
                ["resizePending"] = c.ResizePending,
                ["open"] = c.Viewport != null,
                ["visible"] = c.Visible,
                ["status"] = c.Status,
            }).ToArray()),
        }.ToJsonString();
    }

    [AgentCommand("unscience.pebbles",
        Summary = "Pebbles' ground clutter replacement, driven as its panel does: pick a planet and a stock mesh (which gets the panel's source-colour material) and Apply to planet over some or all clutter types; or Restore. Returns the controller's status and faults, the planets it knows, a few mesh ids, every applied record (planet, status, types, materials, source-colour materials, vertices), and how many shader cache keys got Pebbles' own source-colour id and how many source-colour shaders compiled (KSA 6033).",
        Params = ["body:string - planet id", "mesh:string - mesh id to place (default: the first the registry lists)",
            "targets:array - clutter type names (default: every type)", "apply:bool - Apply to planet", "restore:bool - Restore the planet"])]
    internal static string Pebbles(string parameters)
    {
        var args = Parse(parameters);
        var submod = RequireSubmod<PebblesSubmod>();
        var controller = submod.Controller;
        string? body = Text(args, "body");
        if (Bool(args, "restore") == true)
            controller.QueueRestore(body ?? throw new ArgumentException("restore needs body"));
        if (Bool(args, "apply") == true)
        {
            if (body == null) throw new ArgumentException("apply needs body");
            if (submod.Assets.MeshIds.Length == 0) submod.Assets.Refresh();
            string mesh = Text(args, "mesh") ?? submod.Assets.MeshIds.FirstOrDefault()
                ?? throw new InvalidOperationException("the mesh registry is empty");
            var targets = args["targets"] is JsonArray list ? list.Select(n => n!.GetValue<string>()).ToArray() : Array.Empty<string>();
            submod.ReplaceFromAgent(body, mesh, targets);
        }
        return new JsonObject
        {
            ["status"] = controller.Status,
            ["faults"] = Strings(controller.Faults),
            ["bodies"] = Strings(controller.BodyIds),
            ["meshes"] = submod.Assets.MeshIds.Length,
            ["someMeshes"] = Strings(submod.Assets.MeshIds.Take(8)),
            ["live"] = new JsonArray(controller.Live.Select(r => (JsonNode)new JsonObject
            {
                ["body"] = r.BodyId,
                ["status"] = r.Status,
                ["types"] = r.EcotypeCount,
                ["materials"] = r.MaterialCount,
                ["sourceColorMaterials"] = r.Resources?.Graph.SourceColorMaterials.Count ?? 0,
                ["vertices"] = r.VertexCount,
            }).ToArray()),
            ["sourceColorKeys"] = ClutterHooks.SourceColorKeys,
            ["sourceColorCompiles"] = ClutterHooks.SourceColorCompiles,
        }.ToJsonString();
    }

    [AgentCommand("unscience.cooler",
        Summary = "The Beverage Cooler part as the game loaded it: each variant's Habitat MaxMeals from its template (12 since KSA 5991 capped meals by MaxMeals), and for every live cooler habitat on a vehicle the full load the game computes (meals, CO2 canisters).",
        Params = ["vehicle:string - only this vehicle's habitats (default: every vehicle)"])]
    internal static string Cooler(string parameters)
    {
        var args = Parse(parameters);
        var templates = new JsonObject();
        foreach (string id in new[] { "Unscience_Cooler_Red", "Unscience_Cooler_StainlessSteel" })
        {
            PartTemplate? template = null;
            try { template = ModLibrary.Get<PartTemplate>(id); }
            catch (Exception) { /* reported as missing below */ }
            var habitat = template?.Components.OfType<HabitatTemplate>().FirstOrDefault();
            templates[id] = template == null ? null : new JsonObject
            {
                ["maxMeals"] = habitat?.MaxMeals,
                ["passesSurfaceAttachments"] = habitat?.PassesSurfaceAttachments,
            };
        }
        var vehicles = Text(args, "vehicle") != null
            ? new List<Vehicle> { FindVehicle(args) }
            : VehicleProvider.GetAllVehicles(includeDebris: true);
        var live = new JsonArray();
        foreach (var vehicle in vehicles)
        {
            foreach (var habitat in vehicle.Parts.Modules.Get<Habitat>())
            {
                // A habitat module may sit on a subpart; the cooler is the full part.
                string template = habitat.Parent.FullPart.Template.Id;
                if (!template.StartsWith("Unscience_Cooler_", StringComparison.Ordinal)) continue;
                habitat.ComputeFullLoad(out int meals, out int canisters);
                live.Add(new JsonObject
                {
                    ["vehicle"] = vehicle.Id,
                    ["part"] = template,
                    ["maxMeals"] = habitat.MaxMeals,
                    ["fullLoadMeals"] = meals,
                    ["fullLoadCanisters"] = canisters,
                });
            }
        }
        return new JsonObject { ["templates"] = templates, ["live"] = live }.ToJsonString();
    }
}
