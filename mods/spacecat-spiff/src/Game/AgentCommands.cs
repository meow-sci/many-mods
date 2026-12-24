using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;

namespace MeowSci.SpacecatSpiff;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>What a test run can ask and tell Spacecat Spiff (docs/game-tests.md lists what each scenario proves).</summary>
internal static class AgentCommands
{
    [AgentCommand("spiff.state",
        Summary = "Spacecat Spiff's state (kitten.gauges answers GaugeCanvas.IsVisibleIn for EVA and Vehicle contexts; kitten.equipmentSubmissions/probeSkips count render-patch work): whether it started and its patches are ready, whether its parts loaded, the window (visible, hint, button centres), the controller (status, pending, assist, steering), and the target kitten (the flown EVA kitten or the one in the editor): id, configured, enabled, whether both buttons are enabled and why not, undo enabled, nodes (name, position, direction, radius, attached part, its scale), fitted, attitude/control mode, and telemetry (mass, centre of mass and of thrust in vehicle-assembly metres with -Z up, comAboveThrust, principal inertia, engines, active engines, engine scale, live and max thrust, gravity, TWR at min and max throttle, hover throttle, fuel, throttle, body rates and their max in deg/s, tilt from vertical, largest gimbal angle, radar altitude).")]
    internal static string State()
    {
        var controller = Mod.Controller;
        var kitten = SpiffController.Target;
        var state = new JsonObject
        {
            ["started"] = controller != null,
            ["startupError"] = Mod.StartupError,
            ["patchesReady"] = SpiffPatches.Ready,
            ["frameHook"] = SpiffFrameHook.IsApplied,
            ["partsLoaded"] = new JsonObject
            {
                [SpiffLayout.TankPartId] = Loaded(SpiffLayout.TankPartId),
                [SpiffLayout.EnginePartId] = Loaded(SpiffLayout.EnginePartId),
            },
            ["editorOpen"] = Program.IsEditorOpen,
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["controlledIsKitten"] = Program.ControlledVehicle is KittenEva,
            ["window"] = new JsonObject
            {
                ["visible"] = Mod.Window?.Visible ?? false,
                ["hint"] = SpiffWindow.LastHint,
                ["ui"] = new JsonObject(SpiffWindow.UiPoints.Select(kv => new KeyValuePair<string, JsonNode?>(kv.Key,
                    new JsonArray(Math.Round(kv.Value.X), Math.Round(kv.Value.Y))))),
            },
            ["enabledCount"] = controller?.EnabledCount ?? 0,
            ["lastEngineScale"] = Math.Round(SpiffFitting.LastEngineScale, 4),
            ["engineScaleOverride"] = SpiffFitting.EngineScaleOverride,
        };
        if (controller != null)
        {
            state["status"] = controller.Status;
            state["pending"] = controller.IsPending;
            state["assist"] = controller.Assist.ToString();
            state["steering"] = controller.AssistSteering;
            bool canPromote = controller.CanPromote(kitten, out var hint);
            state["canPromote"] = canPromote;
            state["promoteHint"] = hint;
            state["canUndo"] = controller.CanUndo(kitten, out var undoHint);
            state["undoHint"] = undoHint;
        }
        state["kitten"] = kitten == null ? null : Describe(kitten, controller);
        state["thugLife"] = DescribeThugLife();
        return state.ToJsonString();
    }

    private static JsonObject? DescribeThugLife()
    {
        var thug = SpiffThugLife.Instance;
        if (thug == null) return null;
        var glasses = thug.Glasses;
        var entry = glasses.Entry;
        return new JsonObject
        {
            ["on"] = glasses.IsOn,
            ["wearer"] = glasses.Wearer?.Id,
            ["slidingOn"] = glasses.IsSlidingOn,
            ["slidingOff"] = glasses.IsSlidingOff,
            ["position"] = entry == null ? null
                : new JsonArray(Math.Round(entry.Position.X, 4), Math.Round(entry.Position.Y, 4), Math.Round(entry.Position.Z, 4)),
            ["ready"] = thug.Manager.IsReady,
            ["gpuReady"] = thug.Manager.IsGpuReady,
            ["lastError"] = glasses.LastError ?? thug.Manager.LastError,
            ["pairs"] = thug.Manager.Entries.Count,
            ["draws"] = MeowSci.ThugLife.ThugLifeQuadRenderer.Draws,
            ["probeSkips"] = MeowSci.ThugLife.ThugLifeQuadRenderer.ProbeSkips,
            ["targetMismatches"] = MeowSci.ThugLife.ThugLifeQuadRenderer.TargetMismatches,
        };
    }

    [AgentCommand("spiff.thugLife",
        Summary = "Presses the Thug Life toggle for the flown EVA kitten: on slides the sunglasses in from off-screen, off slides them away (1.2 s ease-out). Returns spiff.state.",
        Params = ["on:bool - on (default true) or off"])]
    internal static string ThugLife(string parameters)
    {
        var args = Parse(parameters);
        var thug = SpiffThugLife.Instance ?? throw new InvalidOperationException("Thug Life is unavailable (see the log).");
        var kitten = Program.ControlledVehicle as KittenEva ?? throw new InvalidOperationException("Fly an EVA kitten first.");
        bool on = args["on"]?.GetValue<bool>() ?? true;
        if (!thug.Set(kitten, on)) throw new InvalidOperationException(thug.LastError ?? "Thug Life could not start.");
        return State();
    }

    [AgentCommand("spiff.window",
        Summary = "Shows or hides the Spacecat Spiff window (as the Mods menu item does). Returns spiff.state.",
        Params = ["visible:bool - show (default true) or hide"])]
    internal static string Window(string parameters)
    {
        var args = Parse(parameters);
        var window = Mod.Window ?? throw new InvalidOperationException("Spacecat Spiff did not start.");
        window.Visible = args["visible"]?.GetValue<bool>() ?? true;
        return State();
    }

    [AgentCommand("spiff.eva",
        Summary = "Test kitten: sends a kitten out of a vessel's hatch on EVA as the stock EVA button does (EVADoor.PerformEvaForSeat), seating a free roster kitten first when no seat is crewed. The game spawns the kitten next frame and switches control to it. Returns the request result, the kitten and the seat.",
        Params = ["vehicle:string - vessel id (default: the controlled vessel)"])]
    internal static string Eva(string parameters)
    {
        var args = Parse(parameters);
        var vehicle = FindVehicle(args);
        if (vehicle is KittenEva) throw new ArgumentException("that is already an EVA kitten");
        var roster = Universe.KittenRoster;
        var seats = new List<IVASeat>();
        foreach (IVASeat each in vehicle.Parts.Modules.Get<IVASeat>()) seats.Add(each);
        if (seats.Count == 0) throw new ArgumentException($"{vehicle.Id} has no seats");
        var seat = seats.FirstOrDefault(s => roster.Find(s.AssignedKittenHash) != null);
        if (seat == null)
        {
            var free = roster.Kittens.FirstOrDefault(k => !k.Kia && !k.Retired && !k.AssignedToVehicle)
                ?? throw new ArgumentException("no free kitten on the roster");
            seat = seats[0];
            var seated = Vehicle.SetSeatCrew(seat, free.NameHash, vehicle.Id, vehicle.HasLaunched);
            if (seated != CrewSeatResult.Seated) throw new InvalidOperationException($"could not seat {free.Name}: {seated}");
        }
        string? name = roster.Find(seat.AssignedKittenHash)?.Name;
        var result = EVADoor.PerformEvaForSeat(vehicle, seat);
        return new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["seat"] = seat.TemplateId,
            ["kitten"] = name,
            ["result"] = result.ToString(),
            ["queued"] = result == EvaRequest.Queued,
        }.ToJsonString();
    }

    [AgentCommand("spiff.transmogrify",
        Summary = "Presses \"Transmogrify Now!\" for the flown EVA kitten (refused with the window's hint when the button is disabled). The change runs at the next physics step. Returns spiff.state.")]
    internal static string Transmogrify()
    {
        var (controller, kitten) = Promotable();
        controller.RequestTransmogrify(kitten);
        return State();
    }

    [AgentCommand("spiff.load-editor",
        Summary = "Presses \"Transmogrify in Editor\" for the flown EVA kitten (refused with the window's hint when disabled): fits the parts, opens the vehicle editor on the kitten, and enters Spacecat Spiff mode when the editor closes (editor.exit). Returns spiff.state.")]
    internal static string LoadEditor()
    {
        var (controller, kitten) = Promotable();
        controller.RequestLoadInEditor(kitten);
        return State();
    }

    [AgentCommand("spiff.undo",
        Summary = "Presses \"Back to EVA\": leaves Spacecat Spiff mode and takes the Spacecat Spiff parts and nodes off the kitten. Returns spiff.state.")]
    internal static string Undo()
    {
        var controller = Controller();
        var kitten = SpiffController.Target ?? throw new InvalidOperationException("no EVA kitten");
        if (!controller.CanUndo(kitten, out var hint))
            throw new InvalidOperationException(hint.Length > 0 ? hint : "nothing to undo");
        controller.RequestUndo(kitten);
        return State();
    }

    [AgentCommand("spiff.engines",
        Summary = "Ignites (arm and start) or shuts down the flown Spacecat Spiff's engines, as the window's button does. Returns spiff.state.",
        Params = ["on:bool - ignite (default true) or shut down"])]
    internal static string Engines(string parameters)
    {
        var args = Parse(parameters);
        var controller = Controller();
        var kitten = SpiffController.Target ?? throw new InvalidOperationException("no EVA kitten");
        controller.RequestEngines(kitten, args["on"]?.GetValue<bool>() ?? true);
        return State();
    }

    [AgentCommand("spiff.assist",
        Summary = "Sets the stability assist: Off (manual only), Hold (rate hold in the local horizon frame when no steering key is held) or Upright (turn head-up when no steering key is held). Returns spiff.state.",
        Params = ["mode:string - Off, Hold or Upright"])]
    internal static string Assist(string parameters)
    {
        var args = Parse(parameters);
        var controller = Controller();
        string mode = args["mode"]?.GetValue<string>() ?? throw new ArgumentException("mode is required");
        if (!Enum.TryParse<SpiffAssist>(mode, ignoreCase: true, out var assist))
            throw new ArgumentException($"unknown assist '{mode}'");
        controller.Assist = assist;
        return State();
    }

    private static Brutal.Numerics.double3? _markedNose;

    [AgentCommand("spiff.flight-computer",
        Summary = "Presses one of the navball's flight-computer buttons for the flown kitten (Vehicle.SetEnum, the call the stock gauge button makes), at the next physics step. Returns spiff.state.",
        Params = ["type:string! - FlightComputerAttitudeMode, VehicleReferenceFrame (the RATE buttons: EclBody STAR, EnuBody SURF, Lvlh ORBT, VlfBody OVEL) or FlightComputerAttitudeTrackTarget", "value:string! - the enum value, e.g. EnuBody or Up"])]
    internal static string FlightComputerButton(string parameters)
    {
        var args = Parse(parameters);
        var kitten = Program.ControlledVehicle as KittenEva ?? throw new InvalidOperationException("Fly an EVA kitten first.");
        string type = args["type"]?.GetValue<string>() ?? throw new ArgumentException("type is required");
        string value = args["value"]?.GetValue<string>() ?? throw new ArgumentException("value is required");
        Enum button = type switch
        {
            nameof(FlightComputerAttitudeMode) => Enum.Parse<FlightComputerAttitudeMode>(value),
            nameof(VehicleReferenceFrame) => Enum.Parse<VehicleReferenceFrame>(value),
            nameof(FlightComputerAttitudeTrackTarget) => Enum.Parse<FlightComputerAttitudeTrackTarget>(value),
            _ => throw new ArgumentException($"unknown button type '{type}'"),
        };
        SpiffFrameHook.Enqueue(() => { if (!kitten.IsDisposed) kitten.SetEnum(button); });
        return State();
    }

    [AgentCommand("spiff.mark-nose",
        Summary = "Remembers where the flown kitten's nose (head) points over the local horizon; kitten.noseDriftDeg in spiff.state is the angle from there since. Returns spiff.state.")]
    internal static string MarkNose()
    {
        var kitten = Program.ControlledVehicle as KittenEva ?? throw new InvalidOperationException("Fly an EVA kitten first.");
        _markedNose = NoseEnu(kitten);
        return State();
    }

    /// <summary>The kitten's nose (head) in local east, north, up.</summary>
    private static Brutal.Numerics.double3? NoseEnu(KittenEva kitten) => kitten.GetEnu2Cce() is { } enu2Cce
        ? new Brutal.Numerics.double3(0, 0, -1).Transform(kitten.Body2Cce).Transform(enu2Cce.Inverse())
        : null;

    private static JsonNode? NoseDrift(KittenEva kitten)
    {
        if (_markedNose is not { } marked || NoseEnu(kitten) is not { } nose) return null;
        return Math.Round(Math.Acos(Math.Clamp(Brutal.Numerics.double3.Dot(marked, nose), -1, 1)) * 180 / Math.PI, 3);
    }

    [AgentCommand("spiff.mode",
        Summary = "Low-level: switches the flown kitten into or out of Spacecat Spiff mode without fitting or removing parts. Returns spiff.state.",
        Params = ["spiff:bool - true for Spacecat Spiff mode, false for EVA"])]
    internal static string Mode(string parameters)
    {
        var args = Parse(parameters);
        var controller = Controller();
        var kitten = SpiffController.Target ?? throw new InvalidOperationException("no EVA kitten");
        controller.RequestMode(kitten, args["spiff"]?.GetValue<bool>() ?? true);
        return State();
    }

    [AgentCommand("spiff.tune",
        Summary = "Tuning aid: forces the foot-rocket scale used by the next fitting (null clears it; the computed scale gives a full-throttle TWR of 3 on the body below). Returns spiff.state.",
        Params = ["engineScale:number - part scale 0.05..2, or null"])]
    internal static string Tune(string parameters)
    {
        var args = Parse(parameters);
        SpiffFitting.EngineScaleOverride = args["engineScale"]?.GetValue<double>();
        return State();
    }

    private static JsonObject Describe(KittenEva kitten, SpiffController? controller)
    {
        var root = kitten.Parts.Root;
        var nodes = new JsonArray();
        foreach (var anchor in SpiffConnectors.GetOwned(root))
        {
            var other = anchor.Connection?.OtherPart(root);
            nodes.Add(new JsonObject
            {
                ["name"] = anchor.Id,
                ["position"] = Vector(anchor.PositionParentAsmb),
                ["direction"] = Vector(new Brutal.Numerics.double3(1, 0, 0).Transform(anchor.Asmb2ParentAsmb)),
                ["part"] = other?.FullPart.Template.Id,
                ["partScale"] = other == null ? null : Math.Round(other.FullPart.Scale.X, 4),
            });
        }
        var json = new JsonObject
        {
            ["id"] = kitten.Id,
            ["configured"] = controller?.IsConfigured(kitten) ?? false,
            ["enabled"] = controller?.IsEnabled(kitten) ?? false,
            ["fitted"] = nodes.Count > 0 && SpiffFitting.IsFitted(kitten),
            ["nodes"] = nodes,
            ["attitudeMode"] = kitten.FlightComputer.AttitudeMode.ToString(),
            ["attitudeFrame"] = kitten.FlightComputer.AttitudeFrame.ToString(),
            ["trackTarget"] = kitten.FlightComputer.AttitudeTrackTarget.ToString(),
            ["customTargetDeg"] = Vector(kitten.FlightComputer.CustomAttitudeTarget * (180 / Math.PI)),
            ["noseEnu"] = NoseEnu(kitten) is { } nose ? Vector(nose) : null,
            ["noseDriftDeg"] = NoseDrift(kitten),
            ["situation"] = kitten.Situation.ToString(),
            // KSA 6067 moved the EVA/Vehicle gauge switch into the static GaugeCanvas.IsVisibleIn (SpiffFlightComputerPatches):
            // a Spacecat Spiff answers like a vessel while it is the controlled vehicle.
            ["gauges"] = new JsonObject
            {
                ["eva"] = GaugeCanvas.IsVisibleIn(new List<GaugeVisibilityFlag> { GaugeVisibilityFlag.EVA }, GaugeContextMatch.All),
                ["vehicle"] = GaugeCanvas.IsVisibleIn(new List<GaugeVisibilityFlag> { GaugeVisibilityFlag.Vehicle }, GaugeContextMatch.All),
            },
            // KSA 6016: equipment drawn with the kitten, and draws skipped inside its own reflection probe.
            ["equipmentSubmissions"] = SpiffRenderPatches.EquipmentSubmissions,
            ["probeSkips"] = SpiffRenderPatches.ProbeSkips,
        };
        try { json["telemetry"] = SpiffTelemetry.Of(kitten).ToJson(); }
        catch (Exception ex) { json["telemetryError"] = ex.Message; }
        try { AddGeometry(json, kitten); }
        catch (Exception ex) { json["geometryError"] = ex.Message; }
        return json;
    }

    /// <summary>Where each Spacecat Spiff part and nozzle sits on the kitten (vehicle-assembly metres, -Z up):
    /// the measurements behind "bells at the feet, tank inside the body".</summary>
    private static void AddGeometry(JsonObject json, KittenEva kitten)
    {
        var parts = new JsonArray();
        foreach (var part in kitten.Parts.Parts)
        {
            string id = part.FullPart.Template.Id;
            if (id != SpiffLayout.EnginePartId && id != SpiffLayout.TankPartId) continue;
            var (min, max) = part.ComputeBoundingBoxVehicleAsmb();
            parts.Add(new JsonObject
            {
                ["part"] = id,
                ["position"] = Vector(part.PositionVehicleAsmb),
                ["axisX"] = Vector(new Brutal.Numerics.double3(1, 0, 0).Transform(part.Asmb2VehicleAsmb)),
                ["scale"] = Math.Round(part.Scale.X, 4),
                ["boundsMin"] = Vector(min),
                ["boundsMax"] = Vector(max),
            });
        }
        json["parts"] = parts;
        var nozzles = new JsonArray();
        var tree = kitten.Parts;
        if (tree.RocketNozzles != null)
        {
            var enumerator = tree.RocketNozzles.ModulesAndStates.GetEnumerator();
            while (enumerator.MoveNext())
            {
                var nozzle = enumerator.Current.Module;
                if (nozzle.Parent?.FullPart.Template.Id != SpiffLayout.EnginePartId) continue; // not the MMU's
                var state = enumerator.Current.State;
                var matrix = nozzle.Parent.MatrixAsmb2VehicleAsmb;
                nozzles.Add(new JsonObject
                {
                    ["restLocation"] = Vector(Brutal.Numerics.double3.Unpack(in nozzle.LocationAsmb).Transform(matrix)),
                    ["restDirection"] = Vector((-Brutal.Numerics.double3.Unpack(in nozzle.ExhaustDirectionAsmb)).Transform(nozzle.Parent.Asmb2VehicleAsmb)),
                    ["location"] = Vector(Brutal.Numerics.double3.Unpack(in state.ThrustLocationVehicleAsmb)),
                    ["direction"] = Vector(Brutal.Numerics.double3.Unpack(in state.ThrustDirectionVehicleAsmb)),
                    ["thrustFraction"] = Math.Round(state.ThrustFraction, 4),
                });
            }
        }
        json["nozzles"] = nozzles;
        var tanks = new JsonArray();
        var moleStates = tree.Moles != null ? tree.Moles.States : default;
        foreach (Tank tank in tree.Modules.Get<Tank>())
        {
            tanks.Add(new JsonObject
            {
                ["part"] = tank.Parent?.FullPart.Template.Id,
                ["volume"] = Math.Round(tank.StorageVolume, 5),
                ["mix"] = tank.AssignedMix?.Name,
                ["moles"] = tank.Moles.Count,
                ["consumers"] = tank.AvailableConsumers.Count,
                ["substanceKg"] = moleStates.IsEmpty ? null : Math.Round(tank.ComputeSubstanceMass(moleStates), 3),
            });
        }
        json["tanks"] = tanks;
        // The stock flight computer's attitude loop, per control axis (X roll, Y pitch, Z yaw of its control frame):
        // which actuator owns the axis, the errors it acts on (rad, rad/s), TVC authority (rad/s^2 at full
        // deflection) and the gimbal deflection it measures (fraction of full).
        var fc = kitten.FlightComputer;
        var steer = new JsonArray();
        foreach (var angles in fc.Tvcs.SteerAngles)
            steer.Add(new JsonArray(Math.Round(angles.X * 180 / Math.PI, 3), Math.Round(angles.Y * 180 / Math.PI, 3)));
        json["flightComputer"] = new JsonObject
        {
            ["control"] = $"{fc.ActiveControlSystem.X}/{fc.ActiveControlSystem.Y}/{fc.ActiveControlSystem.Z}",
            ["gimbals"] = fc.VehicleConfig.Gimbals.Count,
            ["errorAngles"] = Vector(Brutal.Numerics.double3.Unpack(in fc.ErrorAngles)),
            ["errorRates"] = Vector(Brutal.Numerics.double3.Unpack(in fc.ErrorRates)),
            ["tvcAuthority"] = Vector(Brutal.Numerics.double3.Unpack(in fc.TvcTorqueAuthority)),
            ["tvcDeflection"] = Vector(Brutal.Numerics.double3.Unpack(in fc.TvcDeflection)),
            ["tvcNaturalFrequency"] = Vector(Brutal.Numerics.double3.Unpack(in fc.TvcNaturalFrequency)),
            ["rcsAuthority"] = Vector(Brutal.Numerics.double3.Unpack(in fc.RcsTorqueAuthority)),
            ["steeringInterval"] = Math.Round(fc.SteeringInterval, 4),
            ["steerAnglesDeg"] = steer,
        };
    }

    private static (SpiffController, KittenEva) Promotable()
    {
        var controller = Controller();
        var kitten = SpiffController.Target;
        if (!controller.CanPromote(kitten, out var hint)) throw new InvalidOperationException(hint);
        return (controller, kitten!);
    }

    private static SpiffController Controller() =>
        Mod.Controller ?? throw new InvalidOperationException($"Spacecat Spiff did not start: {Mod.StartupError}");

    private static Vehicle FindVehicle(JsonObject args)
    {
        if (args["vehicle"]?.GetValue<string>() is { } id)
            return Universe.CurrentSystem?.Get(id) as Vehicle ?? throw new ArgumentException($"no vehicle '{id}'");
        return Program.ControlledVehicle ?? throw new ArgumentException("no controlled vehicle (pass vehicle)");
    }

    private static bool Loaded(string id)
    {
        // ModLibrary.TryGet has no case for part templates; Get throws for an id that is not loaded.
        try { return ModLibrary.Get<PartTemplate>(id) != null; }
        catch (Exception) { return false; }
    }

    private static JsonArray Vector(Brutal.Numerics.double3 v) =>
        new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));

    private static JsonObject Parse(string parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters)) return new JsonObject();
        try { return JsonNode.Parse(parameters) as JsonObject ?? new JsonObject(); }
        catch (JsonException ex) { throw new ArgumentException($"parameters are not JSON: {ex.Message}"); }
    }
}
