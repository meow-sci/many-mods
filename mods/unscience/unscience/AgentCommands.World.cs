using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.DohLib;
using MeowSci.DohLib.Spawning;
using MeowSci.HotPursuitLib;
using MeowSci.KsaAbstractions;
using MeowSci.KittenAnimationsLib;
using MeowSci.PebblesLib;

namespace MeowSci.Unscience;

// Kittens, cameras and clutter: DOH (kittens for the other tests), Hot Pursuit and Pebbles. See AgentCommands.cs for
// how the harness calls these.
internal static partial class AgentCommands
{
    [AgentCommand("unscience.dance", Summary = "Inspect or start the selected EVA kitten's five-second Blender demo.",
        Params = ["play:bool - restart Windmill Floss"])]
    internal static string Dance(string parameters)
    {
        var state = RequireSubmod<KittenAnimationsSubmod>().InspectDance(Bool(Parse(parameters), "play") == true);
        return new JsonObject { ["active"] = state.Active, ["length"] = state.Length, ["sample"] = state.Sample }.ToJsonString();
    }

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

    [AgentCommand("unscience.hotPursuit",
        Summary = "Hot Pursuit's part-mounted cameras. The panel places one with a mouse pick on a part; this mounts one on a part directly through the same code (a pick cannot be scripted), sets a camera's requested feed size as its size fields and Resize button do, or removes cameras. Returns the main viewport's size and every camera (id, vehicle, part, requested size, the size KSA 6067's FitWithin gives it in this window, the viewport's actual and pending size, shown: the content size of its stock window, which KSA 6067 draws the picture at, visible, status).",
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
                ["shown"] = ShownSize(c.Viewport),
                ["resizePending"] = c.ResizePending,
                ["open"] = c.Viewport != null,
                ["visible"] = c.Visible,
                ["status"] = c.Status,
            }).ToArray()),
        }.ToJsonString();
    }

    /// <summary>The content size of a feed's stock window, which KSA 6067 draws the picture at; null before it is drawn.</summary>
    private static JsonArray? ShownSize(IGameViewport? viewport)
    {
        if (viewport == null) return null;
        var window = Brutal.ImGuiApi.ImGui.Internal.FindWindowByName(viewport.Name);
        if (window.IsNull()) return null;
        var region = window.ContentRegionRect;
        return new JsonArray((int)(region.Max.X - region.Min.X), (int)(region.Max.Y - region.Min.Y));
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
}
