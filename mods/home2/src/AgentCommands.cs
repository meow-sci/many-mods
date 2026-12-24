using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;

namespace MeowSci.Home2;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no harness.
// The harness calls these on the main thread at the simulation point, where vehicles may be created and changed. Without a
// harness they are never called.

/// <summary>What a test run can ask and tell HOME2.</summary>
internal static class AgentCommands
{
    private const string ProbePart = "CoreCommandC_Prefab_ProbeCoreLargeA";

    private static readonly Dictionary<Vehicle, (double3 Axis, double Rpm)> DrumMarks = [];
    private static readonly Dictionary<Vehicle, Vec3> BodyMarks = [];

    [AgentCommand("home2.state", Summary = "The mod's state: startup error, how often each patch ran, faults, settings, warp, and per drum its spin, "
        + "nutation, inertia type, mass, situation, bubble and how many bodies are parked, resting and awake. axisMovedDeg and rpmChange are "
        + "against the last call with mark.",
        Params = ["mark:bool - remember each drum's axis and rpm now", "resetHits:bool - set the patch counters to 0"])]
    internal static string State(string parameters)
    {
        using var p = Parse(parameters);
        if (Flag(p.RootElement, "resetHits") == true)
            Hits.SimPoint = Hits.ParkTick = Hits.PairScan = Hits.DetectCollisions = Hits.Simulate = Hits.ConstrainedStep = Hits.UnconstrainedStep
                = Hits.Followed = Hits.Rewritten = 0;
        bool mark = Flag(p.RootElement, "mark") == true;
        DrumIndex.Refresh();
        var drums = new JsonArray();
        foreach (Vehicle drum in DrumIndex.Vehicles.OrderBy(v => v.Id, StringComparer.Ordinal)) drums.Add(Describe(drum, mark));
        return new JsonObject
        {
            ["startupError"] = Mod.StartupError,
            ["faults"] = Hits.Faults,
            ["lastFault"] = Hits.LastFault,
            ["patches"] = new JsonObject
            {
                ["simPoint"] = Hits.SimPoint,
                ["parkTick"] = Hits.ParkTick,
                ["pairScan"] = Hits.PairScan,
                ["detectCollisions"] = Hits.DetectCollisions,
                ["simulate"] = Hits.Simulate,
                ["constrainedStep"] = Hits.ConstrainedStep,
                ["unconstrainedStep"] = Hits.UnconstrainedStep,
                ["bodiesFollowed"] = Hits.Followed,
                ["bodiesRewritten"] = Hits.Rewritten,
            },
            ["settings"] = Settings(),
            ["time"] = Universe.GetElapsedSeconds(),
            ["speed"] = Universe.GetSimulationSpeed(),
            ["drums"] = drums,
        }.ToJsonString();
    }

    [AgentCommand("home2.launch", Summary = "Puts a turning drum into a circular orbit without the editor, its axis along the orbit's normal, and takes control of it.",
        Params = ["body:string - default: the home body", "altitudeKm:number - default 800; raised to the lowest safe one", "rpm:number - default 2"])]
    internal static string Launch(string parameters)
    {
        using var p = Parse(parameters);
        DrumSpawner.Launched launched = DrumSpawner.Launch(Text(p.RootElement, "body"), Number(p.RootElement, "altitudeKm") ?? DrumSpawner.DefaultAltitudeKm,
            Number(p.RootElement, "rpm") ?? Mod.Dims?.NominalRpm ?? 0.0);
        return new JsonObject
        {
            ["id"] = launched.Drum.Id,
            ["altitudeKm"] = launched.AltitudeM / 1000.0,
            ["safeAltitudeKm"] = launched.SafeAltitudeM / 1000.0,
            ["clamped"] = launched.Clamped,
        }.ToJsonString();
    }

    [AgentCommand("home2.spawn", Summary = "Creates a stock probe core inside the drum, its +X towards the axis.",
        Params = ["what:string - probe", "where:string - floor-mid or axis-centre (default floor-mid)", "x:number - along the axis, m, instead of the place's",
            "radius:number - of its centre, m, instead of the place's", "angleDeg:number - default 0, the middle of a floor facet",
            "motion:string - corotate or inertial; default corotate, on the axis inertial", "drum:string - vehicle id, default the first drum"])]
    internal static string Spawn(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        Vehicle drum = FindDrum(Text(e, "drum"));
        if ((Text(e, "what") ?? "probe") != "probe") throw new ArgumentException("what: only 'probe' for now");
        (double x, double? radius, bool corotate) = (Text(e, "where") ?? "floor-mid") switch
        {
            "floor-mid" => (0.0, (double?)null, true),
            "axis-centre" => (0.0, 0.0, false),
            var other => throw new ArgumentException($"where: '{other}' is not floor-mid or axis-centre"),
        };
        corotate = Text(e, "motion") switch
        {
            null => corotate,
            "corotate" => true,
            "inertial" => false,
            var other => throw new ArgumentException($"motion: '{other}' is not corotate or inertial"),
        };
        Vehicle made = InsideSpawner.SpawnPart(drum, ProbePart, Number(e, "x") ?? x, Number(e, "radius") ?? radius,
            (Number(e, "angleDeg") ?? 0.0) * Math.PI / 180.0, corotate, "home2-probe");
        return new JsonObject { ["id"] = made.Id, ["drum"] = drum.Id, ["inside"] = Describe(Readout.Of(made, drum)) }.ToJsonString();
    }

    [AgentCommand("home2.inside", Summary = "How a body moves in the drum: place in the drum's frame, height of its centre over the floor, gap under its bounding box, "
        + "slip against the wall (m/s), outward speed, felt g beside omega^2 r, park phase and why. movedM is against the last call with mark.",
        Params = ["id:string! - vehicle id", "mark:bool - remember its place now", "drum:string - default the first drum"])]
    internal static string Inside(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle body = FindVehicle(Text(p.RootElement, "id") ?? throw new ArgumentException("id is required"));
        Vehicle drum = FindDrum(Text(p.RootElement, "drum"));
        Readout r = Readout.Of(body, drum);
        JsonObject json = Describe(r);
        if (Flag(p.RootElement, "mark") == true) BodyMarks[body] = r.Position;
        json["movedM"] = BodyMarks.TryGetValue(body, out Vec3 mark) ? (r.Position - mark).Length : null;
        json["id"] = body.Id;
        json["situation"] = body.Situation.ToString();
        ParkView? view = ParkRegistry.View(body);
        json["phase"] = (view?.Phase ?? ParkPhase.Awake).ToString();
        json["reason"] = view?.Reason.ToString();
        json["parks"] = view?.Parks ?? 0;
        json["lastUnpark"] = view?.LastUnpark.ToString();
        json["peakG"] = InsideSpawner.Worker(body).PeakGLoad;
        json["touchedVehicle"] = InsideSpawner.Worker(body).HadVehicleContactThisFrame;
        return json.ToJsonString();
    }

    [AgentCommand("home2.trace", Summary = "With id: records a body's motion in the drum every frame for a while. Without: what was recorded: settledAt "
        + "(seconds from the start until the rest energy stays under the parking limit), the largest slip, outward speed and felt g, the lowest gap, the mean and spread of "
        + "height, slip and felt g over the last quarter, and a thinned list of samples.",
        Params = ["id:string - vehicle id: start", "seconds:number - simulated, default 20", "points:int - samples to list, default 12"])]
    internal static string TraceBody(string parameters)
    {
        using var p = Parse(parameters);
        if (Text(p.RootElement, "id") is { } id)
        {
            Trace.Start(FindVehicle(id), FindDrum(null), Number(p.RootElement, "seconds") ?? 20.0);
            return """{"recording":true}""";
        }
        IReadOnlyList<Readout> all = Trace.Recorded;
        if (all.Count == 0) return """{"samples":0}""";
        double start = all[0].Time;
        int last = all.Count - 1;
        while (last >= 0 && all[last].Energy <= ParkRegistry.Settings.RestEnergy) last--;
        var tail = all.Skip(all.Count * 3 / 4).ToList();
        int points = (int)(Number(p.RootElement, "points") ?? 12);
        var list = new JsonArray();
        for (int i = 0; i < points; i++)
        {
            Readout r = all[(int)((all.Count - 1) * (double)i / Math.Max(points - 1, 1))];
            list.Add(new JsonArray(Math.Round(r.Time - start, 3), Math.Round(r.Gap, 5), Math.Round(r.Slip, 5), Math.Round(r.FeltG, 4), Math.Round(r.Energy, 6)));
        }
        return new JsonObject
        {
            ["recording"] = Trace.Running,
            ["samples"] = all.Count,
            ["seconds"] = all[^1].Time - start,
            ["settledAt"] = last == all.Count - 1 ? null : all[last + 1].Time - start,
            ["maxSlip"] = all.Max(r => r.Slip),
            ["maxOutwardSpeed"] = all.Max(r => r.RadialSpeed),
            ["maxFeltG"] = all.Max(r => r.FeltG),
            ["minGap"] = all.Min(r => r.Gap),
            ["tail"] = new JsonObject
            {
                ["height"] = tail.Average(r => r.Height),
                ["heightSpread"] = tail.Max(r => r.Height) - tail.Min(r => r.Height),
                ["gap"] = tail.Average(r => r.Gap),
                ["slip"] = tail.Average(r => r.Slip),
                ["maxSlip"] = tail.Max(r => r.Slip),
                ["maxEnergy"] = tail.Max(r => r.Energy),
                ["feltG"] = tail.Average(r => r.FeltG),
                ["spinG"] = tail.Average(r => r.SpinG),
            },
            ["columns"] = "seconds, gap m, slip m/s, felt g, rest energy",
            ["list"] = list,
        }.ToJsonString();
    }

    [AgentCommand("home2.measureWarp", Summary = "With speed: sets it and measures the time warp reached over some real seconds, after a warm-up. Without: the last result, "
        + "or running. achieved is simulated over real seconds and fraction of the requested speed; limits counts sub-steps by what the game says shortened them.",
        Params = ["speed:number - start", "seconds:number - real, default 3", "warmUp:number - real seconds not counted, default 2", "drum:string"])]
    internal static string MeasureWarp(string parameters)
    {
        using var p = Parse(parameters);
        if (Number(p.RootElement, "speed") is { } speed)
        {
            if (!(speed > 0)) throw new ArgumentException("speed must be over 0");
            WarpMeter.Start(FindDrum(Text(p.RootElement, "drum")), speed, Number(p.RootElement, "seconds") ?? 3.0, Number(p.RootElement, "warmUp") ?? 2.0);
        }
        if (WarpMeter.Last is not { } r) return new JsonObject { ["running"] = WarpMeter.Running }.ToJsonString();
        return new JsonObject
        {
            ["running"] = false,
            ["requested"] = r.Requested,
            ["achieved"] = r.Achieved,
            ["fraction"] = r.Achieved / r.Requested,
            ["achievedMin"] = Finite(r.AchievedMin),
            ["realSeconds"] = r.RealSeconds,
            ["simSeconds"] = r.SimSeconds,
            ["fps"] = r.Frames / r.RealSeconds,
            ["substepsPerFrame"] = r.SubstepsPerFrame,
            ["solverStepsPerFrame"] = r.SolverStepsPerFrame,
            ["minStep"] = Finite(r.MinStep),
            ["maxStep"] = r.MaxStep,
            ["solverMsPerFrame"] = r.SolverMsPerFrame,
            ["limits"] = new JsonObject(r.Limits.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key, kv.Value))),
            ["mainLimit"] = r.Limits.Count == 0 ? "None" : r.Limits.MaxBy(kv => kv.Value).Key,
            ["speedAtEnd"] = r.SpeedAtEnd,
            ["speedChanged"] = r.SpeedChanged,
        }.ToJsonString();
    }

    [AgentCommand("home2.park", Summary = "Reads the settings after applying any given.",
        Params = ["enabled:bool - freeze bodies at rest to the drum", "freeFlight:bool - true wall distance for loose bodies", "restEnergy:number", "restSeconds:number"])]
    internal static string Park(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        if (Flag(e, "enabled") is { } enabled) ParkRegistry.ParkingEnabled = enabled;
        if (Flag(e, "freeFlight") is { } freeFlight) ParkRegistry.FreeFlightEnabled = freeFlight;
        RestSettings now = ParkRegistry.Settings;
        ParkRegistry.Settings = new RestSettings(Number(e, "restEnergy") ?? now.RestEnergy, Number(e, "restSeconds") ?? now.RestSeconds);
        return Settings().ToJsonString();
    }

    [AgentCommand("home2.unpark", Summary = "Lets one parked body go, or all. They park again after a second at rest. Returns how many were parked.",
        Params = ["id:string - vehicle id, default all"])]
    internal static string Unpark(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle? body = Text(p.RootElement, "id") is { } id ? FindVehicle(id) : null;
        int parked = Vehicles().Count(v => (body == null || v == body) && ParkRegistry.View(v)?.Phase == ParkPhase.Parked);
        ParkRegistry.RequestUnpark(body);
        return new JsonObject { ["unparked"] = parked }.ToJsonString();
    }

    // ---- helpers ------------------------------------------------------------------------------------

    private static JsonObject Settings() => new()
    {
        ["parking"] = ParkRegistry.ParkingEnabled,
        ["freeFlight"] = ParkRegistry.FreeFlightEnabled,
        ["restEnergy"] = ParkRegistry.Settings.RestEnergy,
        ["restSeconds"] = ParkRegistry.Settings.RestSeconds,
    };

    private static JsonObject Describe(Vehicle drum, bool mark)
    {
        ReadOnlyPhysicsStates states = drum.GetPhysicsStates();
        double3 rates = drum.BodyRates;
        double3 axis = new double3(1, 0, 0).Transform(drum.Body2Cce);
        double rpm = DrumDims.OmegaToRpm(rates.Length());
        if (mark) DrumMarks[drum] = (axis, rpm);
        bool marked = DrumMarks.TryGetValue(drum, out var from);
        PrincipalAxes principal = VehiclePropertiesEx.SolvePrincipalAxes(in states.Props.TotalMassPropsAsmb.Props.Inertia);
        PhysicsBubble? bubble = InsideSpawner.Worker(drum).Bubble;
        var phases = new Dictionary<ParkPhase, int>();
        if (bubble != null)
            foreach (VehicleUpdateState member in ParkPatches.VehiclesOf(bubble))
                if (member.ReadOnlyVehicle != drum)
                {
                    ParkPhase phase = ParkRegistry.View(member.ReadOnlyVehicle)?.Phase ?? ParkPhase.Awake;
                    phases[phase] = phases.GetValueOrDefault(phase) + 1;
                }
        return new JsonObject
        {
            ["id"] = drum.Id,
            ["rpm"] = rpm,
            ["rpmChange"] = marked ? rpm / from.Rpm - 1.0 : null,
            ["bodyRates"] = new JsonArray(rates.X, rates.Y, rates.Z),
            ["nutationDeg"] = Math.Atan2(Math.Sqrt(rates.Y * rates.Y + rates.Z * rates.Z), Math.Abs(rates.X)) * 180 / Math.PI,
            ["axisCce"] = new JsonArray(axis.X, axis.Y, axis.Z),
            // The sine of a small angle: the cosine cannot tell anything under 1e-6 degrees from 0.
            ["axisMovedDeg"] = marked ? Math.Asin(Math.Min(double3.Cross(axis, from.Axis).Length(), 1.0)) * 180 / Math.PI : null,
            ["inertiaType"] = principal.InertiaType.ToString(),
            ["mass"] = states.Props.TotalMass,
            ["situation"] = drum.Situation.ToString(),
            ["onRails"] = drum.Situation.IsOnRails(),
            ["altitudeKm"] = (drum.Orbit.StateVectors.PositionCci.Length() - drum.Parent.MeanRadius) / 1000.0,
            ["period"] = drum.Orbit.Period,
            ["boundingRadius"] = drum.BoundingSphereRadiusBody,
            ["bubbleVehicles"] = bubble?.NumVehicles ?? 0,
            ["solverContacts"] = bubble?.ConstraintSim?.IsAnyConstrained ?? false,
            ["parked"] = phases.GetValueOrDefault(ParkPhase.Parked),
            ["resting"] = phases.GetValueOrDefault(ParkPhase.Resting),
            ["awake"] = phases.GetValueOrDefault(ParkPhase.Awake),
        };
    }

    private static JsonObject Describe(in Readout r) => new()
    {
        ["time"] = r.Time,
        ["x"] = r.Position.X,
        ["radius"] = r.Radius,
        ["angleDeg"] = r.AngleDeg,
        ["height"] = r.Height,
        ["gap"] = r.Gap,
        ["slip"] = r.Slip,
        ["outwardSpeed"] = r.RadialSpeed,
        ["turnRate"] = r.TurnRate,
        ["energy"] = r.Energy,
        ["feltG"] = r.FeltG,
        ["spinG"] = r.SpinG,
        ["upAlignment"] = r.UpAlignment,
    };

    private static JsonNode? Finite(double value) => double.IsFinite(value) ? value : null;

    private static IEnumerable<Vehicle> Vehicles()
        => Universe.CurrentSystem == null ? [] : Universe.CurrentSystem.All.AsSpan().ToArray().OfType<Vehicle>().Where(v => !v.IsDisposed);

    private static Vehicle FindVehicle(string id) => Vehicles().FirstOrDefault(v => v.Id == id) ?? throw new ArgumentException($"no vehicle '{id}'");

    private static Vehicle FindDrum(string? id)
    {
        DrumIndex.Refresh();
        return DrumIndex.Vehicles.Where(v => id == null || v.Id == id).OrderBy(v => v.Id, StringComparer.Ordinal).FirstOrDefault()
               ?? throw new ArgumentException(id == null ? "there is no drum: home2.launch" : $"'{id}' holds no drum");
    }

    private static JsonDocument Parse(string parameters) => JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);

    private static string? Text(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? Number(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static bool? Flag(JsonElement p, string name)
        => p.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}
