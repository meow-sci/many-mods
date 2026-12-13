using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Force;
using Purr2D2.Rendering;
using Purr2D2.Slicing;

namespace Purr2D2.Runtime;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread at its
// simulation point, passing the call's parameters as JSON text and taking JSON text back. Without a harness they are
// never called. Scenarios: tests/game/scenarios; docs/game-tests.md.

/// <summary>What a test run can ask and tell Purr2D2 without a mouse.</summary>
internal static class AgentCommands
{
    private const double DefaultStandoff = 1.6, DefaultAimHeight = .6;
    private static readonly List<ClutterForceTarget> ListedClutter = [];
    private static readonly AgentViewOwner ViewOwner = new();

    [AgentCommand("purr2d2.frames",
        Summary = "Records how long every frame takes, to find hitches: start, play, then read. Returns the number of frames, the median, 99th percentile and longest in ms, how many were over 'over' ms longer than the median, allocations, collections and their pause, the whole main thread's and all threads', and the longest frames with what was in them: the parts of the game's and the mod's update, compilation, pause, allocations, and the steps of cuts reached in them (of the last 32 cuts).",
        Params = ["start:bool - start a new recording (up to 16,384 frames)", "over:number - ms over the median that count as a hitch (default 4)", "max:int - longest frames to return (default 12)"])]
    internal static string Frames(string parameters)
    {
        var args = Parse(parameters);
        if (Bool(args, "start", false)) { FrameRecorder.Start(); return new JsonObject { ["recording"] = true }.ToJsonString(); }
        var frames = FrameRecorder.Stop().ToArray();
        FrameRecorder.Clear();
        if (frames.Length == 0) return new JsonObject { ["frames"] = 0 }.ToJsonString();
        static double Ms(long ticks) => Math.Round(ticks * 1000d / System.Diagnostics.Stopwatch.Frequency, 2);
        var lengths = frames.Select(f => f.End - f.Start).Order().ToArray();
        double median = Ms(lengths[lengths.Length / 2]), over = args["over"]?.GetValue<double>() ?? 4;
        var longest = new JsonArray();
        foreach (var frame in frames.OrderByDescending(f => f.End - f.Start).Take((int)(args["max"]?.GetValue<double>() ?? 12)))
        {
            var steps = new JsonObject();
            for (int i = 0; i < (int)FrameStep.Count; i++) steps[JsonNamingPolicy.CamelCase.ConvertName(((FrameStep)i).ToString())] = Ms(frame.Steps[i]);
            longest.Add(new JsonObject
            {
                ["at"] = Math.Round(Ms(frame.Start - frames[0].Start) / 1000, 2), ["ms"] = Ms(frame.End - frame.Start), ["steps"] = steps,
                ["jitMs"] = Math.Round(frame.Jit / 1e4, 2), ["pauseMs"] = Math.Round(frame.Pause / 1e4, 2), ["collections"] = frame.Collections,
                ["mainKb"] = frame.AllocatedHere / 1024, ["allKb"] = frame.Allocated / 1024,
                ["cuts"] = string.Join(", ", SliceTimeline.Between(frame.Start, frame.End)),
            });
        }
        return new JsonObject
        {
            ["frames"] = frames.Length, ["seconds"] = Math.Round(Ms(frames[^1].End - frames[0].Start) / 1000, 1), ["medianMs"] = median,
            ["p99Ms"] = Ms(lengths[(int)(lengths.Length * .99)]), ["maxMs"] = Ms(lengths[^1]), ["hitches"] = lengths.Count(l => Ms(l) > median + over),
            ["meanMs"] = Ms((frames[^1].End - frames[0].Start) / frames.Length), ["vehicleWaitMs"] = Ms(frames.Sum(f => f.Steps[(int)FrameStep.VehicleWait]) / frames.Length),
            ["settledMaxMs"] = Ms(frames.Max(f => f.Steps[(int)FrameStep.Settled])), ["collections"] = frames.Sum(f => f.Collections),
            ["pauseMs"] = Math.Round(frames.Sum(f => f.Pause) / 1e4, 1), ["mainMb"] = Math.Round(frames.Sum(f => f.AllocatedHere) / 1048576d, 2),
            ["allMb"] = Math.Round(frames.Sum(f => f.Allocated) / 1048576d, 2), ["longest"] = longest,
        }.ToJsonString();
    }

    [AgentCommand("purr2d2.pieces",
        Summary = "What sliced pieces take on disk (saves with a piece file, files left by older versions, bytes), the setting that saves them, how many pieces the last loaded save needed, read from disk and went without, how many kittens have saber choices, and the last message of the settings window's Saved Games section.",
        Params = ["save:bool - set 'Save sliced pieces' first", "delete:bool - delete every saved piece first, as the window's button does",
            "relabel:string - first make this save look written by another version of the mod's save data", "version:int - which one, counted from the current (default -1, the one before)"])]
    internal static string Pieces(string parameters)
    {
        var args = Parse(parameters);
        return Runtime().AgentPieces(args["save"]?.GetValue<bool>(), Bool(args, "delete", false),
            args["relabel"]?.GetValue<string>(), args["version"]?.GetValue<int>() ?? -1).ToJsonString();
    }

    [AgentCommand("purr2d2.state",
        Summary = "Purr2D2's state: native hook readiness (clutter tint and foliage shaders, foliage material, mesh growth, environment lights, clutter coverage), the runtime (enabled, controlled kitten, blade, slice reach, selection, slice status and errors, workers), the slice resources (arena use and capacity, growth count and status, fragment templates, uploads) and every vessel made of generated fragments in the current system (parts, debris, situation, mass, distance and speed from the kitten, collider modules, tinted and foliage meshes), with totals.")]
    internal static string State()
    {
        var tint = ClutterTintShader.Status;
        var foliage = ClutterFoliageMaterial.Compatibility;
        var assets = RuntimeFragmentAssets.AgentStatus;
        var usage = RuntimeFragmentAssets.GetUsage();
        var runtime = GameHooks.Runtime;
        var fragments = new JsonArray();
        int fragmentParts = 0, tinted = 0, foliageMeshes = 0, withColliders = 0, debris = 0;
        var owner = runtime?.AgentOwner;
        if (Universe.CurrentSystem is { } system)
            foreach (var item in system.All.AsSpan())
            {
                if (item is not Vehicle vehicle || vehicle is KittenEva || vehicle.IsDisposed
                    || vehicle.Parts is not { IsDisposed: false } tree) continue;
                int generated = 0, parts = 0, colliders = 0, tintedParts = 0, foliageParts = 0;
                var meshes = new List<string>();
                foreach (var part in tree.Parts)
                {
                    parts++;
                    if (part.Template?.Id is not { } id || !RuntimeFragmentAssets.IsGeneratedTemplate(id)) continue;
                    generated++;
                    colliders += part.Modules.Get<ColliderModule>().Length;
                    foreach (var node in new[] { part }.Concat(part.SubParts.ToArray()))
                        foreach (var model in node.Modules.Get<PartModelModule>())
                        {
                            string? mesh = model.PartModel.Template.Mesh?.Ref;
                            if (ClutterSurfaceTint.TryRead(mesh, out _, out uint luminosity) && luminosity != 0) tintedParts++;
                            if (ClutterFoliageSurface.IsMesh(mesh)) foliageParts++;
                            meshes.Add(mesh ?? "");
                        }
                }
                if (generated == 0) continue;
                fragmentParts += generated; tinted += tintedParts; foliageMeshes += foliageParts;
                if (colliders > 0) withColliders++;
                if (vehicle.IsDebris) debris++;
                var entry = new JsonObject
                {
                    ["id"] = vehicle.Id,
                    ["parts"] = parts,
                    ["generatedParts"] = generated,
                    ["colliderModules"] = colliders,
                    ["tintedMeshes"] = tintedParts,
                    ["foliageMeshes"] = foliageParts,
                    ["meshes"] = new JsonArray(meshes.Take(6).Select(m => (JsonNode)m).ToArray()),
                    ["debris"] = vehicle.IsDebris,
                    ["situation"] = vehicle.Situation.ToString(),
                    ["mass"] = Math.Round(vehicle.TotalMass, 3),
                };
                if (owner is { IsDisposed: false } && ReferenceEquals(owner.Parent, vehicle.Parent))
                {
                    entry["distance"] = Math.Round((vehicle.GetPositionCci() - owner.GetPositionCci()).Length(), 3);
                    entry["relativeSpeed"] = Math.Round((vehicle.GetVelocityCci() - owner.GetVelocityCci()).Length(), 3);
                }
                fragments.Add(entry);
            }
        var state = new JsonObject
        {
            ["game"] = typeof(Program).Assembly.GetName().Version?.ToString(),
            ["hooks"] = new JsonObject
            {
                ["clutterTintReady"] = ClutterTintShader.Ready,
                ["clutterTintFailed"] = tint.Failed,
                ["foliageReady"] = ClutterTintShader.FoliageReady,
                ["foliageFailed"] = tint.FoliageFailed,
                ["foliageColor"] = tint.FoliageColor,
                ["foliagePrepass"] = tint.FoliagePrepass,
                ["foliageCsm"] = tint.FoliageCsm,
                ["foliagePointShadow"] = tint.FoliagePointShadow,
                ["foliageMainCompatible"] = foliage.Main,
                ["foliageRaytracedCompatible"] = foliage.Raytraced,
                ["fragmentAssetsInstalled"] = assets.Installed,
                ["fragmentArenaInitialized"] = assets.Initialized,
                ["growthUnsafe"] = assets.GrowthUnsafe,
                ["environmentLightsCompatible"] = EnvironmentLightingPatch.Compatible,
                ["environmentLightsUnavailable"] = EnvironmentLightingPatch.UnavailableReason,
            },
            ["reportedErrors"] = SaberRuntime.ReportedErrors,
            ["lastReportedError"] = SaberRuntime.LastReportedError,
            ["kitten"] = (Program.ControlledVehicle as KittenEva)?.Id,
            ["runtime"] = runtime?.AgentRuntimeState(),
            ["resources"] = new JsonObject
            {
                ["vertexBytesUsed"] = usage.VertexBytesUsed,
                ["vertexBytesCapacity"] = usage.VertexBytesCapacity,
                ["indexBytesUsed"] = usage.IndexBytesUsed,
                ["indexBytesCapacity"] = usage.IndexBytesCapacity,
                ["globalVertexBufferBytes"] = usage.GlobalVertexBufferBytes,
                ["globalIndexBufferBytes"] = usage.GlobalIndexBufferBytes,
                ["runtimeTemplates"] = usage.RuntimeTemplateCount,
                ["preparedCache"] = usage.PreparedCacheCount,
                ["failedPreparations"] = usage.FailedPreparationCount,
                ["activeUploads"] = usage.ActiveUploadJobs,
                ["growthEnabled"] = usage.GrowthEnabled,
                ["growthCount"] = usage.GrowthCount,
                ["growthPending"] = usage.GrowthPending || assets.AgentGrowthPending,
                ["growthStatus"] = usage.GrowthStatus,
            },
            ["fragments"] = fragments,
            ["fragmentVessels"] = fragments.Count,
            ["fragmentParts"] = fragmentParts,
            ["fragmentVesselsWithColliders"] = withColliders,
            ["fragmentDebrisVessels"] = debris,
            ["tintedMeshes"] = tinted,
            ["foliageMeshes"] = foliageMeshes,
            ["secondaryView"] = ViewOwner.Describe(),
        };
        return state.ToJsonString();
    }

    [AgentCommand("purr2d2.perf",
        Summary = "Where slice time goes and purr2d2's game-profiler rows. slices: the last cuts, newest first, each with its kind (assisted, contact, tree, rock), target, outcome, fragments, source triangles, upload bytes, and per step (captured, calculated, loaded, uploadStarted, prepared, isolated, committed) the ms since the player asked and the settled updates since it started; calculated and loaded happen on a worker. gameProfiler: the mod's rows in View > Profiler, recorded only while that window is open.",
        Params = ["max:int - slices to return, newest first (default 8, at most 32)", "reset:bool - forget the kept slices after reading"])]
    internal static string Perf(string parameters)
    {
        var args = Parse(parameters);
        int max = Math.Clamp((int)(args["max"]?.GetValue<double>() ?? 8), 1, 32);
        var slices = new JsonArray();
        foreach (var timeline in SliceTimeline.Latest().Take(max))
        {
            var ms = new JsonObject(); var frames = new JsonObject();
            for (var mark = SliceMark.Begun; mark < SliceMark.Count; mark++)
            {
                double at = timeline.Ms(mark);
                if (double.IsNaN(at)) continue;
                string name = JsonNamingPolicy.CamelCase.ConvertName(mark.ToString());
                ms[name] = Math.Round(at, 2); frames[name] = timeline.Frame(mark);
            }
            var steps = new JsonObject();
            foreach (var (name, step) in timeline.UploadSteps ?? new Dictionary<string, (int, double, double)>())
                steps[name] = new JsonObject { ["count"] = step.Count, ["totalMs"] = Math.Round(step.TotalMs, 3), ["maxMs"] = Math.Round(step.MaximumMs, 3) };
            slices.Add(new JsonObject
            {
                ["kind"] = timeline.Kind, ["target"] = timeline.Target, ["outcome"] = timeline.Outcome,
                ["fragments"] = timeline.Fragments, ["sourceTriangles"] = timeline.SourceTriangles,
                ["uploadBytes"] = timeline.UploadBytes, ["ms"] = ms, ["frames"] = frames, ["uploadSteps"] = steps,
            });
        }
        if (Bool(args, "reset", false)) SliceTimeline.Reset();
        return new JsonObject { ["slices"] = slices, ["gameProfiler"] = Purr2D2Profiler.Report() }.ToJsonString();
    }

    [AgentCommand("purr2d2.kitten",
        Summary = "An EVA kitten to test with, whatever ran before: the controlled kitten; else the first EVA kitten in the system, which becomes controlled; else an EVA (the game's own door path) from the first occupied seat of a vessel, which arrives a few frames later. Returns what was done and the kitten's id once there is one.",
        Params = ["from:string - vessel to leave when no EVA kitten exists (default: the controlled vessel)"])]
    internal static string Kitten(string parameters)
    {
        var args = Parse(parameters);
        if (Program.ControlledVehicle is KittenEva { IsDisposed: false } controlled)
            return new JsonObject { ["action"] = "controlled", ["kitten"] = controlled.Id }.ToJsonString();
        if (Universe.CurrentSystem is { } system)
            foreach (var item in system.All.AsSpan())
                if (item is KittenEva { IsDisposed: false } kitten)
                {
                    Program.ControlledVehicle = kitten;
                    Program.MainViewport.BaseCamera.SetFollow(kitten, tidalLocking: false, changeControl: false, alert: false);
                    return new JsonObject { ["action"] = "switched", ["kitten"] = kitten.Id }.ToJsonString();
                }
        var vehicle = Str(args, "from") is { } id ? FindVehicle(id) : Program.ControlledVehicle
            ?? throw new ArgumentException("There is no vessel to leave.");
        foreach (var zone in vehicle.Parts.EnsureHabitatZones())
            foreach (var seat in zone.Seats)
            {
                if (seat.AssignedKittenHash == KeyHash.Zero) continue;
                var result = EVADoor.PerformEvaForSeat(vehicle, seat);
                return new JsonObject { ["action"] = "eva", ["from"] = vehicle.Id, ["request"] = result.ToString(), ["kitten"] = null }.ToJsonString();
            }
        throw new ArgumentException($"'{vehicle.Id}' has no seated kitten.");
    }

    [AgentCommand("purr2d2.equip",
        Summary = "Switches Purr2D2 on (as its game menu does) and equips or stows the controlled EVA kitten's saber (as the overlay's equip button does); the blade is lit by purr2d2.slice. Returns purr2d2.state's runtime.",
        Params = ["enabled:bool - the mod switch (default true)", "saber:bool - equip (true, default) or stow the saber"])]
    internal static string Equip(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        string? error = runtime.AgentEquip(Bool(args, "enabled", true), Bool(args, "saber", true));
        if (error != null) throw new ArgumentException(error);
        return runtime.AgentRuntimeState().ToJsonString();
    }

    [AgentCommand("purr2d2.window",
        Summary = "Shows or hides Purr2D2's console-style windows: the settings window (as Mods > purr2d2 > Settings does) on one of its rail sections, and the kitten saber window for the controlled EVA kitten (as clicking its kitten list row does). Needs Purr2D2 on (purr2d2.equip). Returns purr2d2.state's runtime (windows: shown, section, drawn and window rects).",
        Params = ["settings:bool - the settings window (default true)",
            "section:string - BLADE, FURCE, KITTEN, HUD, SLICING, MEMORY or DEBUG (default: unchanged)",
            "kittenSaber:bool - the kitten saber window for the controlled kitten (default false)"])]
    internal static string Window(string parameters)
    {
        var args = Parse(parameters);
        var runtime = Runtime();
        string? error = runtime.AgentWindows(Bool(args, "settings", true), args["section"]?.GetValue<string>(),
            Bool(args, "kittenSaber", false));
        if (error != null) throw new ArgumentException(error);
        return runtime.AgentRuntimeState().ToJsonString();
    }

    [AgentCommand("purr2d2.parts",
        Summary = "The parts of a vessel, nearest the controlled kitten first: index (for purr2d2.approach and purr2d2.slice), template id, name, distance from the kitten and height above it.",
        Params = ["vehicle:string! - vessel id", "filter:string - only parts whose template id or name contains this (case-insensitive)", "max:int - at most this many (default 20)"])]
    internal static string Parts(string parameters)
    {
        var args = Parse(parameters);
        var kitten = ControlledKitten();
        var vehicle = FindVehicle(Str(args, "vehicle") ?? throw new ArgumentException("vehicle is required."));
        string? filter = Str(args, "filter");
        var camera = MainCamera();
        var parts = vehicle.Parts.Parts.ToArray();
        var kittenEgo = camera.GetPositionEgo(kitten);
        var up = UpEgo(kitten);
        var list = new List<(int Index, Part Part, double Distance, double Height)>();
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (filter != null && part.Template?.Id?.Contains(filter, StringComparison.OrdinalIgnoreCase) != true
                && part.DisplayName?.Contains(filter, StringComparison.OrdinalIgnoreCase) != true) continue;
            var offset = PartEgo(vehicle, part, camera) - kittenEgo;
            list.Add((i, part, offset.Length(), double3.Dot(offset, up)));
        }
        int max = Int(args, "max", 20);
        return new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["count"] = parts.Length,
            ["parts"] = new JsonArray(list.OrderBy(p => p.Distance).Take(max).Select(p => (JsonNode)new JsonObject
            {
                ["index"] = p.Index,
                ["template"] = p.Part.Template?.Id,
                ["name"] = p.Part.DisplayName,
                ["distance"] = Math.Round(p.Distance, 3),
                ["height"] = Math.Round(p.Height, 3),
            }).ToArray()),
        }.ToJsonString();
    }

    [AgentCommand("purr2d2.clutter",
        Summary = "Ground objects (rocks, trees) near the controlled kitten from the native clutter physics, nearest along the ground first: index (for purr2d2.approach and purr2d2.slice), name, horizontal distance, distance and height of the collider centre, dynamic or static. The list is kept for the index.",
        Params = ["radius:number - metres around the kitten to the collider centres, 1 to 50 (default 30)", "max:int - at most this many (default 12)", "filter:string - only names containing this (case-insensitive)"])]
    internal static string Clutter(string parameters)
    {
        var args = Parse(parameters);
        var kitten = ControlledKitten();
        double radius = Num(args, "radius", 30);
        int max = Int(args, "max", 12);
        string? filter = Str(args, "filter");
        var found = new List<ClutterForceCandidate>();
        if (!ClutterForceTargets.GatherNear(kitten, kitten.GetPositionCci(), radius, found, ForceCaptureLimitsMaximum, out string reason))
            throw new ArgumentException(reason.Length > 0 ? reason : "Ground objects cannot be queried here.");
        ListedClutter.Clear();
        var result = new JsonArray();
        var kittenCci = kitten.GetPositionCci();
        var up = kittenCci.NormalizeOrZero();
        // A tree's pose is its collider's centre, high up the trunk: order by the distance along the ground.
        var listed = new List<(ClutterForceTarget Target, double Horizontal, double Height, double Distance)>();
        foreach (var candidate in found)
        {
            var target = candidate.Target;
            if (filter != null && !target.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            if (!target.TryRead(out var rigid)) continue;
            var offset = rigid.Position - kittenCci;
            double height = double3.Dot(offset, up);
            listed.Add((target, (offset - up * height).Length(), height, offset.Length()));
        }
        foreach (var item in listed.OrderBy(i => i.Horizontal).Take(max))
        {
            result.Add(new JsonObject
            {
                ["index"] = ListedClutter.Count,
                ["name"] = item.Target.DisplayName,
                ["horizontal"] = Math.Round(item.Horizontal, 3),
                ["distance"] = Math.Round(item.Distance, 3),
                ["height"] = Math.Round(item.Height, 3),
                ["dynamic"] = item.Target.TryResolveBody(out _),
            });
            ListedClutter.Add(item.Target);
        }
        return new JsonObject { ["count"] = ListedClutter.Count, ["clutter"] = result }.ToJsonString();
    }

    [AgentCommand("purr2d2.approach",
        Summary = "Where to stand to slice a part or a listed ground object: the latitude and longitude standoff metres from it horizontally, on the side of the controlled kitten, for vehicle.place with aboveTerrain. Also its own latitude, longitude and current distance, and the compass heading the kitten looks in.",
        Params = ["vehicle:string - vessel id (with part)", "part:int - part index from purr2d2.parts", "clutter:int - index from the last purr2d2.clutter (instead of vehicle and part)", "standoff:number - metres (default 1.6)", "bearing:number - approach from this compass bearing, degrees, instead of the kitten's side"])]
    internal static string Approach(string parameters)
    {
        var args = Parse(parameters);
        var kitten = ControlledKitten();
        if (kitten.Parent is not Celestial body) throw new ArgumentException("The kitten is not near a body.");
        var targetCci = TargetCci(args, kitten, out string description);
        double standoff = Num(args, "standoff", DefaultStandoff);
        var up = targetCci.NormalizeOrZero();
        double3 away;
        if (args["bearing"] is not null)
        {
            var cci2Ccf = body.GetCci2Ccf();
            var ccf = targetCci.Transform(cci2Ccf).NormalizeOrZero();
            var east = double3.Cross(double3.UnitZ, ccf).NormalizeOrZero();
            var north = double3.Cross(ccf, east).NormalizeOrZero();
            double bearing = Num(args, "bearing", 0) * Math.PI / 180;
            away = (north * Math.Cos(bearing) + east * Math.Sin(bearing)).Transform(cci2Ccf.Inverse());
        }
        else
        {
            var toKitten = kitten.GetPositionCci() - targetCci;
            away = toKitten - up * double3.Dot(toKitten, up);
            if (away.LengthSquared() < 1e-6) away = double3.Cross(up, double3.UnitZ);
        }
        var stand = targetCci + away.NormalizeOrZero() * standoff;
        (double latitude, double longitude) = LatLon(body, stand);
        (double targetLatitude, double targetLongitude) = LatLon(body, targetCci);
        // The kitten keeps the direction it last walked in and turns back to it, so a test has to know where it looks.
        var kittenUp = kitten.GetPositionCci().NormalizeOrZero();
        var poleCci = double3.UnitZ.Transform(body.GetCci2Ccf().Inverse());
        var eastCci = double3.Cross(poleCci, kittenUp).NormalizeOrZero();
        var lookCci = double3.UnitX.Transform(kitten.GetBody2Cci());
        double heading = Math.Atan2(double3.Dot(lookCci, eastCci), double3.Dot(lookCci, double3.Cross(kittenUp, eastCci))) * 180 / Math.PI;
        return new JsonObject
        {
            ["target"] = description,
            ["latitude"] = Math.Round(latitude, 8),
            ["longitude"] = Math.Round(longitude, 8),
            ["targetLatitude"] = Math.Round(targetLatitude, 8),
            ["targetLongitude"] = Math.Round(targetLongitude, 8),
            ["distance"] = Math.Round((targetCci - kitten.GetPositionCci()).Length(), 3),
            ["kittenHeading"] = Math.Round((heading + 360) % 360, 1),
        }.ToJsonString();
    }

    [AgentCommand("purr2d2.face",
        Summary = "Turns the controlled kitten on the ground to look at a part or a listed ground object, or past it by some degrees. It turns over the next second and stays so: a kitten keeps the direction it last walked in, so a direction given to vehicle.place does not last.",
        Params = ["vehicle:string - vessel id (with part)", "part:int - part index from purr2d2.parts", "clutter:int - index from the last purr2d2.clutter (instead of vehicle and part)", "turn:number - degrees to the right of it (default 0)"])]
    internal static string Face(string parameters)
    {
        var args = Parse(parameters);
        var kitten = ControlledKitten();
        if (kitten.Parent is not Celestial body) throw new ArgumentException("The kitten is not near a body.");
        var targetCci = TargetCci(args, kitten, out string description);
        var up = kitten.GetPositionCci().NormalizeOrZero();
        var toward = targetCci - kitten.GetPositionCci();
        toward = (toward - up * double3.Dot(toward, up)).NormalizeOrZero();
        double turn = Num(args, "turn", 0) * Math.PI / 180;
        var look = toward * Math.Cos(turn) + double3.Cross(toward, up) * Math.Sin(turn);
        // The physics worker owns the walking state, with the direction in the body's turning frame; the kitten's own
        // copy is overwritten by it after every step. Commands run while the worker is idle.
        if (typeof(Vehicle).GetField("_threadWorkerUpdateState", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(kitten) is not VehicleUpdateState state)
            throw new ArgumentException("The kitten has no physics state yet, or Vehicle._threadWorkerUpdateState is gone from this game version.");
        state.LocomotionState.FacingDirPhys = float3.Pack(look.Transform(body.GetCci2Ccf()));
        return new JsonObject { ["target"] = description, ["turn"] = Num(args, "turn", 0) }.ToJsonString();
    }

    [AgentCommand("purr2d2.slice",
        Summary = "A player's assisted slice without the mouse: enters slice selection (the overlay's Slice button, which lights the blade) and clicks along a ray from the kitten's chest to a part (its origin plus offset) or a listed ground object (height above its base), through the same selection, reach, clutter and worker path as a click. Returns the request and the runtime; poll purr2d2.state for the result.",
        Params = ["vehicle:string - vessel id (with part)", "part:int - part index from purr2d2.parts", "offset:array - [x, y, z] metres in the part's frame added to its origin", "clutter:int - index from the last purr2d2.clutter (instead of vehicle and part)", "height:number - with clutter: aim at the object's axis this many metres above the kitten's origin (default 0.6)", "fromHeight:number - the ray starts this far above the kitten's origin (default 0.6)", "dryRun:bool - only report what the ray hits first (the Furce picker's nearest vessel part or ground object), slice nothing"])]
    internal static string Slice(string parameters)
    {
        var args = Parse(parameters);
        var kitten = ControlledKitten();
        var runtime = Runtime();
        var targetCci = TargetCci(args, kitten, out string description);
        var upCci = kitten.GetPositionCci().NormalizeOrZero();
        var fromOffset = upCci * Num(args, "fromHeight", .6);
        var fromCci = kitten.GetPositionCci() + fromOffset;
        var direction = (targetCci - fromCci).NormalizeOrZero();
        if (direction.LengthSquared() < .5) throw new ArgumentException("The target is at the ray's start.");
        var hit = Pick(kitten, fromOffset, direction);
        if (Bool(args, "dryRun", false))
            return new JsonObject { ["target"] = description, ["distance"] = Math.Round((targetCci - fromCci).Length(), 3), ["hit"] = hit }.ToJsonString();
        string? error = runtime.AgentSlice(fromOffset, direction);
        if (error != null) throw new ArgumentException(error);
        return new JsonObject
        {
            ["target"] = description,
            ["distance"] = Math.Round((targetCci - fromCci).Length(), 3),
            ["hit"] = hit,
            ["runtime"] = runtime.AgentRuntimeState(),
        }.ToJsonString();
    }

    [AgentCommand("purr2d2.swing",
        Summary = "A player's manual swing without the mouse: holds the overlay's SWING circle and drags along a path, through the same press, drag, pose, contact and cut code as a hand. Returns at once; purr2d2.swings gives the result when it is done.",
        Params = ["path:array! - [[seconds, x, y], ...]: where the pointer is after that many seconds, from the circle's centre (0, 0) to its edge (length 1), x to the right, y down; released at the last point", "mouseHz:number - pointer events per second (default 0: one each frame)", "tail:number - seconds to go on recording after the release (default 0.5)"])]
    internal static string Swing(string parameters)
    {
        var args = Parse(parameters);
        if (args["path"] is not JsonArray { Count: > 1 } points) throw new ArgumentException("path needs at least two points.");
        var path = points.Select(p => (Time: p![0]!.GetValue<double>(), Offset: new float2((float)p[1]!.GetValue<double>(), (float)p[2]!.GetValue<double>()))).ToArray();
        for (int i = 1; i < path.Length; i++) if (path[i].Time <= path[i - 1].Time) throw new ArgumentException("path times must increase.");
        double hz = Num(args, "mouseHz", 0);
        string? error = Runtime().AgentSwing(path, hz > 0 ? 1 / hz : 0, Num(args, "tail", .5));
        if (error != null) throw new ArgumentException(error);
        return new JsonObject { ["started"] = true, ["seconds"] = path[^1].Time }.ToJsonString();
    }

    [AgentCommand("purr2d2.swings",
        Summary = "The result of the last purr2d2.swing, with done false while it runs: frames and their length, events (contact, cut started, declined and why, slice status) and, worked out afterwards triangle by triangle, the frames in which the held blade really went through a vessel's mesh, with what the mod was doing in them (watching, waiting, cutting, ...), and how many strokes went through something (strokes) without being seen (missedStrokes).",
        Params = ["trace:bool - every frame: seconds, ms, held, x, y, state, part touched, detection ms, meshes tested (default false)", "totals:bool - instead, the sums of every swing whose result was read (default false)", "reset:bool - start those sums anew after this (default false)"])]
    internal static string Swings(string parameters)
    {
        var args = Parse(parameters);
        bool reset = Bool(args, "reset", false);
        return (reset || Bool(args, "totals", false) ? Runtime().AgentSwingTotals(reset) : Runtime().AgentSwingResult(Bool(args, "trace", false))).ToJsonString();
    }

    [AgentCommand("purr2d2.growth",
        Summary = "Forces one growth of the shared mesh buffers: asks for a vertex range just larger than the slice arena's largest free one, which the next audited frame boundary grows exactly as for a slice upload that does not fit. Needs Purr2D2 switched on. Returns the resources before, and the least growth count and capacity after.",
        Params = [])]
    internal static string Growth()
    {
        if (GameHooks.Runtime is not { } runtime || !runtime.AgentRuntimeState()["enabled"]!.GetValue<bool>())
            throw new ArgumentException("Purr2D2 is not enabled; call purr2d2.equip first.");
        string? error = RuntimeFragmentAssets.RequestAgentGrowth();
        if (error != null) throw new ArgumentException(error);
        var usage = RuntimeFragmentAssets.GetUsage();
        return new JsonObject
        {
            ["requested"] = true,
            ["vertexBytesCapacity"] = usage.VertexBytesCapacity,
            ["globalVertexBufferBytes"] = usage.GlobalVertexBufferBytes,
            ["growthCount"] = usage.GrowthCount,
            // For a scenario's min: expectations cannot add.
            ["nextGrowthCount"] = usage.GrowthCount + 1,
            ["nextVertexBytesCapacity"] = usage.VertexBytesCapacity + 1,
        }.ToJsonString();
    }

    [AgentCommand("purr2d2.view",
        Summary = "Opens or closes a secondary game view (the kind a docking camera uses) as an orbit camera on a vessel or kitten, so a picture with the interface shows the scene through a second viewport. Returns the view's state.",
        Params = ["open:bool - open (default true) or close", "target:string - vessel or kitten id to orbit (default the controlled one)", "width:int - pixels (default 640)", "height:int - pixels (default 480)"])]
    internal static string View(string parameters)
    {
        var args = Parse(parameters);
        if (!Bool(args, "open", true)) { ViewportRegistry.ReleaseSecondaryViewport(ViewOwner); return ViewOwner.Describe().ToJsonString(); }
        string? targetId = Str(args, "target");
        var target = targetId == null ? Program.ControlledVehicle : FindVehicle(targetId);
        if (target == null) throw new ArgumentException("There is nothing to follow.");
        if (!ViewportRegistry.TryClaimSecondaryViewport(ViewOwner, out var viewport))
            throw new ArgumentException("No secondary viewport is free.");
        viewport.SetVisible(true);
        viewport.RequestResize(new int2(Int(args, "width", 640), Int(args, "height", 480)));
        viewport.SetCameraMode(CameraMode.Orbit);
        viewport.BaseCamera.SetFollow(target, tidalLocking: false, changeControl: false, alert: false);
        viewport.SetName("Purr2D2 test view");
        return ViewOwner.Describe().ToJsonString();
    }

    // The nearest surface along the ray, from the same native picker the assisted clutter path and the Furce use.
    private static JsonObject Pick(KittenEva kitten, double3 fromOffsetCci, double3 directionCci)
    {
        var snapshot = new ForcePickRay(kitten.System, kitten.Parent, new Ray(fromOffsetCci, directionCci));
        if (!ForceTargeting.TryPick(kitten, snapshot, out var pick, out string reason, clutterTolerance: 0) || pick == null)
            return new JsonObject { ["found"] = false, ["reason"] = reason };
        var from = kitten.GetPositionCci() + fromOffsetCci;
        return new JsonObject
        {
            ["found"] = true,
            ["vehicle"] = pick.Vehicle?.Id,
            ["part"] = pick.Part?.Template?.Id,
            ["clutter"] = pick.Clutter?.DisplayName,
            ["distance"] = Math.Round((pick.HitCci - from).Length(), 3),
        };
    }

    private sealed class AgentViewOwner : IViewportOwner
    {
        internal JsonObject Describe()
        {
            if (!ViewportRegistry.TryGetOwned(this, out var viewport)) return new JsonObject { ["open"] = false };
            return new JsonObject
            {
                ["open"] = true,
                ["visible"] = viewport.Visible,
                ["mode"] = viewport.Mode.ToString(),
                ["following"] = (viewport.BaseCamera.Following as Astronomical)?.Id,
                ["position"] = new JsonArray(Math.Round(viewport.Position.X), Math.Round(viewport.Position.Y)),
                ["size"] = new JsonArray(viewport.Size.X, viewport.Size.Y),
            };
        }
    }

    private const int ForceCaptureLimitsMaximum = Purr2D2.Core.ForceCaptureLimits.Maximum;

    private static double3 TargetCci(JsonObject args, KittenEva kitten, out string description)
    {
        if (args["clutter"] is not null)
        {
            int index = Int(args, "clutter", -1);
            if ((uint)index >= (uint)ListedClutter.Count) throw new ArgumentException("clutter is not an index from the last purr2d2.clutter.");
            var target = ListedClutter[index];
            if (!target.TryRead(out var rigid)) throw new ArgumentException("That ground object is no longer resident; list again.");
            description = target.DisplayName;
            // A tree's or rock's pose is its collider's centre, metres up a tall trunk: aim at the object's axis at
            // a height above the kitten's feet instead, as a player swinging at the trunk would.
            var kittenCci = kitten.GetPositionCci();
            var up = kittenCci.NormalizeOrZero();
            var across = rigid.Position - kittenCci;
            return kittenCci + across - up * double3.Dot(across, up) + up * Num(args, "height", DefaultAimHeight);
        }
        var vehicle = FindVehicle(Str(args, "vehicle") ?? throw new ArgumentException("vehicle and part, or clutter, are required."));
        var parts = vehicle.Parts.Parts;
        int partIndex = Int(args, "part", -1);
        if ((uint)partIndex >= (uint)parts.Length) throw new ArgumentException($"part must be an index below {parts.Length}.");
        var part = parts[partIndex];
        var camera = MainCamera();
        var offset = args["offset"] is JsonArray o && o.Count == 3
            ? new double3(o[0]!.GetValue<double>(), o[1]!.GetValue<double>(), o[2]!.GetValue<double>()) : double3.Zero;
        var vehicleMatrix = vehicle.GetMatrixAsmb2Ego(camera);
        var ego = offset.Transform(part.MatrixAsmb2Ego(in vehicleMatrix));
        description = $"{vehicle.Id}/{partIndex} {part.Template?.Id}";
        if (!ReferenceEquals(vehicle.Parent, kitten.Parent)) throw new ArgumentException("The vessel is not near the kitten's body.");
        return kitten.GetPositionCci() + (ego - camera.GetPositionEgo(kitten)).Transform(kitten.Parent.GetCce2Cci());
    }

    private static double3 PartEgo(Vehicle vehicle, Part part, Camera camera)
    {
        var vehicleMatrix = vehicle.GetMatrixAsmb2Ego(camera);
        return double3.Zero.Transform(part.MatrixAsmb2Ego(in vehicleMatrix));
    }

    private static double3 UpEgo(KittenEva kitten) =>
        kitten.GetPositionCci().NormalizeOrZero().Transform(kitten.Parent.GetCce2Cci().Inverse());

    private static (double Latitude, double Longitude) LatLon(Celestial body, double3 positionCci)
    {
        var ccf = positionCci.Transform(body.GetCci2Ccf());
        return (Celestial.GetLatitudeFromCcf(ccf), Celestial.GetLongitudeFromCcf(ccf));
    }

    private static Vehicle FindVehicle(string id)
    {
        if (Universe.CurrentSystem is { } system)
            foreach (var item in system.All.AsSpan())
                if (item is Vehicle { IsDisposed: false } vehicle && string.Equals(vehicle.Id, id, StringComparison.OrdinalIgnoreCase))
                    return vehicle;
        throw new ArgumentException($"There is no vessel called '{id}'. vehicle.list shows the ids.");
    }

    private static KittenEva ControlledKitten() => Program.ControlledVehicle is KittenEva { IsDisposed: false } kitten ? kitten
        : throw new ArgumentException("The controlled vessel is not an EVA kitten.");

    private static Camera MainCamera() => Program.GetMainCamera() ?? throw new ArgumentException("The main camera is unavailable.");

    private static SaberRuntime Runtime() => GameHooks.Runtime ?? throw new ArgumentException("Purr2D2 is not initialized.");

    private static JsonObject Parse(string parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters)) return new JsonObject();
        try { return JsonNode.Parse(parameters) as JsonObject ?? new JsonObject(); }
        catch (JsonException error) { throw new ArgumentException("Parameters are not JSON: " + error.Message); }
    }

    private static string? Str(JsonObject args, string name) => args[name] is JsonValue v && v.TryGetValue(out string? s) ? s : null;
    private static bool Bool(JsonObject args, string name, bool fallback) => args[name] is JsonValue v && v.TryGetValue(out bool b) ? b : fallback;
    private static double Num(JsonObject args, string name, double fallback)
    {
        if (args[name] is not JsonValue v) return fallback;
        if (v.TryGetValue(out double d) && double.IsFinite(d)) return d;
        throw new ArgumentException(name + " must be a number.");
    }
    private static int Int(JsonObject args, string name, int fallback) => (int)Math.Round(Num(args, name, fallback));
}
