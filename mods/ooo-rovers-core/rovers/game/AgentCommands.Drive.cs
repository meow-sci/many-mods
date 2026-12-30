using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Driving a rover from a test run, without keys (docs/game-tests.md, "Rover commands").</summary>
internal static partial class AgentCommands
{
    private static JsonObject? _lastTrace;

    [AgentCommand("rover.controlFrom",
        Summary = "Queue KSA's Control From Here event on the controlled craft. Omit template to reset.",
        Params = ["template:string - full part template id"])]
    internal static string ControlFrom(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle vehicle = Program.ControlledVehicle ?? throw new ArgumentException("No controlled vehicle.");
        Part? target = null;
        if (p.RootElement.TryGetProperty("template", out var template))
        {
            string? id = template.GetString();
            foreach (var part in vehicle.Parts.Parts)
                if (part.Template.Id == id && part.SubtreeModules.Get<Control>().Length > 0)
                {
                    target = part;
                    break;
                }
            if (target == null) throw new ArgumentException("No matching control part.");
        }
        InputEvents.ChangeControlPartBuffer.Add(new InputEvents.ChangeControlPartData
        {
            Vehicle = vehicle, ControlPart = target
        });
        return new JsonObject { ["requested"] = target?.Template.Id }.ToJsonString();
    }

    [AgentCommand("rover.drive",
        Summary = "Drives a rover with a fixed command for some seconds of game time, then it parks (brakes on). Takes it off rails "
            + "first. Returns at once with the rover's state.",
        Params = ["id:string - vehicle id (default: the controlled one)", "throttle:number - -1 to 1", "steer:number - -1 (left) to 1",
            "brake:number - 0 to 1", "spin:number - turn on the spot, -1 to 1", "crab:number - -1 to 1", "power:number - share of motor power, 0 to 1 (default 1)",
            "aids:int - aid flags (defaults to rover settings)", "tractionLevel:int - 0 to 3", "steeringLevel:int - 0 to 3", "seconds:number! - how long, game time", "targetSpeed:number - set speed in m/s instead of throttle"])]
    internal static string Drive(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        RoverInstance rover = RoverOf(vehicle);
        double seconds = Number(p, "seconds", double.NaN);
        if (!(seconds > 0)) throw new ArgumentException("seconds must be given and above 0");
        rover.Submit(CommandFrom(p.RootElement, rover.Assists), Universe.GetElapsedSeconds() + seconds);
        WakeUp(vehicle);
        return RoverState(rover, false).ToJsonString();
    }

    [AgentCommand("rover.course",
        Summary = "Drives a rover through legs (a command each, held for seconds or until metres are driven) or a named course, and waits "
            + "until it is done; the trace is then read with rover.trace. Courses: stand (brakes, 20 s), roll (full throttle 50 m, then "
            + "brakes 6 s), creep (throttle 0.3 for 20 m, then brakes 4 s).",
        Params = ["id:string - vehicle id (default: the controlled one)", "name:string - a named course instead of legs",
            "legs:array - [{throttle, targetSpeed, steer, brake, spin, crab, power, aids, tractionLevel, steeringLevel, seconds, metres}]", "sample:number - seconds between trace points (default 0.25)",
            "maxSeconds:number - game seconds after which the drive stops (default 300)"])]
    internal static IEnumerator<object?> Course(string parameters)
    {
        _lastTrace = null;
        JsonDocument p = Parse(parameters);
        Vehicle vehicle;
        RoverInstance rover;
        List<DriveLeg> legs;
        double sample, maxSeconds;
        try
        {
            vehicle = FindVehicle(p);
            rover = RoverOf(vehicle);
            legs = LegsFrom(p);
            sample = Math.Clamp(Number(p, "sample", 0.25), 0.02, 10);
            maxSeconds = Math.Clamp(Number(p, "maxSeconds", 300), 1, 7200);
        }
        finally
        {
            p.Dispose();
        }
        var run = new CourseRun(vehicle, rover, new DriveScript(legs), sample);
        WakeUp(vehicle);
        double start = Universe.GetElapsedSeconds();
        while (!run.Step() && Universe.GetElapsedSeconds() - start < maxSeconds)
        {
            yield return null;
            if (vehicle.IsDisposed) break;
        }
        rover.EndScript();
        _lastTrace = run.Result(Universe.GetElapsedSeconds() - start >= maxSeconds);
    }

    [AgentCommand("rover.fleet",
        Summary = "Runs simultaneous rover courses. Stops the group on a pause, part loss or solver fault. Read rover.trace afterwards.",
        Params = ["drivers:array! - distinct {id,legs} or {id,name} as in rover.course", "sample:number - game seconds between trace points",
            "maxSeconds:number - game time limit for the group", "progress:bool - write the last known positions and solver counters to stdout"])]
    internal static IEnumerator<object?> Fleet(string parameters)
    {
        using var p = Parse(parameters);
        double sample = Math.Clamp(Number(p, "sample", 0.25), 0.02, 10);
        double maxSeconds = Math.Clamp(Number(p, "maxSeconds", 300), 1, 7200);
        bool progress = Flag(p, "progress");
        var drivers = new List<CourseRun>();
        foreach (JsonElement entry in p.RootElement.GetProperty("drivers").EnumerateArray())
        {
            using var course = Parse(entry.GetRawText());
            Vehicle vehicle = FindVehicle(course);
            if (drivers.Any(x => x.Driver.Vehicle == vehicle)) throw new ArgumentException($"duplicate driver {vehicle.Id}");
            drivers.Add(new CourseRun(vehicle, RoverOf(vehicle), new DriveScript(LegsFrom(course)), sample));
        }
        if (drivers.Count == 0) throw new ArgumentException("give at least one driver");
        _lastTrace = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double start = Universe.GetElapsedSeconds(), previous = 0, together = 0, shared = 0, nextLog = 0;
        double lastFrame = 0, lastAdvance = 0;
        var frames = new List<double>();
        long calls = SimulateHook.Calls, bytes = SimulateHook.AllocatedBytes;
        double micros = SimulateHook.TotalMicros;
        int faults = SimulateHook.Faults, rejected = ContactImpulseGuard.Rejected;
        string? failure = null;
        try
        {
            foreach (var run in drivers) WakeUp(run.Driver.Vehicle);
            while (true)
            {
                double now = Universe.GetElapsedSeconds() - start;
                double wall = clock.Elapsed.TotalSeconds;
                if (lastFrame > 0) frames.Add(1000 * (wall - lastFrame));
                lastFrame = wall;
                if (now > previous) lastAdvance = wall;
                if (Universe.SimulationSpeed == 0 || wall - lastAdvance > 5) failure = "simulation paused or stalled";
                else if (SimulateHook.Faults != faults) failure = "physics hook fault";
                else if (now >= maxSeconds) failure = "time limit";
                var bubble = drivers[0].Driver.UpdateState?.Bubble;
                bool allMoving = true, sameBubble = bubble != null, done = true;
                foreach (var run in drivers)
                {
                    var rover = run.Driver;
                    failure ??= run.Failure;
                    if (failure != null) break;
                    sameBubble &= ReferenceEquals(bubble, rover.UpdateState?.Bubble);
                    allMoving &= !run.Done && !rover.Vehicle.Situation.IsOnRails()
                        && rover.Latest is { Solved: true } snap && Math.Abs(snap.ForwardSpeed) >= 0.2;
                    done &= run.Done || run.Step();
                }
                if (allMoving && failure == null) together += now - previous;
                if (drivers.Count > 1 && sameBubble && failure == null) shared += now - previous;
                previous = now;
                if (progress && (now >= nextLog || failure != null))
                {
                    nextLog = now + 2;
                    foreach (var run in drivers) run.LogProgress(now, failure);
                }
                if (failure != null || done) break;
                yield return null;
            }
        }
        finally
        {
            foreach (var run in drivers) run.Driver.EndScript();
        }
        clock.Stop();
        frames.Sort();
        long hookCalls = SimulateHook.Calls - calls;
        var courses = new JsonArray();
        foreach (var run in drivers) courses.Add(run.Result(failure == "time limit"));
        _lastTrace = new JsonObject
        {
            ["done"] = failure == null, ["failure"] = failure,
            ["seconds"] = Round(previous, 3), ["wallSeconds"] = Round(clock.Elapsed.TotalSeconds, 3),
            ["movingTogetherSeconds"] = Round(together, 3), ["sameBubbleSeconds"] = Round(shared, 3),
            ["frames"] = frames.Count, ["frameMsMedian"] = Percentile(frames, 0.5), ["frameMsP95"] = Percentile(frames, 0.95),
            ["hookCalls"] = hookCalls, ["hookAllocatedBytes"] = SimulateHook.AllocatedBytes - bytes,
            ["cachedImpulseRejections"] = ContactImpulseGuard.Rejected - rejected,
            ["hookMicrosMean"] = hookCalls > 0 ? Round((SimulateHook.TotalMicros - micros) / hookCalls, 2) : null,
            ["drivers"] = courses,
        };
    }

    private static double? Percentile(List<double> sorted, double fraction) =>
        sorted.Count == 0 ? null : Round(sorted[(int)Math.Ceiling(fraction * sorted.Count) - 1], 2);

    [AgentCommand("rover.trace", Summary = "The trace and summary of the last rover.course or rover.fleet (null before one has ended).")]
    internal static string Trace() => _lastTrace?.ToJsonString() ?? "null";

    [AgentCommand("rover.dropWheel",
        Summary = "Breaks one wheel part off a rover the way the game breaks parts (a test of a rover losing a wheel while it drives); "
            + "with part motor or suspension, that wheel's motor or the first joint part it hangs on (what hangs below goes with it).",
        Params = ["id:string - vehicle id (default: the controlled one)", "wheel:number - index into the rover's wheel list (default 0)",
            "part:string - wheel (default), motor or suspension",
            "partId:string - instead: the first part of the vehicle with this template id (a craft breaking up, the rover set free)"])]
    internal static string DropWheel(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        if (p.RootElement.TryGetProperty("partId", out JsonElement pid) && pid.GetString() is { } templateId)
        {
            foreach (Part any in vehicle.Parts.Parts)
                if (any.Template.Id == templateId)
                {
                    new PartFailureEvent { FailedParts = [any], DestroyWholeVehicle = false }.Apply(vehicle);
                    return new JsonObject { ["vehicle"] = vehicle.Id, ["dropped"] = templateId, ["partsLeft"] = vehicle.IsDisposed ? 0 : vehicle.Parts.Parts.Length }
                        .ToJsonString();
                }
            throw new ArgumentException($"{vehicle.Id} has no part {templateId}");
        }
        RoverInstance rover = RoverOf(vehicle);
        int index = (int)Number(p, "wheel", 0);
        if ((uint)index >= (uint)rover.Layout.Wheels.Length) throw new ArgumentException($"wheel must be 0 to {rover.Layout.Wheels.Length - 1}");
        ReadOnlySpan<Part> parts = vehicle.Parts.Parts;
        int partIndex = rover.Layout.Wheels[index].Part;
        string kind = p.RootElement.TryGetProperty("part", out JsonElement k) ? k.GetString() ?? "wheel" : "wheel";
        if (kind != "wheel")
        {
            RigLayout rl = rover.RigLayout ?? throw new InvalidOperationException("the rover has no rig yet");
            int w = Array.IndexOf(rl.WheelParts, partIndex);
            if (w < 0) throw new InvalidOperationException("that wheel is not in the rig");
            partIndex = kind switch
            {
                "motor" => rl.MotorParts[w] >= 0 ? rl.MotorParts[w] : throw new InvalidOperationException("that wheel has no motor"),
                "suspension" => rl.JointParts.Length > 0 && rover.Rig is { } rig && rig.Wheels[w].Joint >= 0 ? rl.JointParts[rig.Wheels[w].Joint]
                    : throw new InvalidOperationException("that wheel hangs on no joint"),
                _ => throw new ArgumentException("part must be wheel, motor or suspension"),
            };
        }
        if ((uint)partIndex >= (uint)parts.Length) throw new InvalidOperationException("the rover's parts changed; try again next frame");
        Part part = parts[partIndex];
        string template = part.Template.Id;
        new PartFailureEvent { FailedParts = [part], DestroyWholeVehicle = false }.Apply(vehicle);
        return new JsonObject { ["vehicle"] = vehicle.Id, ["dropped"] = template, ["partsLeft"] = vehicle.IsDisposed ? 0 : vehicle.Parts.Parts.Length }
            .ToJsonString();
    }

    [AgentCommand("rover.findRidge",
        Summary = "Looks for a ridge crest near a point (terrain only): along 16 headings from a grid of start points, the ground rising at "
            + "least minRise m over the last 20 m before a crest and falling at least minDrop m over the 20 m after it. Returns the "
            + "best: a run-up start runUp m before the crest, the heading to drive, and the rise and drop (a jump test).",
        Params = ["body:string - celestial id", "latitude:number - degrees", "longitude:number - degrees",
            "radius:number - metres around the point to search (default 1500)", "runUp:number - metres of run-up (default 60)",
            "minRise:number - default 1", "minDrop:number - default 1.5", "step:number - grid spacing of crest candidates, m (default 50)"])]
    internal static string FindRidge(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        string bodyId = p.RootElement.GetProperty("body").GetString()!;
        Celestial body = FindBody(bodyId)
            ?? throw new ArgumentException($"no body {bodyId}");
        double3 centre = body.GetDirCcfFromLatLon(Number(p, "latitude", 0), Number(p, "longitude", 0));
        double radius = Number(p, "radius", 1500), runUp = Number(p, "runUp", 60), minRise = Number(p, "minRise", 1), minDrop = Number(p, "minDrop", 1.5);
        double3 east = double3.Cross(new double3(0, 0, 1), centre).Normalized();
        double3 north = double3.Cross(centre, east);
        double R = body.MeanRadius;
        double H(double3 at) => body.GetTerrainHeightFromDirCcf(at.Normalized());
        double best = double.NegativeInfinity;
        double3 bestStart = default;
        double bestHeading = 0, bestRise = 0, bestDrop = 0, bestDist = 0;
        double gridStep = Math.Max(Number(p, "step", 50), 5);
        for (double x = -radius; x <= radius; x += gridStep)
            for (double y = -radius; y <= radius; y += gridStep)
                for (int k = 0; k < 16; k++)
                {
                    double a = k * Math.PI / 8;
                    double3 fwd = north * Math.Cos(a) + east * Math.Sin(a);
                    double3 crest = centre * R + east * x + north * y;
                    double h0 = H(crest - fwd * 20), h1 = H(crest), h2 = H(crest + fwd * 20);
                    double rise = h1 - h0, drop = h1 - h2;
                    if (rise < minRise || drop < minDrop) continue;
                    // The run-up must not climb more than the rise itself (a ramp, not a wall), and be fairly even.
                    double hs = H(crest - fwd * runUp);
                    if (h1 - hs > 2 * rise + 2 || hs - h0 > 2) continue;
                    double score = drop + rise;
                    if (score <= best) continue;
                    best = score;
                    bestStart = crest - fwd * runUp;
                    bestHeading = a * 180 / Math.PI;
                    bestRise = rise;
                    bestDrop = drop;
                    bestDist = Math.Sqrt(x * x + y * y);
                }
        if (!double.IsFinite(best)) throw new InvalidOperationException("no ridge found; try a larger radius or smaller minRise/minDrop");
        return new JsonObject
        {
            ["body"] = body.Id,
            ["latitude"] = Math.Round(Math.Asin(bestStart.Z / bestStart.Length()) * 180 / Math.PI, 8),
            ["longitude"] = Math.Round(Math.Atan2(bestStart.Y, bestStart.X) * 180 / Math.PI, 8),
            ["heading"] = Math.Round(bestHeading, 2),
            ["rise"] = Math.Round(bestRise, 2),
            ["drop"] = Math.Round(bestDrop, 2),
            ["fromPoint"] = Math.Round(bestDist, 1),
        }.ToJsonString();
    }

    private sealed record RoverFootprint(double3 Datum, Dictionary<uint, double3> Hubs);
    private static readonly Dictionary<string, (string Body, double3 Ccf, RoverFootprint? Footprint)> Marks = [];

    [AgentCommand("rover.mark",
        Summary = "Remembers where a vehicle is on its body under a name, or (with compare) gives how far it is from such a mark, m: "
            + "a rover standing where it stood after a game is saved and loaded. Optionally measures its fixed assembly origin and wheel hubs.",
        Params = ["id:string - vehicle id (default: the controlled one)", "name:string - the mark to set", "compare:string - the mark to measure from",
            "footprint:bool - include the rover's assembly origin and posed wheel hubs in the mark and comparison"])]
    internal static string Mark(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        if (vehicle.Parent is not Celestial body) throw new InvalidOperationException($"{vehicle.Id} is not near a body");
        ref readonly StateVectors state = ref vehicle.Orbit.StateVectors;
        doubleQuat cci2Ccf = body.GetCci2Ccf(state.StateTime);
        double3 here = state.PositionCci.Transform(cci2Ccf);
        RoverFootprint? footprint = Flag(p, "footprint") ? Footprint(vehicle, here, cci2Ccf) : null;
        if (p.RootElement.TryGetProperty("compare", out JsonElement c) && c.GetString() is { } from)
        {
            if (!Marks.TryGetValue(from, out var mark) || mark.Body != body.Id) throw new InvalidOperationException($"no mark {from} on {body.Id}");
            double d = (here - mark.Ccf).Length();
            var result = new JsonObject { ["vehicle"] = vehicle.Id, ["mark"] = from, ["distance"] = Math.Round(d, 4) };
            if (footprint != null)
                result["footprint"] = CompareFootprints(mark.Footprint ?? throw new InvalidOperationException($"mark {from} has no footprint"), footprint);
            return result.ToJsonString();
        }
        string name = p.RootElement.TryGetProperty("name", out JsonElement n) ? n.GetString() ?? vehicle.Id : vehicle.Id;
        Marks[name] = (body.Id, here, footprint);
        return new JsonObject { ["vehicle"] = vehicle.Id, ["mark"] = name }.ToJsonString();
    }

    private static RoverFootprint Footprint(Vehicle vehicle, double3 centreCcf, doubleQuat cci2Ccf)
    {
        RoverInstance rover = RoverOf(vehicle);
        if (rover.Rig is not { } rig || rover.RigLayout is not { } layout)
            throw new InvalidOperationException($"{vehicle.Id} has no solved wheel pose");

        doubleQuat asmb2Cci = vehicle.GetAsmb2Cci();
        double3 InCcf(double3 point) => centreCcf + (point - vehicle.CenterOfMassAsmb).Transform(asmb2Cci).Transform(cci2Ccf);
        var pose = new RigPose(rig);
        if (rover.Latest is { } snap) pose.Update(snap.Q, snap.Steer);
        // A crew change can rebuild the rig on rails, where the old joint pose is handed over but no new step is published.
        else if (vehicle.Situation.IsOnRails() && rover.SavedJoints() is { } parked)
            pose.Update(parked.AsSpan(0, rig.CoordCount), parked.AsSpan(rig.CoordCount));
        else throw new InvalidOperationException($"{vehicle.Id} has no solved wheel pose");
        var hubs = new Dictionary<uint, double3>();
        for (int i = 0; i < rig.WheelCount; i++)
        {
            Vector3 hub = rover.RigCentreOfMass + Vector3.Transform(pose.Hub(i), layout.Frame);
            hubs.Add(rover.Layout.Ids[layout.WheelParts[i]], InCcf(new double3(hub.X, hub.Y, hub.Z)));
        }
        return new RoverFootprint(InCcf(double3.Zero), hubs);
    }

    private static JsonObject CompareFootprints(RoverFootprint before, RoverFootprint after)
    {
        if (before.Hubs.Count != after.Hubs.Count) throw new InvalidOperationException("the marked wheel set changed");
        double3 up = before.Datum.Normalized();
        double Drift(double3 delta) => (delta - up * double3.Dot(delta, up)).Length();
        double maxTravel = 0, maxDrift = 0;
        var wheels = new JsonArray();
        foreach ((uint id, double3 from) in before.Hubs)
        {
            if (!after.Hubs.TryGetValue(id, out double3 to)) throw new InvalidOperationException("the marked wheel set changed");
            double3 delta = to - from;
            double travel = delta.Length(), drift = Drift(delta);
            maxTravel = Math.Max(maxTravel, travel);
            maxDrift = Math.Max(maxDrift, drift);
            wheels.Add(new JsonObject { ["part"] = id, ["travel"] = Math.Round(travel, 4), ["drift"] = Math.Round(drift, 4) });
        }
        double3 datumDelta = after.Datum - before.Datum;
        return new JsonObject
        {
            ["datumTravel"] = Math.Round(datumDelta.Length(), 4), ["datumDrift"] = Math.Round(Drift(datumDelta), 4),
            ["maxHubTravel"] = Math.Round(maxTravel, 4), ["maxHubDrift"] = Math.Round(maxDrift, 4), ["wheels"] = wheels,
        };
    }

    [AgentCommand("rover.place",
        Summary = "Sets a rover down on its wheels: rover up along the local vertical, heading as given, its lowest wheel a little above "
            + "the highest ground (or pad) under any wheel, moving with the ground. The game's own placement stands every craft on "
            + "its nose, which for a rover is on its side.",
        Params = ["id:string - vehicle id (default: the controlled one)", "body:string - celestial id (default: the vehicle's parent)",
            "latitude:number - degrees (default: where the rover is)", "longitude:number - degrees", "heading:number - degrees from North toward East (default 0)",
            "clearance:number - metres between the lowest wheel and the ground (default 0.05)",
            "speed:number - m/s along its heading on top of the ground's own motion (default 0): a hit faster than its motors drive",
            "onWheel:bool - move the rover sideways so its right-hand wheels run over the given spot's line",
            "besideBoulder:number - instead of latitude and longitude: this many metres East of the nearest boulder of minSize to maxSize (default 0.3 to 0.6), as rover.findBoulder picks"])]
    internal static IEnumerator<object?> Place(string parameters)
    {
        using (JsonDocument p = Parse(parameters))
        {
            Vehicle vehicle = FindVehicle(p);
            RoverInstance rover = RoverOf(vehicle);
            RoverRig rig = rover.Rig ?? throw new InvalidOperationException("the rover has no rig yet: " + (rover.RigFault ?? "wait a frame"));
            Quaternion frame = rover.RigLayout?.Frame ?? Quaternion.Identity;
            string? bodyId = p.RootElement.TryGetProperty("body", out JsonElement b) ? b.GetString() : null;
            Celestial body = (bodyId == null ? vehicle.Parent as Celestial
                : FindBody(bodyId))
                ?? throw new ArgumentException($"no body {bodyId}");
            double latitude = Number(p, "latitude", double.NaN), longitude = Number(p, "longitude", double.NaN);
            if (Number(p, "besideBoulder", double.NaN) is var gap && double.IsFinite(gap))
            {
                // For shot lists, which cannot carry a result into the next call: rover.findBoulder's pick, here.
                var ask = new JsonObject { ["id"] = vehicle.Id, ["minSize"] = Number(p, "minSize", 0.3), ["maxSize"] = Number(p, "maxSize", 0.6), ["gap"] = gap };
                JsonNode pick = JsonNode.Parse(FindBoulder(ask.ToJsonString()))?["pick"] ?? throw new InvalidOperationException("no boulder of that size near");
                latitude = pick["spotLatitude"]!.GetValue<double>();
                longitude = pick["spotLongitude"]!.GetValue<double>();
            }
            if (Flag(p, "onWheel") && double.IsFinite(latitude))
            {
                // Sideways so the right-hand wheels' track runs over the spot's line, not the middle of the rover:
                // a rock between the tracks passes under the body.
                double lat = latitude * Math.PI / 180, lon = longitude * Math.PI / 180, turn = Number(p, "heading", 0) * Math.PI / 180;
                double3 upHere = new(Math.Cos(lat) * Math.Cos(lon), Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat));
                double3 eastHere = double3.Cross(new double3(0, 0, 1), upHere).Normalized();
                double3 northHere = double3.Cross(upHere, eastHere);
                double3 ahead = northHere * Math.Cos(turn) + eastHere * Math.Sin(turn);
                double3 rightHere = double3.Cross(ahead, upHere);
                float track = 0;
                foreach (WheelMount w in rig.Wheels) track = MathF.Max(track, w.Hub.Y);
                double3 centre = upHere * body.MeanRadius - rightHere * track;
                latitude = Math.Asin(centre.Z / centre.Length()) * 180 / Math.PI;
                longitude = Math.Atan2(centre.Y, centre.X) * 180 / Math.PI;
            }
            if (double.IsFinite(latitude) != double.IsFinite(longitude)) throw new ArgumentException("give latitude and longitude together");
            double3 up = double.IsFinite(latitude) ? body.GetDirCcfFromLatLon(latitude, longitude)
                : vehicle.Parent == body ? vehicle.Orbit.StateVectors.PositionCci.Transform(body.GetCci2Ccf()).Normalized()
                : throw new ArgumentException("latitude and longitude are needed on another body");
            double heading = Number(p, "heading", 0) * Math.PI / 180;
            double clearance = Math.Clamp(Number(p, "clearance", 0.05), 0, 5);
            double speed = Math.Clamp(Number(p, "speed", 0), -100, 100);
            double3 north = RoverPlacement.North(up);
            double3 forward = north * Math.Cos(heading) + double3.Cross(north, up) * Math.Sin(heading);
            InputEvents.TeleportInputBuffer.Add(RoverPlacement.OnWheels(vehicle, rig, frame, body, up, forward, clearance, speed));
        }
        // The game applies teleports at the start of the next frame.
        yield return null;
        yield return null;
    }

    private static Celestial? FindBody(string id)
    {
        if (Universe.CurrentSystem is { } system)
            foreach (Celestial c in system.All.OfType<Celestial>())
                if (c.Id == id) return c;
        return null;
    }

    private static RoverInstance RoverOf(Vehicle vehicle)
    {
        RoverRegistry registry = RoverSystem.Registry ?? throw new InvalidOperationException("rovers are not running");
        return registry.Find(vehicle) ?? throw new ArgumentException($"{vehicle.Id} has no rover wheels");
    }

    // A parked craft is on rails; driving takes it off, as the drive keys will (integration.md, "Parking").
    private static void WakeUp(Vehicle vehicle)
    {
        if (vehicle.Situation.IsOnRails() || RoverSystem.Registry?.Find(vehicle) is { HeldAloft: true }) vehicle.TakeOffRails();
    }

    private static DriveCommand CommandFrom(JsonElement e, AidSettings? current = null)
    {
        float Get(string name, float fallback, float min, float max) =>
            e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? Math.Clamp(v.GetSingle(), min, max) : fallback;
        var assists = current ?? AidSettings.FromFlags(DriveAids.All);
        if (e.TryGetProperty("aids", out _)) assists = AidSettings.FromFlags((DriveAids)(int)Get("aids", 7, 0, 7));
        return new DriveCommand(Get("throttle", 0, -1, 1), Get("brake", 0, 0, 1), Get("steer", 0, -1, 1), Get("crab", 0, -1, 1),
            Get("spin", 0, -1, 1), 0, 0, Get("power", 1, 0, 1),
            new AidSettings((int)Get("tractionLevel", assists.Traction, 0, 3),
                (int)Get("steeringLevel", assists.Steering, 0, 3), assists.Hold), Get("targetSpeed", float.NaN, -float.MaxValue, float.MaxValue));
    }

    private static List<DriveLeg> LegsFrom(JsonDocument p)
    {
        var legs = new List<DriveLeg>();
        string? name = p.RootElement.TryGetProperty("name", out JsonElement n) ? n.GetString() : null;
        if (!string.IsNullOrEmpty(name))
        {
            DriveCommand Throttle(float t) => new(t, 0, 0, 0, 0, 0, 0, 1, DriveAids.All);
            switch (name)
            {
                case "stand":
                    legs.Add(new DriveLeg(RoverInstance.Parked, 20, 0));
                    break;
                case "roll":
                    legs.Add(new DriveLeg(Throttle(1), 120, 50));
                    legs.Add(new DriveLeg(RoverInstance.Parked, 6, 0));
                    break;
                case "creep":
                    legs.Add(new DriveLeg(Throttle(0.3f), 120, 20));
                    legs.Add(new DriveLeg(RoverInstance.Parked, 4, 0));
                    break;
                default:
                    throw new ArgumentException($"no course {name}; give legs instead");
            }
            return legs;
        }
        if (!p.RootElement.TryGetProperty("legs", out JsonElement list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() == 0)
            throw new ArgumentException("give name or legs");
        foreach (JsonElement leg in list.EnumerateArray())
        {
            double seconds = leg.TryGetProperty("seconds", out JsonElement s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : 0;
            double metres = leg.TryGetProperty("metres", out JsonElement m) && m.ValueKind == JsonValueKind.Number ? m.GetDouble() : 0;
            if (!(seconds > 0) && !(metres > 0)) throw new ArgumentException("every leg needs seconds or metres");
            legs.Add(new DriveLeg(CommandFrom(leg), seconds, metres));
        }
        return legs;
    }

    /// <summary>One scripted drive, a frame at a time: commands from the script, a trace point every so often.</summary>
    private sealed class CourseRun(Vehicle vehicle, RoverInstance rover, DriveScript script, double sample)
    {
        private readonly JsonArray _trace = [];
        private readonly double _start = Universe.GetElapsedSeconds();
        private JsonObject? _startPose;
        private double3 _startCcf, _lastCcf;
        private bool _begun;
        private double _distance, _nextSample, _maxSpeed, _maxTilt, _maxStepMicros, _maxGroundMicros, _stepMicrosSum, _maxLoadSpread;
        private double _minSinkage = double.MaxValue, _maxSinkage, _minLoadSpread = double.MaxValue;
        private double _maxOrbitLag, _maxUp;
        private long _steps, _fallbacks0 = rover.Fallbacks, _solved0 = rover.Solved, _lastStep = -1;
        private int _mostSamples, _maxTouching;
        private readonly List<double> _sampleTimes = [];
        private readonly long _chassis0 = rover.ChassisContacts, _pushes0 = rover.Pushes, _failures0 = rover.SolverFailures, _throws0 = rover.SolverThrows;
        private readonly double _whole0 = rover.StepMicrosSum, _solve0 = rover.SolveMicrosSum;
        private readonly int _parts = vehicle.Parts.Parts.Length, _recoveries = rover.Recovery.Recovered, _rejections = rover.NativeHandoffRejections;
        private long _substeps;

        public RoverInstance Driver => rover;
        public bool Done => script.Done;
        private int Parts => vehicle.IsDisposed ? 0 : vehicle.Parts.Parts.Length;
        public string? Failure => Parts != _parts ? $"{vehicle.Id} parts changed" :
            rover.Recovery.AwaitingPlayer || rover.Recovery.Recovered != _recoveries ? $"{vehicle.Id} native recovery" :
            rover.SwitchedOff || rover.Fallbacks != _fallbacks0 ? $"{vehicle.Id} solver fallback" : null;

        public void LogProgress(double now, string? failure) =>
            Console.WriteLine($"ooo-rovers-core: fleet {vehicle.Id} t={now:F2} leg={script.Leg} metres={_distance:F2} ccf={_lastCcf} " +
                $"speed={rover.Latest?.ForwardSpeed:F2} tilt={_maxTilt:F2} parts={Parts}/{_parts} solved={rover.Solved - _solved0} " +
                $"fallbacks={rover.Fallbacks - _fallbacks0} contacts={rover.ChassisContacts - _chassis0} {failure}");

        /// <summary>True when the script is done.</summary>
        private int _rockSteps;
        private double _airFrom = double.NaN, _airLongest, _airStartSpeed, _airTakeOff;
        // Parking: the last time the rover moved at 0.02 m/s or more, and the first time after it that the game had it on rails.
        private double _movedAt = double.NaN, _railsAt = double.NaN;

        public bool Step()
        {
            double now = Universe.GetElapsedSeconds() - _start;
            if (vehicle.Parent is not Celestial body) return true;
            // A parked vehicle's orbit sample can stop advancing while the planet keeps rotating.
            ref readonly StateVectors state = ref vehicle.Orbit.StateVectors;
            double3 here = state.PositionCci.Transform(body.GetCci2Ccf(state.StateTime));
            if (!vehicle.Situation.IsOnRails())
                _maxOrbitLag = Math.Max(_maxOrbitLag, _start + now - state.StateTime.Seconds());
            if (!_begun)
            {
                _startCcf = _lastCcf = here;
                double3 lla = ((IParentBody)body).GetLlaFromCcf(here);
                _startPose = new JsonObject
                {
                    ["latitude"] = Math.Round(lla.X, 8), ["longitude"] = Math.Round(lla.Y, 8),
                    ["altitude"] = Math.Round(lla.Z, 3), ["speed"] = Math.Round(vehicle.GetSurfaceSpeed(), 3),
                };
                _begun = true;
            }
            // Distance over the ground: the move less its part along the local up.
            double3 move = here - _lastCcf;
            double3 up = here.Normalized();
            _distance += (move - up * double3.Dot(move, up)).Length();
            _maxUp = Math.Max(_maxUp, double3.Dot(here - _startCcf, _startCcf.Normalized()));
            _lastCcf = here;

            DriveCommand? command = script.Advance(now, _distance);
            rover.Submit(command ?? RoverInstance.Parked);

            RoverSnapshot? snap = rover.Latest;
            if (snap != null && snap.Step != _lastStep)
            {
                _lastStep = snap.Step;
                _steps++;
                double stepMicros = snap.SenseMicros + snap.SolveMicros;
                _sampleTimes.Add(stepMicros);
                _substeps += snap.Substeps;
                _stepMicrosSum += stepMicros;
                _maxStepMicros = Math.Max(_maxStepMicros, stepMicros);
                _maxSpeed = Math.Max(_maxSpeed, Math.Abs(snap.ForwardSpeed));
                _maxTouching = Math.Max(_maxTouching, snap.WheelsTouching);
                // The longest flight: game seconds from the first step with no wheel touching to the next with one.
                if (snap.WheelsTouching == 0) { if (double.IsNaN(_airFrom) && _maxTouching > 0) { _airFrom = now; _airStartSpeed = snap.Velocity.Length(); } }
                else if (!double.IsNaN(_airFrom))
                {
                    if (now - _airFrom > _airLongest) { _airLongest = now - _airFrom; _airTakeOff = _airStartSpeed; }
                    _airFrom = double.NaN;
                }
                // A wheel on a boulder: the proof a rover climbs a real rock (boulder scenario).
                foreach (WheelReport w in snap.Wheels)
                    if (w.TouchingRock)
                    {
                        _rockSteps++;
                        break;
                    }
            }
            bool onRails = vehicle.Situation.IsOnRails();
            if (!onRails && snap != null && snap.Velocity.Length() >= 0.02f) { _movedAt = now; _railsAt = double.NaN; }
            else if (onRails && double.IsNaN(_railsAt) && !double.IsNaN(_movedAt)) _railsAt = now;
            _maxGroundMicros = Math.Max(_maxGroundMicros, rover.GroundMicros);
            _mostSamples = Math.Max(_mostSamples, rover.LastStepSamples);
            double tilt = Tilt(state.PositionCci);
            _maxTilt = Math.Max(_maxTilt, tilt);
            if (now >= _nextSample || command == null)
            {
                _nextSample = now + sample;
                Point(now, here, body, snap, tilt);
            }
            return command == null;
        }

        private void Point(double now, double3 here, Celestial body, RoverSnapshot? snap, double tilt)
        {
            Offsets(body, here, out double east, out double north, out double upMetres);
            var point = new JsonObject
            {
                ["t"] = Math.Round(now, 3), ["leg"] = script.Leg, ["distance"] = Math.Round(_distance, 3),
                ["east"] = Math.Round(east, 3), ["north"] = Math.Round(north, 3), ["up"] = Math.Round(upMetres, 3),
                ["tilt"] = Math.Round(tilt, 2), ["situation"] = vehicle.Situation.ToString(),
            };
            if (snap != null)
            {
                point["speed"] = Math.Round(snap.ForwardSpeed, 3);
                point["substeps"] = snap.Substeps;
                point["bubbleVehicles"] = rover.UpdateState?.Bubble?.NumVehicles;
                point["chassisContacts"] = rover.ChassisContacts - _chassis0;
                point["pushes"] = rover.Pushes - _pushes0;
                point["touching"] = snap.WheelsTouching;
                point["solved"] = snap.Solved;
                if (snap.Fallback != default) point["fallback"] = snap.Fallback.ToString();
                point["turnRate"] = Math.Round(snap.AngularSpeed, 3);
                int onRock = 0;
                foreach (var w in snap.Wheels) if (w.TouchingRock) onRock++;
                point["wheelsOnRock"] = onRock;
                point["stepMicros"] = Math.Round(snap.SenseMicros + snap.SolveMicros, 1);
                Loads(snap, out double spread, out double sinkMin, out double sinkMax, out double slip, out JsonArray loads);
                point["loads"] = loads;
                point["loadSpread"] = Round(spread, 3);
                point["sinkage"] = new JsonArray(Round(sinkMin, 4), Round(sinkMax, 4));
                point["slipMax"] = Round(slip, 3);
                if (snap.WheelsTouching == snap.Wheels.Length && double.IsFinite(spread))
                {
                    _maxLoadSpread = Math.Max(_maxLoadSpread, spread);
                    _minLoadSpread = Math.Min(_minLoadSpread, spread);
                    _minSinkage = Math.Min(_minSinkage, sinkMin);
                    _maxSinkage = Math.Max(_maxSinkage, sinkMax);
                }
            }
            _trace.Add(point);
        }

        public JsonObject Result(bool timedOut)
        {
            double3 end = _lastCcf;
            double drift = 0;
            if (!vehicle.IsDisposed && vehicle.Parent is Celestial body && _begun)
            {
                Offsets(body, end, out double e, out double n, out _);
                drift = Math.Sqrt(e * e + n * n);
            }
            RoverSnapshot? snap = rover.Latest;
            JsonArray? lastLoads = null;
            double lastSpread = double.NaN;
            if (snap != null) Loads(snap, out lastSpread, out _, out _, out _, out lastLoads);
            _sampleTimes.Sort();
            long attempts = rover.Solved - _solved0 + rover.Fallbacks - _fallbacks0;
            return new JsonObject
            {
                ["vehicle"] = vehicle.Id,
                ["start"] = _startPose,
                ["done"] = script.Done,
                ["timedOut"] = timedOut,
                ["seconds"] = Math.Round(Universe.GetElapsedSeconds() - _start, 3),
                ["distance"] = Math.Round(_distance, 3),
                ["offset"] = Math.Round(drift, 4),
                ["maxSpeed"] = Math.Round(_maxSpeed, 3),
                ["maxTilt"] = Math.Round(_maxTilt, 2),
                ["maxUp"] = Math.Round(_maxUp, 3),
                ["maxOrbitLag"] = Math.Round(_maxOrbitLag, 3),
                ["steps"] = _steps,
                ["solved"] = rover.Solved - _solved0,
                ["fallbacks"] = rover.Fallbacks - _fallbacks0,
                ["solverFailures"] = rover.SolverFailures - _failures0,
                ["solverThrows"] = rover.SolverThrows - _throws0,
                ["nativeRecoveries"] = rover.Recovery.Recovered - _recoveries,
                ["nativeHandoffRejections"] = rover.NativeHandoffRejections - _rejections,
                ["partsBefore"] = _parts, ["partsAfter"] = Parts,
                ["chassisContacts"] = rover.ChassisContacts - _chassis0,
                ["pushes"] = rover.Pushes - _pushes0,
                ["allStepMicrosMean"] = attempts > 0 ? Round((rover.StepMicrosSum - _whole0) / attempts, 2) : null,
                ["allSolveMicrosMean"] = attempts > 0 ? Round((rover.SolveMicrosSum - _solve0) / attempts, 2) : null,
                ["sampledStepMicrosP95"] = Percentile(_sampleTimes, 0.95),
                ["sampledSubstepsMean"] = _steps > 0 ? Round((double)_substeps / _steps, 2) : null,
                ["maxWheelsTouching"] = _maxTouching,
                ["wheelOnRockSteps"] = _rockSteps,
                ["takeOffSpeed"] = Math.Round(_airTakeOff, 2),
                ["standToRails"] = double.IsNaN(_railsAt) ? null : Math.Round(_railsAt - _movedAt, 3),
                ["longestAirSeconds"] = Math.Round(double.IsNaN(_airFrom) ? _airLongest : Math.Max(_airLongest, Universe.GetElapsedSeconds() - _start - _airFrom), 3),
                ["stepMicrosMean"] = _steps > 0 ? Math.Round(_stepMicrosSum / _steps, 2) : null,
                ["stepMicrosMax"] = Math.Round(_maxStepMicros, 1),
                ["groundMicrosMax"] = Math.Round(_maxGroundMicros, 1),
                ["samplesMostInAStep"] = _mostSamples,
                ["loadSpreadMax"] = _maxLoadSpread > 0 ? Math.Round(_maxLoadSpread, 3) : null,
                ["lastLoads"] = lastLoads,
                ["lastLoadSpread"] = Round(lastSpread, 3),
                ["sinkageMin"] = _minSinkage < double.MaxValue ? Math.Round(_minSinkage, 4) : null,
                ["sinkageMax"] = _minSinkage < double.MaxValue ? Math.Round(_maxSinkage, 4) : null,
                ["trace"] = _trace,
            };
        }

        // Metres East, North and Up of where the drive began.
        private void Offsets(Celestial body, double3 here, out double east, out double north, out double up)
        {
            double3 u = _startCcf.Normalized();
            double3 e = double3.Cross(new double3(0, 0, 1), u).Normalized();
            double3 n = double3.Cross(u, e);
            double3 d = here - _startCcf;
            east = double3.Dot(d, e);
            north = double3.Dot(d, n);
            up = double3.Dot(d, u);
        }

        // How far the rover's up leans from the local vertical, degrees.
        private double Tilt(double3 positionCci)
        {
            Quaternion frame = rover.RigLayout?.Frame ?? Quaternion.Identity;
            Vector3 upVehicle = Vector3.Transform(Vector3.UnitX, frame);
            double3 upCci = new double3(upVehicle.X, upVehicle.Y, upVehicle.Z).Transform(vehicle.GetBody2Cci());
            double cos = double3.Dot(upCci.Normalized(), positionCci.Normalized());
            return Math.Acos(Math.Clamp(cos, -1, 1)) * 180 / Math.PI;
        }
    }

    /// <summary>Loads per wheel, how far the furthest strays from their mean (share of the mean), sinkage range and the largest slip.</summary>
    private static void Loads(RoverSnapshot snap, out double spread, out double sinkMin, out double sinkMax, out double slipMax, out JsonArray loads)
    {
        loads = [];
        double sum = 0;
        sinkMin = double.MaxValue;
        sinkMax = 0;
        slipMax = 0;
        foreach (WheelReport w in snap.Wheels)
        {
            loads.Add(Math.Round(w.Load, 1));
            sum += w.Load;
            sinkMin = Math.Min(sinkMin, w.Sinkage);
            sinkMax = Math.Max(sinkMax, w.Sinkage);
            slipMax = Math.Max(slipMax, Math.Abs(w.Slip));
        }
        double mean = snap.Wheels.Length > 0 ? sum / snap.Wheels.Length : 0;
        spread = 0;
        foreach (WheelReport w in snap.Wheels) spread = Math.Max(spread, Math.Abs(w.Load - mean));
        spread = mean > 0 ? spread / mean : double.NaN;
        if (sinkMin == double.MaxValue) sinkMin = double.NaN;
    }
}
