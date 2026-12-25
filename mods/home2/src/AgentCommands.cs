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
internal static partial class AgentCommands
{
    private static readonly Dictionary<Vehicle, (double3 Axis, double Rpm)> DrumMarks = [];
    private static readonly Dictionary<string, Vec3> BodyMarks = [];

    [AgentCommand("home2.state", Summary = "The mod's state: startup error, how often each patch ran, faults, settings, warp, and per drum its spin, "
        + "nutation, inertia type, mass, situation, bubble and how many bodies are parked, resting and awake. axisMovedDeg and rpmChange are "
        + "against the last call with mark.",
        Params = ["mark:bool - remember each drum's axis and rpm now", "resetHits:bool - set the patch counters to 0"])]
    internal static string State(string parameters)
    {
        using var p = Parse(parameters);
        if (Flag(p.RootElement, "resetHits") == true)
            Hits.SimPoint = Hits.ParkTick = Hits.PairScan = Hits.DetectCollisions = Hits.Simulate = Hits.ConstrainedStep = Hits.UnconstrainedStep
                = Hits.KittenFacts = Hits.KittenStep = Hits.KittenServo = Hits.CabinPlaced = Hits.CabinPairs = Hits.CameraFrame = Hits.CameraGround = Hits.CameraHeld = Hits.SpotlightFrame = Hits.BeamPass = Hits.WokenInStep = Hits.DrumTurned = Hits.InertiaMended = Hits.MassWritten = Hits.DrumAxes = Hits.DrumHeld = Hits.AttitudeMended = Hits.Followed = Hits.Rewritten = 0;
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
                ["kittenFacts"] = Hits.KittenFacts,
                ["kittenStep"] = Hits.KittenStep,
                ["kittenServo"] = Hits.KittenServo,
                ["cameraFrame"] = Hits.CameraFrame,
                ["cameraGround"] = Hits.CameraGround,
                ["cameraHeld"] = Hits.CameraHeld,
                ["cabinPlaced"] = Hits.CabinPlaced, ["cabinPairs"] = Hits.CabinPairs,
                ["spotlightFrame"] = Hits.SpotlightFrame,
                ["beamPass"] = Hits.BeamPass,
                ["wokenInStep"] = Hits.WokenInStep,
                ["drumTurned"] = Hits.DrumTurned,
                ["inertiaMended"] = Hits.InertiaMended,
                ["massWritten"] = Hits.MassWritten,
                ["drumAxes"] = Hits.DrumAxes,
                ["drumHeld"] = Hits.DrumHeld,
                ["attitudeMended"] = Hits.AttitudeMended,
                ["bodiesFollowed"] = Hits.Followed,
                ["bodiesRewritten"] = Hits.Rewritten,
            },
            ["settings"] = Settings(),
            ["time"] = Universe.GetElapsedSeconds(),
            ["speed"] = Universe.GetSimulationSpeed(),
            ["drums"] = drums,
            ["spotlights"] = DescribeSpotlights(),
        }.ToJsonString();
    }

    [AgentCommand("home2.launch", Summary = "Puts a turning drum into a circular orbit without the editor, its axis along the orbit's normal, and takes control of it.",
        Params = ["body:string - default: the home body", "altitudeKm:number - default 800; raised to the lowest safe one", "rpm:number - default 2",
            "sleds:bool - with the four docking sleds of each end, as from the window; default false"])]
    internal static string Launch(string parameters)
    {
        using var p = Parse(parameters);
        DrumSpawner.Launched launched = DrumSpawner.Launch(Text(p.RootElement, "body"), Number(p.RootElement, "altitudeKm") ?? DrumSpawner.DefaultAltitudeKm,
            Number(p.RootElement, "rpm") ?? Mod.Dims?.NominalRpm ?? 0.0);
        if (Flag(p.RootElement, "sleds") == true) SledControl.Equip(launched.Drum);
        return new JsonObject
        {
            ["id"] = launched.Drum.Id,
            ["altitudeKm"] = launched.AltitudeM / 1000.0,
            ["safeAltitudeKm"] = launched.SafeAltitudeM / 1000.0,
            ["clamped"] = launched.Clamped,
        }.ToJsonString();
    }

    [AgentCommand("home2.places", Summary = "What home2-spawn.json offers: the things home2.spawn can make and the places it can put them.")]
    internal static string Places(string parameters)
    {
        SpawnList list = Mod.Spawns ?? throw new InvalidOperationException("the mod did not start");
        return new JsonObject
        {
            ["what"] = new JsonArray(list.Items.Select(i => (JsonNode)new JsonObject { ["id"] = i.Id, ["label"] = i.Label, ["kind"] = i.Kind.ToString() }).ToArray()),
            ["where"] = new JsonArray(list.Anchors.Select(a => (JsonNode)new JsonObject { ["id"] = a.Id, ["label"] = a.Label }).ToArray()),
        }.ToJsonString();
    }

    [AgentCommand("home2.spawn", Summary = "Puts a kitten or a craft into the drum or at its ends, upright towards the axis. home2.places lists what and where. "
        + "When the place is taken it goes to the nearest free one along the axis.",
        Params = ["what:string - default probe", "where:string - default floor-mid", "x:number - along the axis, m, instead of the place's",
            "radius:number - of its centre, m, instead of the place's", "angleDeg:number - instead of the place's; 0 is the middle of a floor facet",
            "headingDeg:number - turned about its up axis: a rover looks with the spin at 0 (default), at end B at 90, against the spin at 180",
            "motion:string - corotate or inertial, instead of the place's", "exact:bool - put it there even if something is in the way",
            "control:bool - take control of it", "end:string - A (default) or B: for what is docked at the hub, which has no place",
            "drum:string - vehicle id, default the first drum"])]
    internal static string Spawn(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        SpawnList list = Mod.Spawns ?? throw new InvalidOperationException("the mod did not start");
        Vehicle drum = FindDrum(Text(e, "drum"));
        if (list.Item(Text(e, "what") ?? "probe") is { DocksAtHub: true } docked)
            return Describe(FindSled(drum, Docking.DockAtHub(drum, End(e), docked).Part.InstanceId.ToString())).ToJsonString();
        SpawnAnchor place = list.Anchor(Text(e, "where") ?? "floor-mid");
        place = place with
        {
            X = Number(e, "x") ?? place.X,
            Radius = Number(e, "radius") ?? place.Radius,
            AngleDeg = Number(e, "angleDeg") ?? place.AngleDeg,
            HeadingDeg = Number(e, "headingDeg") ?? place.HeadingDeg,
            Corotate = Text(e, "motion") switch
            {
                null => place.Corotate,
                "corotate" => true,
                "inertial" => false,
                var other => throw new ArgumentException($"motion: '{other}' is not corotate or inertial"),
            },
        };
        Vehicle made = InsideSpawner.Spawn(drum, list.Item(Text(e, "what") ?? "probe"), place, keepClear: Flag(e, "exact") != true);
        if (Flag(e, "control") == true)
        {
            Program.ControlledVehicle = made;
            Program.MainViewport.BaseCamera.SetFollow(made, tidalLocking: false, changeControl: true, alert: false);
        }
        return new JsonObject { ["id"] = made.Id, ["drum"] = drum.Id, ["inside"] = Describe(Readout.Of(made, drum)) }.ToJsonString();
    }

    [AgentCommand("home2.spin", Summary = "Changes how fast the drum turns, at once or evenly over some simulated seconds. Never faster than keeps the orbits of "
        + "parked bodies out of the air at its height.",
        Params = ["rpm:number! - a negative one turns the other way", "ramp:number - simulated seconds, default 0", "drum:string - default the first drum"])]
    internal static string Spin(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle drum = FindDrum(Text(p.RootElement, "drum"));
        SpinChange change = SpinControl.SetNow(drum, Number(p.RootElement, "rpm") ?? throw new ArgumentException("rpm is required"), Number(p.RootElement, "ramp") ?? 0.0);
        return new JsonObject { ["drum"] = drum.Id, ["fromRpm"] = change.FromRpm, ["rpm"] = change.Rpm, ["safeRpm"] = change.SafeRpm, ["clamped"] = change.Clamped }.ToJsonString();
    }

    [AgentCommand("home2.attitude", Summary = "Where the drum's axis points and what turns it: the mode of its flight computer. With mode: sets that, as the window's buttons do. "
        + "It turns 0.1 degrees a second. The view is that of the last step: let one pass after a change.",
        Params = ["mode:string - free, normal, antinormal or hold (as it points now, in ECL)", "drum:string - default the first drum"])]
    internal static string Attitude(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle drum = FindDrum(Text(p.RootElement, "drum"));
        if (Text(p.RootElement, "mode") is { } mode) AttitudeControl.SetNow(drum, Enum.Parse<AttitudeWish>(mode, ignoreCase: true));
        AttitudeView view = AttitudeControl.View(drum);
        return new JsonObject
        {
            ["drum"] = drum.Id,
            ["mode"] = drum.FlightComputer.AttitudeMode.ToString(),
            ["target"] = drum.FlightComputer.AttitudeTrackTarget.ToString(),
            ["frame"] = drum.FlightComputer.AttitudeFrame.ToString(),
            ["steered"] = view.HasAim,
            ["onTarget"] = view.IsThere,
            ["toGoDeg"] = view.ToGo * 180.0 / Math.PI,
            ["degPerSecond"] = view.Rate * 180.0 / Math.PI,
            ["secondsToGo"] = SteerPlan.SecondsToGo(view.ToGo, view.Rate),
        }.ToJsonString();
    }

    [AgentCommand("home2.approach", Summary = "Puts a ship on the drum's axis with its free docking port facing a sled's, closing in on it and not turning. For tests; docking is the game's own.",
        Params = ["id:string - vehicle id of a ship that is at the drum", "design:string - or make one from this saved or shipped design",
            "sled:string - to the port of the sled with this id; default the one at the hub", "end:string - whose hub: A (default) or B", "distance:number - between the ports, m, default 30", "speed:number - m/s, default 0.5",
            "aside:number - off the axis, m, default 0: to fly in beside the spine", "asideDeg:number - towards this angle of the drum, default 0; the spokes are at 15 and every 90 from there",
            "control:bool - take control of the ship", "drum:string - default the first drum"])]
    internal static string Approach(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        Vehicle drum = FindDrum(Text(e, "drum"));
        SledView sled = SledOrHub(drum, e);
        double outside = sled.End.Turn(new Vec3(-Mod.Dims!.SpokeOuterX - 40.0, 0, 0)).X;
        Vehicle ship = Text(e, "id") is { } id ? FindVehicle(id)
            : InsideSpawner.Spawn(drum, new SpawnItem("ship", "Ship", SpawnKind.Design, Text(e, "design") ?? throw new ArgumentException("id or design is required"), new Vec3(1, 0, 0)),
                new SpawnAnchor("approach", "Approach", outside, 0, 0, Corotate: false), keepClear: false);
        Docking.Approach(sled.Craft, ship, Docking.PortOf(sled.Part), Number(e, "distance") ?? 30.0, Number(e, "speed") ?? 0.5,
            Number(e, "aside") ?? 0.0, Number(e, "asideDeg") ?? 0.0);
        if (Flag(e, "control") == true)
        {
            Program.ControlledVehicle = ship;
            Program.MainViewport.BaseCamera.SetFollow(ship, tidalLocking: false, changeControl: true, alert: false);
        }
        return new JsonObject { ["id"] = ship.Id, ["drum"] = drum.Id, ["mass"] = (double)ship.GetPhysicsStates().Props.TotalMass, ["inside"] = Describe(Readout.Of(ship, drum)) }.ToJsonString();
    }

    [AgentCommand("home2.undock", Summary = "Lets the ship at the port of a sled go, as the port's own menu does.",
        Params = ["sled:string - the sled with this id; default the one at the hub", "end:string - whose hub: A (default) or B", "drum:string - default the first drum"])]
    internal static string Undock(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle drum = FindDrum(Text(p.RootElement, "drum"));
        Docking.Undock(Docking.PortOf(SledOrHub(drum, p.RootElement).Part));
        return """{"ok":true}""";
    }

    [AgentCommand("home2.sled", Summary = "Makes a docking sled at a place of one of the drum's ends, or sends one to a place, where it locks into the drum; the turntable turns as needed, and what is in the way stops it. "
        + "home2.state lists the sleds.",
        Params = ["id:string - of the sled to send; without it a new one is made", "to:string! - a place of home2-dims.json: hub, 1-near, 1-far to 4-far",
            "end:string - where a new one is made: A (default) or B", "lock:bool - whether a new one locks, default true", "drum:string - default the first drum"])]
    internal static string Sled(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        Vehicle drum = FindDrum(Text(e, "drum"));
        SledPlace place = Mod.Dims!.Sleds.Place(Text(e, "to") ?? throw new ArgumentException("to is required"));
        Part sled;
        if (Text(e, "id") is { } id) SledControl.Order(drum, sled = FindSled(drum, id).Part, place);
        else sled = SledControl.SledOf(SledControl.Add(drum, End(e), place, Flag(e, "lock") ?? true))!;
        return Describe(FindSled(drum, sled.InstanceId.ToString())).ToJsonString();
    }

    [AgentCommand("home2.elevators", Summary = "Where the elevators' cabins are and how much is in each.", Params = ["drum:string - default the first drum"])]
    internal static string Elevators(string parameters)
    {
        using var p = Parse(parameters);
        return new JsonObject
        {
            ["cabins"] = new JsonArray([.. ElevatorControl.Views(FindDrum(Text(p.RootElement, "drum"))).Select(c => (JsonNode)new JsonObject
            {
                ["cabin"] = c.Cabin.Number, ["end"] = c.Cabin.End.Id.ToString(), ["name"] = c.Cabin.Name, ["spoke"] = c.Cabin.Spoke, ["floorM"] = c.FloorM, ["at"] = c.At?.ToString(), ["goal"] = c.Goal?.ToString(), ["held"] = c.IsHeld, ["moving"] = c.IsMoving, ["riders"] = c.Riders, ["secondsLeft"] = c.SecondsLeft,
            })]),
        }.ToJsonString();
    }

    [AgentCommand("home2.elevator", Summary = "Sends an elevator of one of the drum's ends to the hub or down to the drum's floor, holds it on its way or lets it go on, or stops it; whatever is "
        + "in it rides along. home2.elevators lists them.",
        Params = ["cabin:number! - 1 to 8, as on its walls", "end:string - A (default) or B", "do:string! - drum, hub, hold or stop", "drum:string - default the first drum"])]
    internal static string Elevator(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        Vehicle drum = FindDrum(Text(e, "drum"));
        CabinView[] all = [.. ElevatorControl.Views(drum)];
        int number = (int)(Number(e, "cabin") ?? throw new ArgumentException("cabin is required"));
        int at = Array.FindIndex(all, c => c.Cabin.Number == number && c.Cabin.End == End(e));
        if (at < 0) throw new ArgumentException($"cabin: 1 to {all.Length / 2}");
        switch (Text(e, "do"))
        {
            case "drum": ElevatorControl.Send(drum, at, ElevatorStop.Drum); break;
            case "hub": ElevatorControl.Send(drum, at, ElevatorStop.Hub); break;
            case "hold": ElevatorControl.Hold(drum, at); break;
            case "stop": ElevatorControl.Stop(drum, at); break;
            default: throw new ArgumentException("do: drum, hub, hold or stop");
        }
        CabinView now = ElevatorControl.Views(drum).ElementAt(at);
        return new JsonObject { ["riders"] = now.Riders, ["seconds"] = now.SecondsLeft }.ToJsonString();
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
        if (Flag(p.RootElement, "mark") == true) BodyMarks[body.Id] = r.Position;
        json["movedM"] = BodyMarks.TryGetValue(body.Id, out Vec3 mark) ? (r.Position - mark).Length : null;
        json["id"] = body.Id;
        json["situation"] = body.Situation.ToString();
        ParkView? view = ParkRegistry.View(body);
        json["phase"] = (view?.Phase ?? ParkPhase.Awake).ToString();
        json["reason"] = view?.Reason.ToString();
        json["since"] = view?.Since;
        json["parks"] = view?.Parks ?? 0;
        json["lastUnpark"] = view?.LastUnpark.ToString();
        if (body is KittenEva)
        {
            LocomotionState walk = InsideSpawner.Worker(body).LocomotionState;
            json["mode"] = walk.Mode.ToString();
            json["groundSpeed"] = walk.GroundSpeed;
            json["modeUpright"] = walk.UprightAlignment;
        }
        json["peakG"] = InsideSpawner.Worker(body).PeakGLoad;
        json["touchedVehicle"] = InsideSpawner.Worker(body).HadVehicleContactThisFrame;
        return json.ToJsonString();
    }

    [AgentCommand("home2.camera", Summary = "Where the main camera is in the drum that holds what it looks at: x, angle and distance from the axis, height over the floor, distance to the "
        + "focus beside the one asked for by the view, and how far the focus is from the middle of the picture. inside is false when the focus is in no drum.",
        Params = ["ground:bool - whether the drum's floor holds the camera, for pictures of the difference; on when the game starts"])]
    internal static string CameraPlace(string parameters)
    {
        using var p = Parse(parameters);
        if (Flag(p.RootElement, "ground") is { } ground) CameraPatch.GroundEnabled = ground;
        Camera camera = Program.MainViewport.BaseCamera;
        var json = new JsonObject { ["ground"] = CameraPatch.GroundEnabled, ["mode"] = Program.MainViewport.Mode.ToString(), ["following"] = camera.Following?.Id };
        json["inside"] = CameraPatch.TryLocate(camera, out Vec3 focus, out Vec3 at);
        if (camera.Following is not { } following) return json.ToJsonString();
        double3 toFocus = -camera.PositionCce;
        json["distance"] = toFocus.Length();
        json["distanceAsked"] = following.OrbitView.DistancePower * following.MeanRadius;
        json["offMiddleDeg"] = Math.Acos(Math.Clamp(double3.Dot(toFocus.Normalized(), camera.GetForwardEcl()), -1.0, 1.0)) * 180.0 / Math.PI;
        if (json["inside"]!.GetValue<bool>())
        {
            Cylindrical place = DrumFrame.ToCylindrical(at);
            json["x"] = place.X;
            json["radius"] = place.Radius;
            json["angleDeg"] = place.Angle * 180.0 / Math.PI;
            json["height"] = Mod.Dims!.FloorRadiusM - place.Radius;
            json["focusX"] = focus.X;
            json["focusHeight"] = Mod.Dims!.FloorRadiusM - DrumFrame.ToCylindrical(focus).Radius;
        }
        return json.ToJsonString();
    }

    [AgentCommand("home2.bodies", Summary = "Everything in the drum's bubble at once: phase, slip, gap and how far each has moved in the drum since the last call "
        + "with mark, and the largest of those.",
        Params = ["mark:bool - remember their places now", "drum:string - default the first drum"])]
    internal static string Bodies(string parameters)
    {
        using var p = Parse(parameters);
        Vehicle drum = FindDrum(Text(p.RootElement, "drum"));
        bool mark = Flag(p.RootElement, "mark") == true;
        var list = new JsonArray();
        double maxMoved = 0, maxSlip = 0, maxHeightChange = 0;
        int parked = 0;
        if (InsideSpawner.Worker(drum).Bubble is { } bubble)
            foreach (Vehicle body in ParkPatches.VehiclesOf(bubble).Select(v => v.ReadOnlyVehicle).Where(v => v != drum).OrderBy(v => v.Id, StringComparer.Ordinal))
            {
                Readout r = Readout.Of(body, drum);
                if (mark) BodyMarks[body.Id] = r.Position;
                double? moved = BodyMarks.TryGetValue(body.Id, out Vec3 from) ? (r.Position - from).Length : null;
                double lower = moved == null ? 0 : Math.Abs(DrumFrame.ToCylindrical(from).Radius - r.Radius);
                maxMoved = Math.Max(maxMoved, moved ?? 0);
                maxHeightChange = Math.Max(maxHeightChange, lower);
                maxSlip = Math.Max(maxSlip, r.Slip);
                ParkView? view = ParkRegistry.View(body);
                if (view?.Phase == ParkPhase.Parked) parked++;
                list.Add(new JsonObject
                {
                    ["id"] = body.Id, ["phase"] = (view?.Phase ?? ParkPhase.Awake).ToString(), ["reason"] = view?.Reason.ToString(), ["energy"] = view?.Energy,
                    ["x"] = r.Position.X, ["angleDeg"] = r.AngleDeg, ["gap"] = r.Gap, ["slip"] = r.Slip, ["upright"] = r.UpAlignment, ["movedM"] = moved,
                });
            }
        return new JsonObject
        {
            ["count"] = list.Count, ["parked"] = parked, ["maxMovedM"] = maxMoved, ["maxHeightChangeM"] = maxHeightChange, ["maxSlip"] = maxSlip, ["bodies"] = list,
        }.ToJsonString();
    }

    [AgentCommand("home2.trace", Summary = "With seconds: records a body's motion in the drum every frame for that long; several bodies can be recorded at once. Without: "
        + "what was recorded: settledAt (seconds from the start until the rest energy stays under the parking limit), touchedAt, goneAt, wokeAt and parkedAt (simulation time of its "
        + "first contact with a vehicle, its breaking up, first unparking and last parking), the largest slip, slide (slip along the floor), outward speed and felt g, the lowest gap, the spread of height, the mean and "
        + "spread of height, slip and felt g over the last quarter, and a thinned list of samples.",
        Params = ["id:string! - vehicle id", "seconds:number - simulated: start", "points:int - samples to list, default 12"])]
    internal static string TraceBody(string parameters)
    {
        using var p = Parse(parameters);
        string id = Text(p.RootElement, "id") ?? throw new ArgumentException("id is required");
        if (Number(p.RootElement, "seconds") is { } seconds)
        {
            Trace.Start(FindVehicle(id), FindDrum(null), seconds);
            return """{"recording":true}""";
        }
        if (Trace.Of(id) is not { Samples: { Count: > 0 } all } trace) return """{"samples":0}""";
        double start = all[0].Time;
        int last = all.Count - 1;
        while (last >= 0 && all[last].Energy <= ParkRegistry.Settings.RestEnergy) last--;
        var tail = all.Skip(all.Count * 3 / 4).ToList();
        int points = (int)(Number(p.RootElement, "points") ?? 12);
        var list = new JsonArray();
        for (int i = 0; i < points; i++)
        {
            Readout r = all[(int)((all.Count - 1) * (double)i / Math.Max(points - 1, 1))];
            list.Add(new JsonArray(Math.Round(r.Time - start, 3), Math.Round(r.Position.X, 4), Math.Round(r.AngleDeg, 5), Math.Round(r.Gap, 5), Math.Round(r.Slip, 5), Math.Round(r.FeltG, 4), Math.Round(r.Energy, 6)));
        }
        return new JsonObject
        {
            ["recording"] = trace.Running,
            ["startedAt"] = start,
            ["touchedAt"] = trace.TouchedAt,
            ["touchedAfter"] = trace.TouchedAt - start,
            ["goneAt"] = trace.GoneAt,
            ["wokeAt"] = trace.WokeAt,
            ["parkedAt"] = trace.ParkedAt,
            ["samples"] = all.Count,
            ["seconds"] = all[^1].Time - start,
            ["settledAt"] = last == all.Count - 1 ? null : all[last + 1].Time - start,
            ["maxSlip"] = all.Max(r => r.Slip),
            ["maxSlide"] = all.Max(r => Math.Sqrt(Math.Max(r.Slip * r.Slip - r.RadialSpeed * r.RadialSpeed, 0.0))),
            ["maxOutwardSpeed"] = all.Max(r => r.RadialSpeed),
            ["maxFeltG"] = all.Max(r => r.FeltG),
            ["minGap"] = all.Min(r => r.Gap),
            ["minUpright"] = all.Min(r => r.UpAlignment),
            ["heightSpread"] = all.Max(r => r.Height) - all.Min(r => r.Height),
            ["movedM"] = all.Max(r => (r.Position - all[0].Position).Length),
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
            ["columns"] = "seconds, x m, angle deg, gap m, slip m/s, felt g, rest energy",
            ["list"] = list,
        }.ToJsonString();
    }

    [AgentCommand("home2.sway", Summary = "With seconds: records how the middle of both ends, where the hub's docking ports are, moves across the axis, as a ship that waits there sees it. "
        + "Without: per end the greatest distance from the middle of its path in metres and the greatest speed across the axis in m/s. Seen from outside a wobble goes round in 41 s at 2 rpm: record longer.",
        Params = ["seconds:number - simulated: start", "drum:string"])]
    internal static string MeasureSway(string parameters)
    {
        using var p = Parse(parameters);
        if (Number(p.RootElement, "seconds") is { } seconds)
        {
            SwayMeter.Start(FindDrum(Text(p.RootElement, "drum")), seconds);
            return """{"recording":true}""";
        }
        if (SwayMeter.Result() is not { } r) return """{"samples":0}""";
        return new JsonObject
        {
            ["recording"] = SwayMeter.Running,
            ["samples"] = r.Samples,
            ["seconds"] = r.Seconds,
            ["a"] = End(r.A),
            ["b"] = End(r.B),
            ["most"] = Math.Max(r.A.CircleM, r.B.CircleM),
        }.ToJsonString();

        static JsonObject End(SwayMeter.Sway s) => new() { ["circleM"] = s.CircleM, ["speedMps"] = s.SpeedMps };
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
        Params = ["enabled:bool - freeze bodies at rest to the drum", "freeFlight:bool - true wall distance for loose bodies", "walking:bool - the floor is ground to kittens",
            "restEnergy:number", "restSeconds:number", "threatMargin:number - m", "threatSeconds:number"])]
    internal static string Park(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        if (Flag(e, "enabled") is { } enabled) ParkRegistry.ParkingEnabled = enabled;
        if (Flag(e, "freeFlight") is { } freeFlight) ParkRegistry.FreeFlightEnabled = freeFlight;
        if (Flag(e, "walking") is { } walking) ParkRegistry.WalkingEnabled = walking;
        RestSettings now = ParkRegistry.Settings;
        ParkRegistry.Settings = new RestSettings(Number(e, "restEnergy") ?? now.RestEnergy, Number(e, "restSeconds") ?? now.RestSeconds,
            Number(e, "threatMargin") ?? now.ThreatMarginM, Number(e, "threatSeconds") ?? now.ThreatSeconds);
        return Settings().ToJsonString();
    }

    [AgentCommand("home2.balance", Summary = "The counterweights: where each is and goes, and what they leave over in metres (offset: the centre of mass from the "
        + "axis; tilt: the axis the drum would like to turn about from its own, at its ends; along: the centre of mass from mid length), with the weights at rest, now and at best. "
        + "testTonnes puts a load on the floor that is only a number; it comes on at 50 t a second.",
        Params = ["on:bool - balance, or send the weights back to rest", "testTonnes:number - 0 takes it off", "testX:number - m along the drum, default 0",
            "testAngleDeg:number - default 0", "testRadius:number - m from the axis, default the floor", "drum:string - default the first drum"])]
    internal static string BalanceDrum(string parameters)
    {
        using var p = Parse(parameters);
        JsonElement e = p.RootElement;
        Vehicle drum = FindDrum(Text(e, "drum"));
        if (Flag(e, "on") is { } on) BalanceControl.IsOn = on;
        if (Number(e, "testTonnes") is { } tonnes)
            BalanceControl.SetTest(drum, new TestLoad(tonnes * 1000.0, Number(e, "testX") ?? 0.0, Number(e, "testRadius") ?? Mod.Dims!.FloorRadiusM, Number(e, "testAngleDeg") ?? 0.0));
        BalanceView b = BalanceControl.View(drum) ?? throw new InvalidOperationException("the drum is not looked after yet: let a frame pass");
        return new JsonObject
        {
            ["drum"] = drum.Id,
            ["on"] = BalanceControl.IsOn,
            ["moving"] = b.Moving,
            ["saturated"] = b.IsSaturated,
            ["swayM"] = b.SwayM,
            ["damping"] = b.Damping,
            ["attachedKg"] = b.LoadKg,
            ["testKg"] = b.Test.MassKg,
            ["rest"] = Left(b.Rest),
            ["now"] = Left(b.Now),
            ["best"] = Left(b.AtBest),
            ["weights"] = new JsonObject(b.Rods.Select((r, i) => KeyValuePair.Create(r.Id, (JsonNode?)new JsonObject { ["at"] = b.Places[i], ["to"] = b.Targets[i] }))),
        }.ToJsonString();

        static JsonObject Left(Balance.Left l) => new() { ["offsetM"] = l.OffsetM, ["tiltM"] = l.TiltM, ["alongM"] = l.AlongM };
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
        ["walking"] = ParkRegistry.WalkingEnabled,
        ["threatMargin"] = ParkRegistry.Settings.ThreatMarginM,
        ["threatSeconds"] = ParkRegistry.Settings.ThreatSeconds,
        ["restEnergy"] = ParkRegistry.Settings.RestEnergy,
        ["restSeconds"] = ParkRegistry.Settings.RestSeconds,
    };

    private static SledView FindSled(Vehicle drum, string id)
        => SledControl.Views(drum).FirstOrDefault(s => s.Part.InstanceId.ToString() == id) ?? throw new ArgumentException($"no sled {id} at {drum.Id}");

    private static DrumEnd End(JsonElement e) => DrumEnd.Of(Mod.Dims!, Enum.Parse<EndId>(Text(e, "end") ?? "A", ignoreCase: true));

    /// <summary>The sled with the id that is asked for, else the one at the hub of the end that is.</summary>
    private static SledView SledOrHub(Vehicle drum, JsonElement e)
        => Text(e, "sled") is { } id ? FindSled(drum, id) : Docking.HubSled(drum, End(e)) ?? throw new ArgumentException($"no sled is at the hub of end {End(e).Letter}");

    private static JsonNode Describe(SledView s)
    {
        bool docked = Docking.PortOf(s.Part).Docked;
        return new JsonObject
        {
            ["id"] = s.Part.InstanceId.ToString(), ["number"] = s.Number, ["end"] = s.End.Id.ToString(), ["name"] = s.Name, ["craft"] = s.Craft.Id, ["locked"] = s.IsLocked, ["radius"] = s.Pose.RadiusM, ["angleDeg"] = s.Pose.AngleDeg,
            ["target"] = s.Target?.Id, ["secondsLeft"] = s.SecondsLeft, ["docked"] = docked, ["lockErrorM"] = s.LockErrorM, ["lockErrorDeg"] = s.LockErrorDeg,
        };
    }

    private static JsonObject Describe(Vehicle drum, bool mark)
    {
        ReadOnlyPhysicsStates states = drum.GetPhysicsStates();
        double3 rates = drum.BodyRates;
        double3 axis = new double3(1, 0, 0).Transform(drum.Body2Cce);
        double rpm = DrumDims.OmegaToRpm(rates.Length());
        if (mark)
        {
            DrumMarks[drum] = (axis, rpm);
            DrumPush.Reset();
        }
        bool marked = DrumMarks.TryGetValue(drum, out var from) && from.Rpm > 0;
        double? byPush = marked ? DrumDims.OmegaToRpm(DrumPush.Impulse.X / states.Props.TotalMassPropsAsmb.Props.Inertia.XX) / from.Rpm : null;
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
        DrumIndex.TryGet(drum, out DrumInfo? info);
        double3 centre = info is null ? double3.Zero : (-info.CentreBody).Transform(info.Drum2Body.Inverse());
        DrumEnd a = DrumEnd.Of(Mod.Dims!, EndId.A), b = DrumEnd.Of(Mod.Dims!, EndId.B);
        JsonArray Orders(DrumEnd end) => new([.. SledControl.Work(drum, end).Orders.Select(o => (JsonNode)$"{o.Sled.InstanceId} to {o.Goal.Id}")]);
        JsonNode? Table(DrumEnd end) => info == null ? null : SledControl.TableDeg(info.Part, end, Universe.GetElapsedSeconds());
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
            ["centreOfMass"] = info is null ? null : new JsonArray(centre.X, centre.Y, centre.Z),
            ["inverseInertia"] = new JsonArray(states.Props.TotalMassPropsInvAsmb.Props.Inertia.XX, states.Props.TotalMassPropsInvAsmb.Props.Inertia.YY,
                states.Props.TotalMassPropsInvAsmb.Props.Inertia.ZZ),
            // What thrusters did to the drum since the mark, and the change of spin that makes; rpmChange has to be the same.
            ["pushNms"] = new JsonArray(DrumPush.Impulse.X, DrumPush.Impulse.Y, DrumPush.Impulse.Z),
            ["rpmChangeByPush"] = byPush,
            ["rpmChangeNotByPush"] = marked ? rpm / from.Rpm - 1.0 - byPush : null,
            ["situation"] = drum.Situation.ToString(),
            ["onRails"] = drum.Situation.IsOnRails(),
            ["altitudeKm"] = (drum.Orbit.StateVectors.PositionCci.Length() - drum.Parent.MeanRadius) / 1000.0,
            ["period"] = drum.Orbit.Period,
            ["boundingRadius"] = drum.BoundingSphereRadiusBody,
            ["bubbleVehicles"] = bubble?.NumVehicles ?? 0,
            ["parts"] = drum.Parts.Parts.Length,
            ["docked"] = (info?.Docked.Count ?? 0) - SledControl.Views(drum).Count(s => s.IsLocked && !Docking.PortOf(s.Part).Docked),
            ["sleds"] = new JsonArray([.. SledControl.Views(drum).OrderBy(s => s.End.Id).ThenBy(s => s.Number).Select(Describe)]),
            ["sledOrders"] = Orders(a),
            ["sledProblem"] = SledControl.Work(drum, a).Problem,
            ["tableDeg"] = Table(a),
            ["endB"] = new JsonObject { ["sledOrders"] = Orders(b), ["sledProblem"] = SledControl.Work(drum, b).Problem, ["tableDeg"] = Table(b) },
            ["roadLights"] = info == null ? null : Fittings.RoadLightsOf(info).Lit,
            ["noonDeg"] = Daylight.Cycle.NoonDeg(Universe.GetElapsedSeconds()),
            ["safetySlices"] = info == null ? null : Fittings.SafetySlicesOf(info),
            ["rcs"] = drum.FlightComputer.RCSMode.ToString(),
            ["attitudeMode"] = drum.FlightComputer.AttitudeMode.ToString(),
            ["spinTargetRpm"] = SpinControl.TargetRpm(drum),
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
