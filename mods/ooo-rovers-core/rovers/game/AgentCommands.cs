using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Trees;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props). A present harness calls these on
// the main thread at the simulation point (no solver running) with JSON text; without one they are never called.

/// <summary>What a test run can ask the rovers system (docs/game-tests.md, "Bridge commands").</summary>
internal static partial class AgentCommands
{
    private static readonly string[] KindNames = ["sphere", "capsule", "box", "cylinder", "hull", "triangle"];

    [AgentCommand("rover.launchBounds", Summary = "Native and expanded launch bounds of the editor craft, in assembly metres.")]
    internal static string LaunchBounds()
    {
        if (!Program.EditorFlag || Program.Editor?.EditingSpace.Parts is not { } tree)
            throw new InvalidOperationException("Open the editor and load a craft first.");
        _ = tree.ComputeSpawnBoundingBoxAsmb();
        return new JsonObject
        {
            ["nativeMinX"] = RoverLaunchBounds.LastNativeMinX,
            ["minX"] = RoverLaunchBounds.LastMinX,
            ["wheels"] = RoverLaunchBounds.LastWheels,
            ["clearanceIncrease"] = RoverLaunchBounds.LastNativeMinX - RoverLaunchBounds.LastMinX,
        }.ToJsonString();
    }

    [AgentCommand("rover.telemetry", Summary = "Inspect the rover telemetry readings and the TELEM button's position.")]
    internal static string Telemetry()
    {
        RoverInstance? rover = RoverTelemetryHud.Displayed;
        var forces = RoverTelemetryHud.Forces;
        var wheels = new JsonArray();
        if (rover?.Latest is { Solved: true } snap && rover.Rig is { } rig)
        {
            for (int i = 0; i < snap.Wheels.Length; i++)
            {
                WheelReport w = snap.Wheels[i];
                wheels.Add(new JsonObject
                {
                    ["torque"] = Round(MathF.Abs(w.MotorTorque), 1),
                    ["limit"] = Round(w.MotorTorqueLimit, 1),
                    ["tread"] = Round(MathF.Abs(snap.SpinRate[i]) * rig.Wheels[i].Wheel.Radius, 3),
                    ["load"] = Round(w.Load, 1), ["soil"] = w.TouchingSoil, ["rock"] = w.TouchingRock,
                    ["airborne"] = RoverTelemetryHud.IsAirborne(snap, i),
                    ["suspensionTravel"] = RoverTelemetryHud.Visible && i < RoverTelemetryHud.TravelFractions.Length
                        && float.IsFinite(RoverTelemetryHud.TravelFractions[i]) ? Round(RoverTelemetryHud.TravelFractions[i], 4) : null,
                    ["position"] = RoverTelemetryHud.Visible && i < RoverTelemetryHud.MapCentres.Length
                        ? RoverTelemetryHud.PositionName(i) : null,
                });
            }
        }
        return new JsonObject
        {
            ["visible"] = RoverTelemetryHud.Visible,
            ["button"] = RoverControl.Showing != null && RoverHud.Drawn > 0
                ? new JsonArray(Round(RoverHud.TelemetryCentre.X, 1), Round(RoverHud.TelemetryCentre.Y, 1)) : null,
            ["vehicle"] = rover?.Vehicle.Id,
            ["hasForces"] = forces.Available,
            ["push"] = forces.Available ? Round(forces.Push, 1) : null,
            ["gravity"] = forces.Available ? Round(forces.Gravity, 1) : null,
            ["grounded"] = rover?.Latest is { Solved: true } sample ? sample.WheelsTouching : null,
            ["chassisContact"] = RoverTelemetryHud.ChassisContact,
            ["gradeLimit"] = RoverTelemetryHud.GradeLimit,
            ["size"] = new JsonArray(Round(RoverTelemetryHud.Size.X, 1), Round(RoverTelemetryHud.Size.Y, 1)),
            ["grip"] = RoverTelemetryHud.Visible
                ? new JsonArray(Round(RoverTelemetryHud.Grip.X, 1), Round(RoverTelemetryHud.Grip.Y, 1)) : null,
            ["dragX"] = RoverTelemetryHud.Visible ? Round(RoverTelemetryHud.Grip.X - 120, 1) : null,
            ["gripLeft"] = RoverTelemetryHud.Visible ? Round(RoverTelemetryHud.Grip.X - 80, 1) : null,
            ["scale"] = Round(RoverTelemetryHud.Scale, 3),
            ["resizeGrip"] = RoverTelemetryHud.Visible ? Point(RoverTelemetryHud.ResizeGrip) : null,
            ["resizeGrow"] = RoverTelemetryHud.Visible ? Point(RoverTelemetryHud.ResizeGrip + RoverTelemetryHud.Size * .33f) : null,
            ["resizeShrink"] = RoverTelemetryHud.Visible ? Point(RoverTelemetryHud.ResizeGrip - RoverTelemetryHud.Size * .4f) : null,
            ["limitsVisible"] = RoverTelemetryHud.Visible && RoverTelemetryHud.LimitsVisible,
            ["limits"] = RoverTelemetryHud.Visible ? Point(RoverTelemetryHud.LimitsCentre) : null,
            ["torqueLinked"] = RoverTelemetryHud.LimitsLinked,
            ["torqueLock"] = RoverTelemetryHud.Visible && RoverTelemetryHud.LimitsVisible ? Point(RoverTelemetryHud.TorqueLockCentre) : null,
            ["torqueCap"] = RoverTelemetryHud.Visible && RoverTelemetryHud.LimitsVisible ? Point(RoverTelemetryHud.TorqueCapCentre) : null,
            ["hoveredWheel"] = RoverTelemetryHud.HoveredWheel >= 0 ? RoverTelemetryHud.HoveredWheel : null,
            ["mapWheels"] = Points(RoverTelemetryHud.MapCentres),
            ["wheelTiles"] = Points(RoverTelemetryHud.TileCentres),
            ["wheelSettings"] = Points(RoverTelemetryHud.SettingsCentres),
            ["modeButtons"] = Points(RoverTelemetryHud.ModeCentres),
            ["steeringButtons"] = Points(RoverTelemetryHud.SteeringCentres),
            ["torqueTops"] = Points(RoverTelemetryHud.TorqueTops),
            ["torqueBottoms"] = Points(RoverTelemetryHud.TorqueBottoms),
            ["steeringRateTops"] = Points(RoverTelemetryHud.SteeringRateTops),
            ["steeringRateBottoms"] = Points(RoverTelemetryHud.SteeringRateBottoms),
            ["steeringRateMids"] = Points(RoverTelemetryHud.SteeringRateTops
                .Zip(RoverTelemetryHud.SteeringRateBottoms, (top, bottom) => (top + bottom) * .5f).ToArray()),
            ["modeChoices"] = Points(RoverTelemetryHud.ModeChoices),
            ["wheels"] = wheels,
        }.ToJsonString();

        static JsonArray Points(float2[] points) => new(points.Select(point =>
            float.IsFinite(point.X) && float.IsFinite(point.Y) ? (JsonNode?)Point(point) : null).ToArray());
    }

    private static JsonArray Point(float2 point) => new(Round(point.X, 1), Round(point.Y, 1));

    [AgentCommand("rover.wheelControls",
        Summary = "Inspect per-wheel settings and actual wheel responses, change one wheel, or open its stock part popup.",
        Params = ["id:string - rover id", "wheel:int - zero-based rig wheel index", "mode:string - Drive, Freespin or Locked",
            "torquePercent:number - 0 to 100", "steering:bool - enable the steering actuator",
            "steeringRatePercent:number - 0 to 100 percent of the steering actuator speed",
            "partMenu:string - open the wheel or motor popup", "inspectPart:string - read controls from the wheel or motor popup"])]
    internal static string WheelControlsCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        RoverInstance rover = RoverOf(vehicle);
        RoverRig rig = rover.Rig ?? throw new InvalidOperationException("the rover has no rig yet");
        int selected = (int)Number(p, "wheel", 0);
        if ((uint)selected >= (uint)rig.WheelCount) throw new ArgumentOutOfRangeException(nameof(selected));
        WheelControl setting = rover.GetWheelControl(selected);
        JsonElement options = p.RootElement;
        if (options.TryGetProperty("mode", out JsonElement mode))
        {
            if (!Enum.TryParse(mode.GetString(), true, out WheelMode value) || !Enum.IsDefined(value))
                throw new ArgumentException("mode must be Drive, Freespin or Locked");
            setting = setting with { Mode = value };
        }
        if (options.TryGetProperty("torquePercent", out JsonElement torque))
            setting = setting with { TorquePercent = Math.Clamp(torque.GetSingle(), 0, 100) };
        if (options.TryGetProperty("steeringRatePercent", out JsonElement rate))
            setting = setting with { SteeringRatePercent = Math.Clamp(rate.GetSingle(), 0, 100) };
        if (options.TryGetProperty("steering", out JsonElement steering))
            setting = setting with { Steering = steering.GetBoolean() };
        if (setting != rover.GetWheelControl(selected)) rover.SetWheelControl(selected, setting);

        string? menu = options.TryGetProperty("partMenu", out JsonElement pick) ? pick.GetString() : null;
        string? inspect = options.TryGetProperty("inspectPart", out JsonElement read) ? read.GetString() : menu;
        var controls = new JsonObject();
        if (menu != null)
        {
            ConsoleTrace.Enabled = true;
            SelectWheelPart(rover, vehicle, selected, menu).PartClicked = true;
        }
        if (inspect != null)
        {
            Part part = SelectWheelPart(rover, vehicle, selected, inspect);
            foreach (string name in new[] { "drive", "freespin", "locked", "torque", "steering", "stall-torque", "no-load-rpm", "maximum", "speed-change", "reset-motor" })
                controls[name] = TuningControlRect(WheelPartMenu.ControlId(part, name));
        }

        RoverSnapshot? snap = rover.Latest is { Solved: true } state ? state : null;
        var wheels = new JsonArray();
        int driven = 0;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            WheelControl current = rover.GetWheelControl(i);
            WheelMount mount = rig.Wheels[i];
            MotorSpec? motor = rover.GetEffectiveMotor(i);
            if (mount.Motor is not null && current.Mode == WheelMode.Drive && current.TorquePercent > 0) driven++;
            WheelReport w = snap?.Wheels[i] ?? default;
            wheels.Add(new JsonObject
            {
                ["mode"] = current.Mode.ToString(),
                ["torquePercent"] = Round(current.TorquePercent, 2),
                ["maxTorque"] = Round((motor?.StallTorque ?? 0) * current.TorquePercent / 100, 2),
                ["steering"] = current.Steering,
                ["steeringRatePercent"] = Round(current.SteeringRatePercent, 2),
                ["steerable"] = mount.SteerLimit > 0 && mount.SteerRate > 0,
                ["x"] = Round(mount.Hub.Y, 3), ["forward"] = Round(mount.Hub.Z, 3),
                ["powered"] = mount.Motor is not null,
                ["torque"] = snap == null ? null : Round(MathF.Abs(w.MotorTorque), 2),
                ["tread"] = snap == null ? null : Round(MathF.Abs(snap.SpinRate[i]) * mount.Wheel.Radius, 4),
                ["steer"] = snap == null ? null : Round(snap.Steer[i], 4),
            });
        }
        return new JsonObject
        {
            ["id"] = vehicle.Id, ["wheels"] = wheels, ["driven"] = driven, ["grounded"] = snap?.WheelsTouching,
            ["speed"] = snap == null ? null : Round(snap.ForwardSpeed, 3),
            ["driveMode"] = rover.DriveMode.ToString(), ["coasting"] = rover.Coasting, ["setSpeed"] = Round(rover.Keys.SetSpeed, 3),
            ["fallbacks"] = rover.Fallbacks, ["solverThrows"] = rover.SolverThrows,
            ["partControls"] = controls,
        }.ToJsonString();
    }

    [AgentCommand("rover.aidsHud", Summary = "Inspect the controlled rover's saved aids, current indicator colours and real HUD and Rover window click targets.")]
    internal static string AidsHudCommand()
    {
        ConsoleTrace.Enabled = true;
        var rover = RoverControl.Showing?.Rover;
        var buttons = new JsonArray();
        for (int i = 0; i < RoverHud.AidButtons.Length; i++)
        {
            var button = RoverHud.AidButtons[i];
            var flag = (DriveAids)(1 << i);
            buttons.Add(new JsonObject { ["centre"] = Point((button.Min + button.Max) * .5f), ["min"] = Point(button.Min),
                ["max"] = Point(button.Max), ["dot"] = Point(button.Dot), ["labelRight"] = Round(button.LabelRight, 2),
                ["width"] = Round(button.Max.X - button.Min.X, 2),
                ["dotInsetChars"] = Round((button.Dot.X - RoverHud.AidDotRadius - button.Min.X) / MathF.Max(.001f, RoverHud.AidPadding), 2),
                ["labelInsetChars"] = Round((button.Max.X - button.LabelRight) / MathF.Max(.001f, RoverHud.AidPadding), 2),
                ["gapChars"] = Round((button.LabelLeft - button.Dot.X - RoverHud.AidDotRadius) / MathF.Max(.001f, RoverHud.AidPadding), 2),
                ["level"] = button.Level, ["fill"] = button.Fill, ["dotColor"] = button.DotColor, ["enabled"] = (RoverHud.AidEffective & flag) != 0,
                ["active"] = (RoverHud.AidActive & flag) != 0 });
        }
        return new JsonObject
        {
            ["vehicle"] = rover?.Vehicle.Id, ["saved"] = rover == null ? null : (int)rover.Aids,
            ["effective"] = (int)RoverHud.AidEffective, ["active"] = (int)RoverHud.AidActive,
            ["stepActive"] = rover?.Latest is { } snap ? (int)snap.ActiveAids : null,
            ["buttons"] = buttons, ["pad"] = Round(RoverHud.AidPadding, 2), ["dotRadius"] = Round(RoverHud.AidDotRadius, 2),
            ["hudSize"] = Point(RoverHud.LastSize), ["resize"] = Point(RoverHud.ResizeGrip),
            ["menu"] = new JsonArray(LevelButtons("traction"), LevelButtons("steer"),
                TuningControlRect("ooo-rovers-core-rovers-aid-hold")),
        }.ToJsonString();
    }

    private static JsonArray LevelButtons(string name)
    {
        var buttons = new JsonArray();
        for (int i = 0; i <= AidSettings.MaxLevel; i++)
            buttons.Add(TuningControlRect($"ooo-rovers-core-rovers-aid-{name}-{i}"));
        return buttons;
    }

    [AgentCommand("rover.throttleMode", Summary = "Inspect or set the rover's Sticky/Car setting and read its HUD click targets.",
        Params = ["mode:string - optional Car or Sticky for test setup", "id:string - optional rover id"])]
    internal static string ThrottleModeCommand(string parameters)
    {
        using var p = Parse(parameters);
        ConsoleTrace.Enabled = true;
        RoverInstance? rover = RoverControl.Showing?.Rover;
        if (p.RootElement.TryGetProperty("mode", out var option))
        {
            if (!Enum.TryParse(option.GetString(), true, out DriveMode mode) || !Enum.IsDefined(mode))
                throw new ArgumentException("mode must be Car or Sticky");
            rover = RoverOf(FindVehicle(p));
            rover.DriveMode = mode;
        }
        return new JsonObject
        {
            ["mode"] = rover?.DriveMode.ToString(), ["coasting"] = rover?.Coasting,
            ["hud"] = rover != null && RoverHud.Drawn > 0 ? Point(RoverHud.DriveModeCentre) : null,
            ["power"] = rover != null && RoverHud.Drawn > 0 ? Point(RoverHud.PowerCentre) : null,
            ["modePowerDelta"] = rover != null && RoverHud.Drawn > 0 ? Point(RoverHud.DriveModeCentre - RoverHud.PowerCentre) : null,
            ["sticky"] = TuningControlRect(RoverWindow.DriveModeId + "-0"),
            ["car"] = TuningControlRect(RoverWindow.DriveModeId + "-1"),
        }.ToJsonString();
    }

    private static Part SelectWheelPart(RoverInstance rover, Vehicle vehicle, int wheel, string kind)
    {
        RigLayout layout = rover.RigLayout ?? throw new InvalidOperationException("the rover has no rig layout yet");
        int part = kind switch
        {
            "wheel" => layout.WheelParts[wheel],
            "motor" => layout.MotorParts[wheel],
            _ => throw new ArgumentException("part type must be wheel or motor"),
        };
        if (part < 0) throw new ArgumentException("this wheel has no motor");
        return vehicle.Parts.Parts[part];
    }

    private static JsonArray? TuningControlRect(string id)
    {
        if (!ConsoleTrace.Controls.TryGetValue(id, out var rect) || !rect.Visible || rect.Frame != ImGui.GetFrameCount())
            return null;
        float2 origin = ImGui.GetMainViewport().Pos;
        return new JsonArray(Round((rect.Min.X + rect.Max.X) * .5f - origin.X, 1),
            Round((rect.Min.Y + rect.Max.Y) * .5f - origin.Y, 1), Round(rect.Min.X - origin.X, 1),
            Round(rect.Max.X - origin.X, 1));
    }

    [AgentCommand("rover.physicsTuning", Summary = "Inspect the live rover tuning window, its controls, or select or leave its tab in the rover window.",
        Params = ["toggle:bool - select or leave the Physics Tuning tab"])]
    internal static string PhysicsTuning(string parameters)
    {
        using var json = Parse(parameters);
        if (Flag(json, "toggle")) RoverWindow.ToggleTuning();
        ConsoleTrace.Enabled = true;
        var values = RoverTuningWindow.Values;
        return new JsonObject
        {
            ["visible"] = RoverTuningWindow.Visible,
            ["profile"] = RoverTuningWindow.Selected,
            ["values"] = TuningValues(values),
            ["speedGrip"] = TuningControl(RoverTuningWindow.SpeedGripId),
            ["resetSpeedGrip"] = TuningControl(RoverTuningWindow.ResetSpeedGripId),
            ["earth"] = TuningControl(RoverTuningWindow.ProfileId + "-0"),
            ["moon"] = TuningControl(RoverTuningWindow.ProfileId + "-1"),
            ["mars"] = TuningControl(RoverTuningWindow.ProfileId + "-2"),
            ["grip"] = TuningControl(RoverTuningWindow.GripId),
            ["response"] = TuningControl(RoverTuningWindow.ResponseId),
            ["steering"] = TuningControl(RoverTuningWindow.SteeringId),
            ["reset"] = TuningControl(RoverTuningWindow.ResetId),
        }.ToJsonString();
    }

    private static JsonObject TuningValues(RoverTuning values) => new()
    {
        ["grip"] = Round(values.LateralGrip, 3),
        ["speedGrip"] = Round(values.SpeedGrip, 3),
        ["response"] = Round(values.LateralResponse, 3),
        ["steering"] = Round(values.SteeringAtSpeed, 3),
    };

    private static JsonArray? TuningControl(string id)
    {
        if (!RoverTuningWindow.Visible || !ConsoleTrace.Controls.TryGetValue(id, out var r)
            || !r.Visible || r.Frame != RoverTuningWindow.FrameDrawn) return null;

        var origin = ImGui.GetMainViewport().Pos;
        float x = r.Min.X - origin.X, y = (r.Min.Y + r.Max.Y) * 0.5f - origin.Y, width = r.Max.X - r.Min.X;
        return new JsonArray(Round(x + width * 0.5f, 1), Round(y, 1),
            Round(x + width * 0.12f, 1), Round(x + width * 0.86f, 1));
    }

    [AgentCommand("rover.state",
        Summary = "Rovers: readiness, faults, the physics hook's time (microseconds per call), and per rover its parts and rig, whether near "
            + "ground, microseconds per step (ground, obstacles, solver, whole step), steps solved and left to the game, speed, and per "
            + "wheel load, slip, sinkage and contact.",
        Params = ["reset:bool - zero the hook's and the rovers' timings first", "parts:bool - list every part as written down for the rig",
            "id:string - only this vehicle's rover"])]
    internal static string State(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        RoverRegistry? registry = RoverSystem.Registry;
        if (Flag(p, "reset"))
        {
            SimulateHook.Reset();
            if (registry != null)
                foreach (RoverInstance rover in registry.Rovers) ResetTimes(rover);
        }
        var rovers = new JsonArray();
        if (registry != null)
        {
            string? only = p.RootElement.TryGetProperty("id", out JsonElement idEl) ? idEl.GetString() : null;
            foreach (RoverInstance rover in registry.Rovers)
                if (only == null || rover.Vehicle.Id == only) rovers.Add(RoverState(rover, Flag(p, "parts")));
        }
        var faults = new JsonArray();
        foreach (string problem in RoverSystem.PartProblems) faults.Add(problem);
        if (GameAccess.Problem != null) faults.Add(GameAccess.Problem);
        if (RoverPatches.LastRefreshFault != null) faults.Add($"refresh ({RoverPatches.RefreshFaults}x): {RoverPatches.LastRefreshFault}");
        if (SimulateHook.Faults > 0) faults.Add($"physics hook faults: {SimulateHook.Faults}");
        if (registry?.LastScanFault is { } scan) faults.Add($"part tree not read ({registry.ScanFaults}x): {scan}");
        if (RoverPatches.MarkersProblem is { } markers) faults.Add(markers);
        if (registry != null)
            foreach (RoverInstance rover in registry.Rovers)
                foreach (JsonNode? problem in RoverProblems(rover))
                    faults.Add($"{rover.Vehicle.Id}: {problem}");
        return new JsonObject
        {
            ["ready"] = registry != null && RoverPatches.IsApplied,
            ["boulderNotices"] = RoverControl.BoulderNotices,
            // The whole process's managed allocations so far, bytes: compare over a run with and without rovers driving.
            ["processAllocatedBytes"] = GC.GetTotalAllocatedBytes(false),
            ["jointsRestored"] = RoverSaves.JointsRestored,
            ["faults"] = faults,
            ["partTypes"] = registry?.Parts.Count,
            ["spacing"] = registry?.Spacing,
            ["scans"] = registry?.Scans,
            ["shapesVersion"] = GameAccess.HasShapesVersion,
            ["hook"] = new JsonObject
            {
                ["calls"] = SimulateHook.Calls,
                ["callsWithRovers"] = SimulateHook.CallsWithRovers,
                ["roverSteps"] = SimulateHook.RoverSteps,
                ["nearGroundSteps"] = SimulateHook.NearGroundSteps,
                ["lastMicros"] = Round(SimulateHook.LastMicros, 2),
                ["meanMicros"] = Round(SimulateHook.MeanMicros, 2),
                ["maxMicros"] = Round(SimulateHook.MaxMicros, 2),
                ["allocatedBytes"] = SimulateHook.AllocatedBytes,
                ["frameAllocatedBytes"] = RoverPatches.FrameAllocatedBytes,
                ["contactStepsAsked"] = SimulateHook.ContactStepsAsked,
            },
            ["count"] = rovers.Count,
            ["rovers"] = rovers,
        }.ToJsonString();
    }

    [AgentCommand("rover.probe",
        Summary = "Runs one rover's ground and obstacle search now and returns the patch heights around the craft, how they compare with "
            + "the terrain function between grid points and with the game's own contact ground, the obstacles with kind, distance, size "
            + "and clutter id, and the game's nearest clutter for comparison. Optionally draws markers at the sampled points.",
        Params = ["id:string - vehicle id (default: the controlled one)", "spacing:number - height grid spacing in metres, for every rover from now on",
            "markers:bool - draw the sampled heights (cyan) and the game's contact ground (red) as small spheres; false clears them",
            "heights:bool - include the whole height grid",
            "reach:number - extra metres around each wheel to look for obstacles, for this probe only (default 0)",
            "anchorDistance:number - lay the rover's map this many metres West of it first (heights far from the map's anchor)",
            "offsetEast:number - take the rover as if this many metres East (this probe only)", "offsetNorth:number - metres North",
            "offsetUp:number - metres up", "speed:number - take the rover as moving East at this speed, m/s (this probe only)",
            "repeat:number - run the check this many times and report its mean time (default 1)"])]
    internal static string Probe(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        RoverRegistry registry = RoverSystem.Registry ?? throw new InvalidOperationException("rovers are not running");
        Vehicle vehicle = FindVehicle(p);
        if (p.RootElement.TryGetProperty("spacing", out JsonElement s) && s.ValueKind == JsonValueKind.Number)
        {
            float spacing = s.GetSingle();
            if (!(spacing >= 0.05f && spacing <= 4)) throw new ArgumentException("spacing must be 0.05 to 4 m");
            registry.SetSpacing(spacing);
        }
        RoverInstance rover = registry.Find(vehicle) ?? throw new ArgumentException($"{vehicle.Id} has no rover wheels");
        VehicleUpdateState state = rover.UpdateState ?? throw new InvalidOperationException($"{vehicle.Id} is in no physics bubble yet");
        ConstraintSim sim = state.Bubble?.ConstraintSim ?? throw new InvalidOperationException($"{vehicle.Id}'s bubble has no contact simulation yet");
        if (state.Origin.Parent is not Celestial body) throw new InvalidOperationException($"{vehicle.Id} is not near a body");

        bool fixedFrame0 = state.Origin.BubFrame == BubbleFrame.Ccf;
        Vec3d here = ToCcf(state, sim.Simulation.Bodies[state.BepuHandles.Body].Pose.Position, fixedFrame0, body);
        Vec3d upHere = here.Normalized(), eastHere = Vec3d.Cross(new Vec3d(0, 0, 1), upHere).Normalized(), northHere = Vec3d.Cross(upHere, eastHere);
        if (Number(p, "anchorDistance", 0) is var back and > 0)
        {
            if (back > 990) throw new ArgumentException("anchorDistance must stay within the 1 km the map is kept for");
            rover.Tiles.AnchorFrom(rover.Tiles, here - eastHere * back);
        }
        Vec3d offset = eastHere * Number(p, "offsetEast", 0) + northHere * Number(p, "offsetNorth", 0) + upHere * Number(p, "offsetUp", 0);
        // A rover taken as if elsewhere reads maps of its own, so its real map stays as it was.
        GroundMaps? ownMaps = offset != default ? rover.SwapGround(new GroundMaps(rover.Ground.Spacing)) : null;
        try
        {
            return ProbeAt(p, vehicle, rover, state, sim, body, offset);
        }
        finally
        {
            if (ownMaps != null) rover.SwapGround(ownMaps);
        }
    }

    private static string ProbeAt(JsonDocument p, Vehicle vehicle, RoverInstance rover, VehicleUpdateState state, ConstraintSim sim, Celestial body,
        Vec3d offset)
    {
        Vec3d upHere = ToCcf(state, sim.Simulation.Bodies[state.BepuHandles.Body].Pose.Position, state.Origin.BubFrame == BubbleFrame.Ccf, body)
            .Normalized();
        Vec3d eastHere = Vec3d.Cross(new Vec3d(0, 0, 1), upHere).Normalized();
        rover.ProbeReach = (float)Math.Clamp(Number(p, "reach", 0), 0, 20);
        rover.ProbeOffsetCcf = offset;
        rover.ProbeVelocityCcf = p.RootElement.TryGetProperty("speed", out JsonElement sp0) ? eastHere * sp0.GetDouble() : null;
        int repeat = (int)Math.Clamp(Number(p, "repeat", 1), 1, 100_000);
        long far0 = rover.SkippedFar, above0 = rover.SkippedAboveTerrain, floor0 = rover.OnFloor, sensed0 = rover.Sensed;
        bool near = false;
        double checkMicros = 0;
        try
        {
            for (int i = 0; i < repeat; i++)
            {
                near = rover.Sense(sim, state, 1.0 / 60, evenOnRails: true);
                checkMicros += rover.LastCheckMicros;
            }
        }
        finally
        {
            rover.ProbeReach = 0;
            rover.ProbeOffsetCcf = default;
            rover.ProbeVelocityCcf = null;
        }
        var check = new JsonObject
        {
            ["repeat"] = repeat,
            ["meanMicros"] = Round(checkMicros / repeat, 3),
            ["skippedFar"] = rover.SkippedFar - far0,
            ["skippedAboveTerrain"] = rover.SkippedAboveTerrain - above0,
            ["onFloor"] = rover.OnFloor - floor0,
            ["sensed"] = rover.Sensed - sensed0,
        };
        if (rover.LastFault != null && rover.Faults > 0 && rover.Sensed == sensed0 && check["skippedFar"]!.GetValue<long>() == 0
            && check["skippedAboveTerrain"]!.GetValue<long>() == 0) throw new InvalidOperationException("probe failed: " + rover.LastFault);
        HeightTiles tiles = rover.Tiles;
        GroundPatch patch = rover.Patch;
        BodyReference bodyRef = sim.Simulation.Bodies[state.BepuHandles.Body];
        Vector3 roverPhys = bodyRef.Pose.Position;
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;

        // The patch's grid in map metres, from its origin (in the solver frame, relative to the rover).
        float sp = patch.Spacing;
        Vector3 originRel = patch.Origin;
        var heights = new JsonArray();
        var compare = new Comparison();
        var markers = new List<double3>();
        var colours = new List<float4>();
        bool wantMarkers = Flag(p, "markers"), wantHeights = Flag(p, "heights");
        Span<float> grid = patch.Heights;
        for (int r = 0; r < patch.Rows; r++)
        {
            var row = new JsonArray();
            for (int c = 0; c < patch.Columns; c++)
            {
                Vector3 pointRel = originRel + patch.East * (c * sp) + patch.North * (r * sp) + patch.Up * grid[c + r * patch.Columns];
                Vec3d pointCcf = ToCcf(state, roverPhys + pointRel, fixedFrame, body);
                tiles.ToMap(pointCcf, out double mx, out double my, out double mz);
                double? contact = ContactHeight(sim, state, tiles, mx, my, mz, fixedFrame, body);
                if (contact is { } ch) compare.GridVsContact.Add(mz - ch);
                {
                    // What a plain sample along the ray from the body's centre would have given here.
                    Vec3d dir = (tiles.Anchor + tiles.East * mx + tiles.North * my).Normalized();
                    compare.RadialVsGrid.Add(Vec3d.Dot(dir * new CelestialRadius(body).RadiusAt(dir) - tiles.Anchor, tiles.Up) - mz);
                }
                if (wantHeights) row.Add(Math.Round(mz, 4));
                if (wantMarkers)
                {
                    markers.Add(ToDouble3(pointCcf));
                    colours.Add(new float4(0, 1, 1, 1));
                    if (contact is { } h)
                    {
                        markers.Add(ToDouble3(tiles.Anchor + tiles.East * mx + tiles.North * my + tiles.Up * h));
                        colours.Add(new float4(1, 0, 0, 1));
                    }
                }
                // Cell centres: where bilinear heights stray furthest from the terrain function.
                if (r + 1 < patch.Rows && c + 1 < patch.Columns)
                {
                    float bilinear = 0.25f * (grid[c + r * patch.Columns] + grid[c + 1 + r * patch.Columns] + grid[c + (r + 1) * patch.Columns]
                        + grid[c + 1 + (r + 1) * patch.Columns]);
                    Vector3 centreRel = originRel + patch.East * ((c + 0.5f) * sp) + patch.North * ((r + 0.5f) * sp) + patch.Up * bilinear;
                    tiles.ToMap(ToCcf(state, roverPhys + centreRel, fixedFrame, body), out double cx, out double cy, out double cz);
                    double truth = tiles.SampleAt(cx, cy, new CelestialRadius(body));
                    compare.CentreVsFunction.Add(cz - truth);
                    if (ContactHeight(sim, state, tiles, cx, cy, truth, fixedFrame, body) is { } cc)
                    {
                        compare.CentreVsContact.Add(cz - cc);
                        compare.ContactVsFunction.Add(cc - truth);
                    }
                }
            }
            if (wantHeights) heights.Add(row);
        }
        if (p.RootElement.TryGetProperty("markers", out _))
        {
            if (wantMarkers) ProbeMarkers.Set(body, [.. markers], [.. colours], Math.Clamp(sp * 0.12f, 0.015f, 0.05f));
            else ProbeMarkers.Clear();
        }

        Vec3d roverCcf = ToCcf(state, roverPhys, fixedFrame, body);
        tiles.ToMap(roverCcf, out double rx, out double ry, out double rz);
        var result = new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["body"] = body.Id,
            ["nearGround"] = near,
            ["onRails"] = state.GetReadOnlyProps().Situation.IsOnRails(),
            ["lowestWheelClearance"] = Round(rover.LowestWheelClearance, 3),
            ["check"] = check,
            ["wheels"] = WheelClearances(sim, state, rover, tiles, fixedFrame, body, out double wheelsVsContact),
            ["wheelsVsContactMaxAbs"] = Round(wheelsVsContact, 4),
            ["groundMicros"] = Round(rover.GroundMicros, 1),
            ["obstacleMicros"] = Round(rover.ObstacleMicros, 1),
            ["map"] = new JsonObject
            {
                ["anchorVersion"] = tiles.AnchorVersion,
                ["roverEast"] = Round(rx, 3), ["roverNorth"] = Round(ry, 3), ["roverUp"] = Round(rz, 3),
                ["mapX"] = Round(tiles.MapX, 3), ["mapY"] = Round(tiles.MapY, 3),
                ["tiles"] = tiles.TileCount, ["sampledNow"] = tiles.SampledNow, ["sampledAhead"] = tiles.SampledAhead,
                ["badSamples"] = tiles.BadSamples, ["clipped"] = tiles.LastPatchClipped, ["oversize"] = tiles.LastPatchOversize,
                ["samplesPerPoint"] = tiles.TotalPoints == 0 ? null : Math.Round((double)tiles.TotalSamples / tiles.TotalPoints, 4),
                ["distanceFromAnchor"] = Round(tiles.DistanceFromAnchor(roverCcf), 2),
                ["mapMoves"] = rover.Ground.Switches, ["forcedMapMoves"] = rover.Ground.ForcedSwitches,
            },
            ["patch"] = new JsonObject
            {
                ["spacing"] = sp, ["columns"] = patch.Columns, ["rows"] = patch.Rows,
                ["mapOrigin"] = new JsonArray(Round(patch.MapOrigin.X, 3), Round(patch.MapOrigin.Y, 3)),
                ["heights"] = wantHeights ? heights : null,
            },
            ["compare"] = compare.ToJson(),
            ["contactGround"] = state.BepuHandles.Terrain.HasValue,
            ["markers"] = ProbeMarkers.Count,
            ["obstacles"] = Obstacles(rover, tiles, state, fixedFrame, body),
            ["sources"] = Sources(rover),
            ["gather"] = GatherCounts(rover.Gather),
            ["clutter"] = NearestClutter(sim, state, roverCcf, rover, tiles, roverPhys, fixedFrame, body),
        };
        return result.ToJsonString();
    }

    [AgentCommand("rover.stopAll", Summary = "Every rover's set speed to zero, as the OutOfOptions window's \"Stop All Rovers\" does.")]
    internal static string StopAll()
    {
        RoverControl.StopAll();
        return "{\"stopped\":true}";
    }

    [AgentCommand("rover.debugViews",
        Summary = "Collision debug views for wheel tests: the game's physics terrain mesh and boulder collision meshes, and our layer over "
            + "the controlled rover (its wheels' height grid cyan, contact points red or magenta on rock, normals yellow). Reports what is on.",
        Params = ["on:bool - on (default) or off"])]
    internal static string DebugViewsCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        bool on = !p.RootElement.TryGetProperty("on", out JsonElement e) || e.ValueKind != JsonValueKind.False;
        return DebugViews.Set(on).ToJsonString();
    }

    [AgentCommand("rover.softWheels",
        Summary = "Prototype (Task 9c): soft wheels drawn flattened where they touch the ground, with the game's part dents. Off by default. "
            + "Reports frames with dents, dents added, the largest give last frame (mm) and the main-thread cost of the hook.",
        Params = ["on:bool - on or off (absent: unchanged)", "reset:bool - zero the counters"])]
    internal static string SoftWheelsCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        if (p.RootElement.TryGetProperty("on", out JsonElement e)) SoftWheelLooks.On = e.ValueKind == JsonValueKind.True;
        if (p.RootElement.TryGetProperty("reset", out JsonElement r) && r.ValueKind == JsonValueKind.True) SoftWheelLooks.Reset();
        return JsonSerializer.Serialize(SoftWheelLooks.State());
    }

    [AgentCommand("rover.pieces",
        Summary = "The rovers (craft with wheels) whose vehicle id starts with a prefix, as a craft breaks into pieces named after it: id, parts, wheels, "
            + "whether it has a rover core, and the id of the piece with a core and the most parts (withCore), or null.",
        Params = ["prefix:string! - start of the vehicle id, e.g. the id the craft had before it broke"])]
    internal static string Pieces(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        string prefix = p.RootElement.TryGetProperty("prefix", out JsonElement e) ? e.GetString() ?? "" : "";
        var list = new JsonArray();
        string? best = null;
        int bestParts = -1;
        if (RoverSystem.Registry is { } registry)
            foreach (RoverInstance rover in registry.Rovers)
            {
                if (rover.Vehicle.IsDisposed || !rover.Vehicle.Id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int parts = rover.Vehicle.Parts.Parts.Length;
                bool core = rover.Layout.Core >= 0;
                list.Add(new JsonObject { ["id"] = rover.Vehicle.Id, ["parts"] = parts, ["wheels"] = rover.Layout.Wheels.Length, ["core"] = core });
                if (core && parts > bestParts) { best = rover.Vehicle.Id; bestParts = parts; }
            }
        return new JsonObject { ["withCore"] = best, ["pieces"] = list, ["count"] = list.Count }.ToJsonString();
    }

    [AgentCommand("rover.key",
        Summary = "Send a movement key through Program.OnKey so a test exercises KSA's UI capture and key dispatch.",
        Params = ["key:string! - W, A, S, D, J, L or LeftShift", "down:bool! - press or release", "shift:bool - Shift modifier on this event"])]
    internal static string MovementKey(string parameters)
    {
        using var p = Parse(parameters);
        var key = p.RootElement.GetProperty("key").GetString() switch
        {
            "W" => GlfwKey.W, "A" => GlfwKey.A, "S" => GlfwKey.S, "D" => GlfwKey.D,
            "J" => GlfwKey.J, "L" => GlfwKey.L, "LeftShift" => GlfwKey.LeftShift,
            _ => throw new ArgumentException("Use W, A, S, D, J, L or LeftShift."),
        };
        bool down = p.RootElement.GetProperty("down").GetBoolean();
        var mods = Flag(p, "shift") ? GlfwModifier.Shift : default;
        Program.Instance.OnKey(Program.GetWindow(), key, 0, down ? GlfwKeyAction.Press : GlfwKeyAction.Release, mods);
        return new JsonObject
        {
            ["captured"] = ImGui.GetIO().WantCaptureKeyboard,
            ["typing"] = ImGui.GetIO().WantTextInput,
            ["held"] = KeyHooks.Held.ToString(),
        }.ToJsonString();
    }

    [AgentCommand("rover.motorSettings",
        Summary = "Set or inspect motor boost and governor settings on all motors or a selected wheel's actual motor.",
        Params = ["id:string! - vehicle id", "wheel:int - optional zero-based wheel index", "maxSpeed:number - m/s",
            "speedChange:number - m/s per second", "torqueScale:number - 1 to 5 times rated", "rpmScale:number - 1 to 3 times rated",
            "stallTorque:number - selected motor only, N m", "noLoadRpm:number - selected motor only, RPM", "reset:bool - back to the parts' own"])]
    internal static string MotorSettingsCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        RoverInstance rover = RoverOf(FindVehicle(p));
        bool reset = Flag(p, "reset");
        float? Num(string name) => reset ? float.NaN : p.RootElement.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.Number ? e.GetSingle() : null;
        float? maxSpeed = Num("maxSpeed"), rate = Num("speedChange"), torqueScale = Num("torqueScale"), rpmScale = Num("rpmScale");
        RoverRig rig = rover.Rig ?? throw new InvalidOperationException("The rover has no rig.");
        if (p.RootElement.TryGetProperty("wheel", out var w))
        {
            int i = w.GetInt32();
            if (rover.MotorPart(i) is not { } part || rig.Wheels[i].Motor is not { } rated)
                throw new InvalidOperationException("No motor on that wheel.");
            float? stall = Num("stallTorque") ?? torqueScale * rated.StallTorque;
            float? rpm = Num("noLoadRpm") ?? rpmScale * rated.NoLoadSpeed * MotorSpec.RpmPerRadSecond;
            if (reset) MotorSettings.Reset(part);
            else if (maxSpeed.HasValue || rate.HasValue || stall.HasValue || rpm.HasValue)
                MotorSettings.Set(part, maxSpeed / rig.Wheels[i].Wheel.Radius, rate, stall, rpm / MotorSpec.RpmPerRadSecond);
        }
        else if (maxSpeed.HasValue || rate.HasValue || torqueScale.HasValue || rpmScale.HasValue)
            rover.SetMotorSettings(maxSpeed, rate, torqueScale, rpmScale);
        var motors = new JsonArray();
        for (int i = 0; i < rig.WheelCount; i++)
        {
            MotorSpec? rated = rig.Wheels[i].Motor;
            MotorSpec? effective = rover.GetEffectiveMotor(i);
            if (rated == null || effective == null || rover.MotorPart(i) is not { } part) { motors.Add((JsonNode?)null); continue; }
            motors.Add(MotorDetails(part, rated, rig.Wheels[i].Wheel.Radius));
        }
        return new JsonObject { ["topSpeed"] = Round(rover.TopSpeed, 3), ["speedChange"] = Round(rover.SpeedChange, 3),
            ["setSpeed"] = Round(rover.Keys.SetSpeed, 3), ["motors"] = motors }.ToJsonString();
    }

    private static JsonObject MotorDetails(Part part, MotorSpec rated, float radius)
    {
        var settings = MotorSettings.Of(part) ?? new();
        var effective = settings.Effective(rated);
        return new JsonObject
        {
            ["partId"] = part.InstanceId, ["stallTorque"] = Round(effective.StallTorque, 3),
            ["noLoadRpm"] = Round(effective.NoLoadSpeed * MotorSpec.RpmPerRadSecond, 3), ["peakPower"] = Round(effective.PeakPower, 3),
            ["ratedTorque"] = Round(rated.StallTorque, 3), ["ratedRpm"] = Round(rated.NoLoadSpeed * MotorSpec.RpmPerRadSecond, 3),
            ["torqueScale"] = Round(effective.StallTorque / rated.StallTorque, 3), ["rpmScale"] = Round(effective.NoLoadSpeed / rated.NoLoadSpeed, 3),
            ["cruise"] = Round(settings.Top(effective, radius), 3), ["speedChange"] = Round(effective.SpeedChange, 3),
            ["default"] = settings.IsDefault,
        };
    }

    [AgentCommand("rover.window",
        Summary = "The rover window: show or hide it, load a ready-made rover into the open editor, put motor settings on the editor's craft; "
            + "returns whether it is open, the ready-made rovers, the editor craft's setup lines, the boulder collision setting and the last message.",
        Params = ["open:bool - show or hide", "page:string - Build, Drive, Motors, Status, World, Physics tuning, Visual effects or Misc", "load:string - a ready-made rover to load in the editor",
            "undo:bool - undo the last native editor edit",
            "steer:string - flight: what A and D do for the controlled rover (Steer, Crab, Spin)", "aids:int - flight: driver aid flags (1 traction, 2 steering, 4 downhill)",
            "tractionLevel:int - 0 to 3", "steeringLevel:int - 0 to 3",
            "collisionsOn:bool - as the Boulders section's button: boulder collisions on and the game's settings saved", "maxSpeed:number - editor: on all motors, m/s",
            "speedChange:number - editor: on all motors, m/s per second"])]
    internal static string WindowCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        JsonElement root = p.RootElement;
        if (root.TryGetProperty("open", out JsonElement o)) RoverWindow.Visible = o.ValueKind == JsonValueKind.True;
        if (root.TryGetProperty("page", out JsonElement pg) && pg.GetString() is { } page && !RoverWindow.Select(page))
            throw new ArgumentException($"Unknown OutOfOptions page: {page}");
        if (root.TryGetProperty("load", out JsonElement l) && l.GetString() is { } name) RoverWindow.LoadReadyMade(name);
        if (Flag(p, "undo") && Program.Editor?.Undo() != true) throw new InvalidOperationException("Cannot undo the last editor edit.");
        if (root.TryGetProperty("collisionsOn", out JsonElement co) && co.ValueKind == JsonValueKind.True) RoverWindow.TurnCollisionsOn();
        // In flight, for the controlled rover, as the window's Steering and aids section.
        if (RoverControl.Current?.Rover is { } flying)
        {
            if (root.TryGetProperty("steer", out JsonElement st) && Enum.TryParse(st.GetString(), true, out SteerKeys mode)) flying.SteerKeys = mode;
            if (root.TryGetProperty("aids", out JsonElement ai)) flying.Assists = AidSettings.FromFlags((DriveAids)ai.GetInt32());
            if (root.TryGetProperty("tractionLevel", out var trac)) flying.Assists = flying.Assists.WithLevel(DriveAids.TractionLimit, trac.GetInt32());
            if (root.TryGetProperty("steeringLevel", out var steerLevel)) flying.Assists = flying.Assists.WithLevel(DriveAids.SteeringLimit, steerLevel.GetInt32());
        }
        if (root.TryGetProperty("maxSpeed", out JsonElement m) && Program.Editor?.EditingSpace.Parts is { } tree)
            RoverWindow.SetEditorMotors(tree, m.GetSingle(), root.TryGetProperty("speedChange", out JsonElement c) ? c.GetSingle() : float.NaN);
        var setup = new JsonArray();
        int wheels = 0, driven = 0;
        if (Program.EditorFlag) foreach (string line in RoverWindow.EditorSetup(out wheels, out driven)) setup.Add(line);
        var ready = new JsonArray();
        foreach (string n in RoverWindow.ReadyMade()) ready.Add(n);
        var notOffered = new JsonObject();
        foreach (var (n, why) in RoverWindow.NotOffered()) notOffered[n] = why;
        ConsoleTrace.Enabled = true;
        var sections = new JsonObject();
        var sectionChoices = new JsonObject();
        for (int i = 0; i < RoverWindow.Sections.Count; i++)
        {
            sections[RoverWindow.Sections[i]] = TuningControlRect(RoverWindow.SectionId(i));
            sectionChoices[RoverWindow.Sections[i]] = TuningControlRect(RoverWindow.PickerChoiceId(i));
        }
        return new JsonObject
        {
            ["open"] = RoverWindow.Visible, ["readyMade"] = ready, ["notOffered"] = notOffered, ["setup"] = setup, ["wheels"] = wheels, ["driven"] = driven,
            ["collisions"] = GameSettings.Current.Simulation.GroundClutterCollisions, ["message"] = RoverWindow.Message,
            ["saves"] = RoverSaves.Status,
            ["page"] = RoverWindow.Selected, ["railVisible"] = RoverWindow.RailVisible,
            ["width"] = RoverWindow.Width, ["pageWidth"] = RoverWindow.PageWidth,
            ["position"] = Point(RoverWindow.Position), ["size"] = Point(RoverWindow.Size), ["bottomRight"] = Point(RoverWindow.Position + RoverWindow.Size),
            ["navButton"] = TuningControlRect(RoverWindow.NavId), ["sectionPicker"] = TuningControlRect(RoverWindow.PickerId),
            ["sections"] = sections, ["sectionChoices"] = sectionChoices,
            ["tuningTab"] = TuningControlRect(RoverWindow.TuningId), ["roversTab"] = TuningControlRect(RoverWindow.RoversId),
            ["stopAllButton"] = TuningControlRect(RoverWindow.StopId), ["resetHudButton"] = TuningControlRect(RoverWindow.ResetHudId),
        }.ToJsonString();
    }

    [AgentCommand("rover.charge",
        Summary = "Sets every battery of a vehicle to a share of its capacity (out-of-power tests); returns the charge as the rover sees it.",
        Params = ["id:string - vehicle id (default: controlled)", "fraction:number - 0 to 1"])]
    internal static string ChargeCommand(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        float fraction = Math.Clamp(p.RootElement.TryGetProperty("fraction", out JsonElement f) ? f.GetSingle() : 1, 0, 1);
        PartTree tree = vehicle.Parts;
        var states = HarmonyLib.AccessTools.Field(tree.Batteries.GetType(), "_states")?.GetValue(tree.Batteries) as List<BatteryState>
            ?? throw new InvalidOperationException("the game's battery states were not found");
        ReadOnlySpan<Battery> modules = tree.Batteries.Modules;
        for (int i = 0; i < modules.Length && i < states.Count; i++)
            states[i] = states[i] with { Charge = new Joules((float)(modules[i].MaximumCapacity.Value() * fraction)) };
        RoverInstance? rover = RoverSystem.Registry?.Find(vehicle);
        return new JsonObject
        {
            ["batteries"] = Math.Min(modules.Length, states.Count),
            ["out"] = rover != null && RoverControl.PowerOfRover(rover) is { Out: true },
        }.ToJsonString();
    }

    [AgentCommand("rover.clear", Summary = "Removes every rover except the given ids (no explosion), so a scenario starts with only its own rovers. Returns the ids removed.",
        Params = ["keep:array - vehicle ids to keep"])]
    internal static IEnumerator<object?> Clear(string parameters)
    {
        var keep = new HashSet<string>();
        using (JsonDocument p = Parse(parameters))
            if (p.RootElement.TryGetProperty("keep", out JsonElement k) && k.ValueKind == JsonValueKind.Array)
                foreach (JsonElement e in k.EnumerateArray()) keep.Add(e.GetString() ?? "");
        var removed = new List<string>();
        if (RoverSystem.Registry is { } registry)
            foreach (RoverInstance rover in registry.Rovers)
                if (!rover.Vehicle.IsDisposed && !keep.Contains(rover.Vehicle.Id))
                {
                    removed.Add(rover.Vehicle.Id);
                    InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = rover.Vehicle, Recovered = false });
                }
        // The game applies its queue at the start of the next frame.
        yield return null;
        yield return null;
    }

    [AgentCommand("rover.hudReset", Summary = "Puts the drive HUD back in its default place and saves it, as the OutOfOptions window button does.")]
    internal static string HudReset()
    {
        RoverHud.ResetPlace();
        return new JsonObject { ["settings"] = RoverHud.SettingsPath, ["place"] = "default: bottom edge, right of the navball" }.ToJsonString();
    }

    [AgentCommand("rover.findBoulder",
        Summary = "The game's boulders (clutter with collision) loaded around a vehicle, nearest first, with their size and latitude and "
            + "longitude, and a spot beside the nearest one of at least minSize to land a test craft on (for vehicle.land).",
        Params = ["id:string - vehicle id (default: the controlled one)", "reach:number - metres around the vehicle (default 400)",
            "minSize:number - smallest boulder, largest side in metres (default 0.5)", "maxSize:number - largest boulder (default: any)", "gap:number - metres between the boulder's side and the spot (default 3)"])]
    internal static string FindBoulder(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        double reach = Number(p, "reach", 400), minSize = Number(p, "minSize", 0.5), maxSize = Number(p, "maxSize", 1000), gap = Number(p, "gap", 3);
        if (vehicle.Parent is not Celestial body) throw new InvalidOperationException($"{vehicle.Id} is not near a body");
        if (!vehicle.TryGetClutterStatics(out BubbleClutterStatics? clutter, out _) || clutter == null)
            throw new InvalidOperationException($"{vehicle.Id} has no clutter around it");
        double3 here = vehicle.Orbit.StateVectors.PositionCci.Transform(body.GetCci2Ccf());
        var found = new BubbleClutterStatics.ClutterShapeInstanceCcf[64];
        // Without a simulation the game walks every instance it loaded: slow, fine for a test.
        int count = clutter.GatherNearestInstances(here, reach, null, in Unsafe.NullRef<BubbleOrigin>(), found);
        var list = new JsonArray();
        JsonObject? pick = null;
        for (int i = 0; i < count; i++)
        {
            var instance = found[i];
            ConstraintSim.ReadOnlyShapes[instance.Shape.Type].ComputeBounds(instance.Shape.Index, instance.RotationCcf.ToBepu(), out Vector3 min, out Vector3 max);
            Vector3 size = max - min;
            float largest = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
            double3 at = instance.PositionCcf;
            var entry = new JsonObject
            {
                ["distance"] = Math.Round((at - here).Length(), 2),
                ["size"] = Vec(size, 3),
                ["latitude"] = Math.Round(Math.Asin(at.Z / at.Length()) * 180 / Math.PI, 7),
                ["longitude"] = Math.Round(Math.Atan2(at.Y, at.X) * 180 / Math.PI, 7),
            };
            if (i < 12) list.Add(entry);
            if (pick != null || largest < minSize || largest > maxSize) continue;
            // East of the boulder by half its width plus the gap.
            double3 up = at.Normalized();
            double3 east = double3.Cross(new double3(0, 0, 1), up).Normalized();
            double3 spot = at + east * (largest / 2 + gap);
            pick = new JsonObject
            {
                ["size"] = Vec(size, 3),
                ["latitude"] = entry["latitude"]!.GetValue<double>(),
                ["longitude"] = entry["longitude"]!.GetValue<double>(),
                ["spotLatitude"] = Math.Round(Math.Asin(spot.Z / spot.Length()) * 180 / Math.PI, 7),
                ["spotLongitude"] = Math.Round(Math.Atan2(spot.Y, spot.X) * 180 / Math.PI, 7),
                ["spotEast"] = Math.Round(largest / 2 + gap, 3),
            };
        }
        return new JsonObject { ["body"] = body.Id, ["count"] = count, ["nearest"] = list, ["pick"] = pick }.ToJsonString();
    }

    [AgentCommand("rover.spotNear",
        Summary = "Latitude and longitude of the point a given distance east and north of a vehicle, for vehicle.land.",
        Params = ["id:string - vehicle id (default: the controlled one)", "east:number - metres", "north:number - metres"])]
    internal static string SpotNear(string parameters)
    {
        using JsonDocument p = Parse(parameters);
        Vehicle vehicle = FindVehicle(p);
        if (vehicle.Parent is not Celestial body) throw new InvalidOperationException($"{vehicle.Id} is not near a body");
        double3 here = vehicle.Orbit.StateVectors.PositionCci.Transform(body.GetCci2Ccf());
        double3 up = here.Normalized();
        double3 east = double3.Cross(new double3(0, 0, 1), up).Normalized();
        double3 north = double3.Cross(up, east);
        double3 spot = here + east * Number(p, "east", 0) + north * Number(p, "north", 0);
        return new JsonObject
        {
            ["body"] = body.Id,
            ["latitude"] = Math.Round(Math.Asin(spot.Z / spot.Length()) * 180 / Math.PI, 8),
            ["longitude"] = Math.Round(Math.Atan2(spot.Y, spot.X) * 180 / Math.PI, 8),
        }.ToJsonString();
    }

    // A scenario's ${...} reference can arrive as text, so a number written as text counts too.
    private static double Number(JsonDocument p, string name, double fallback) =>
        !p.RootElement.TryGetProperty(name, out JsonElement v) ? fallback
        : v.ValueKind == JsonValueKind.Number ? v.GetDouble()
        : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double d) ? d
        : fallback;

    private static JsonObject RoverState(RoverInstance rover, bool listParts)
    {
        RoverLayout layout = rover.Layout;
        Vehicle vehicle = rover.Vehicle;
        var kinds = new JsonObject();
        for (int k = 0; k < KindNames.Length; k++) kinds[KindNames[k]] = rover.Gather.KindCounts[k];
        var result = new JsonObject
        {
            ["vehicle"] = vehicle.Id,
            ["parts"] = layout.Parts.Length,
            ["mass"] = Round(vehicle.TotalMass, 1),
            ["nativeAtmosphericVolume"] = rover.UpdateState is { } volumeState ? Round(volumeState.GetReadOnlyProps().TotalVolume, 3) : null,
            ["nativeAtmosphericDensity"] = rover.UpdateState is { } airState ? Round(airState.GetReadOnlyEnvironment().AtmosphericDensity, 5) : null,
            ["rigMass"] = rover.Rig is { } massRig ? Round(massRig.TotalMass, 1) : null,
            ["crewKg"] = rover.CrewKg,
            ["rigMassOff"] = rover.Rig is { } offRig ? Round(MathF.Abs(offRig.TotalMass - vehicle.TotalMass - rover.CrewKg), 2) : null,
            ["driven"] = rover.Rig is { } drivenRig ? CountDriven(drivenRig) : 0,
            ["wheels"] = layout.Wheels.Length,
            ["core"] = layout.Core >= 0 ? layout.Parts[layout.Core].PartId : null,
            ["cores"] = layout.Cores,
            ["batteries"] = layout.Batteries,
            ["motors"] = layout.Motors,
            ["suspensions"] = layout.Suspensions,
            ["controllable"] = vehicle.IsControllable, ["authority"] = vehicle.Authority.ToString(), ["signal"] = vehicle.Signal.Status.ToString(),
            ["situation"] = vehicle.Situation.ToString(),
            ["inBubble"] = rover.UpdateState?.Bubble != null,
            ["nearGround"] = rover.NearGround,
            // On the floor of a heavy craft that turns in orbit: speeds are against that floor.
            ["aloft"] = rover.Aloft,
            ["aloftSteps"] = rover.AloftSteps,
            ["heldAloft"] = rover.HeldAloft,
            ["parked"] = rover.OnRails,
            ["groundSpeed"] = rover.Latest is { } last ? Round(last.Velocity.Length(), 4) : null,
            ["apparentGravity"] = rover.Latest is { } felt ? Round(felt.ApparentGravity, 3) : null,
            ["onWheels"] = rover.OnWheels,
            ["takesKeys"] = RoverControl.Current is { } taking && taking.Rover == rover,
            ["blocked"] = RoverControl.Showing is { } showing && showing.Rover == rover ? showing.Why.ToString() : null,
            ["steerKeys"] = rover.SteerKeys.ToString(),
            ["aids"] = (int)rover.Aids,
            ["tractionLevel"] = rover.Assists.Traction, ["steeringLevel"] = rover.Assists.Steering,
            ["tipSide"] = Round(rover.TipAngles.Side, 1),
            ["tipAlong"] = Round(rover.TipAngles.Along, 1),
            ["range"] = RoverWindow.Range(RoverControl.PowerOfRover(rover), rover.Latest),
            ["powerOut"] = RoverControl.PowerOfRover(rover) is { Out: true },
            ["lowestWheelClearance"] = Round(rover.LowestWheelClearance, 3),
            ["steps"] = rover.Steps,
            ["sensed"] = rover.Sensed,
            ["skippedOnRails"] = rover.SkippedOnRails,
            ["skippedFar"] = rover.SkippedFar,
            ["skippedAboveTerrain"] = rover.SkippedAboveTerrain,
            ["onFloor"] = rover.OnFloor,
            ["approaching"] = rover.Approaching,
            ["firstStepMicros"] = Round(rover.FirstStepMicros, 1),
            ["samplesLastStep"] = rover.LastStepSamples,
            ["samplesMostInAStep"] = rover.MostStepSamples,
            ["samplesInSlowestStep"] = rover.SlowestStepSamples,
            ["mapMoves"] = rover.Ground.Switches,
            ["forcedMapMoves"] = rover.Ground.ForcedSwitches,
            ["groundMicros"] = Round(rover.GroundMicros, 2),
            ["obstacleMicros"] = Round(rover.ObstacleMicros, 2),
            ["groundMicrosMean"] = rover.Sensed > 0 ? Round(rover.GroundMicrosSum / rover.Sensed, 2) : null,
            ["obstacleMicrosMean"] = rover.Sensed > 0 ? Round(rover.ObstacleMicrosSum / rover.Sensed, 2) : null,
            ["groundMicrosMax"] = Round(rover.GroundMicrosMax, 2),
            ["obstacleMicrosMax"] = Round(rover.ObstacleMicrosMax, 2),
            ["obstacles"] = rover.Obstacles.Count,
            ["kinds"] = kinds,
            ["faults"] = rover.Faults,
            ["lastFault"] = rover.LastFault,
            ["problems"] = RoverProblems(rover),
        };
        AddSolverState(result, rover);
        if (listParts)
        {
            var parts = new JsonArray();
            foreach (PlacedPart part in layout.Parts)
                parts.Add(new JsonObject
                {
                    ["index"] = part.Index, ["parent"] = part.Parent, ["connector"] = part.ParentConnector, ["partId"] = part.PartId,
                    ["scale"] = part.Scale, ["position"] = Vec(part.Position, 4), ["orientation"] = new JsonArray(Round(part.Orientation.X, 4), Round(part.Orientation.Y, 4),
                        Round(part.Orientation.Z, 4), Round(part.Orientation.W, 4)),
                });
            result["partList"] = parts;
            var hubs = new JsonArray();
            foreach (RoverWheel wheel in layout.Wheels)
                hubs.Add(new JsonObject { ["part"] = wheel.Part, ["hub"] = Vec(wheel.Hub, 4), ["radius"] = wheel.Radius, ["width"] = wheel.Width });
            result["wheelList"] = hubs;
        }
        return result;
    }

    private static JsonArray Obstacles(RoverInstance rover, HeightTiles tiles, VehicleUpdateState state, bool fixedFrame, Celestial body)
    {
        var list = new JsonArray();
        ObstacleSet set = rover.Obstacles;
        for (int i = 0; i < set.Count; i++)
        {
            ref ConvexShape shape = ref set[i];
            ObstacleInfo info = rover.Gather.Info[i];
            // Where it is East, North and Up of the rover (the solver works relative to the rover's centre of mass).
            Vector3 rel = shape.Position;
            Vec3d d = fixedFrame ? new Vec3d(rel.X, rel.Y, rel.Z) : new Vec3d(rel.X, rel.Y, rel.Z).Rotate(Quaternion.Normalize(body.GetCci2Ccf(state.Origin.Time).ToBepu()));
            list.Add(new JsonObject
            {
                ["kind"] = KindNames[(int)shape.Kind],
                ["source"] = info.Source.ToString(),
                ["clutter"] = info.ClutterId >= 0,
                ["clutterId"] = info.ClutterId >= 0 ? info.ClutterId : null,
                ["handle"] = info.Handle,
                ["child"] = info.Child,
                ["distance"] = Round(info.Distance, 3),
                ["size"] = Vec(info.Extent, 3),
                ["east"] = Round(Vec3d.Dot(d, tiles.East), 3),
                ["north"] = Round(Vec3d.Dot(d, tiles.North), 3),
                ["up"] = Round(Vec3d.Dot(d, tiles.Up), 3),
                ["vertices"] = shape.Kind is ShapeKind.Hull or ShapeKind.Triangle ? shape.VertexCount : null,
                ["inverseMass"] = shape.InverseMass > 0 ? Round(shape.InverseMass, 6) : null,
            });
        }
        return list;
    }

    /// <summary>Obstacles by where they come from, and how many different launch pads gave them (one, or the pad counts twice).</summary>
    private static JsonObject Sources(RoverInstance rover)
    {
        var counts = new JsonObject();
        var pads = new HashSet<int>();
        int clutter = 0;
        for (int i = 0; i < rover.Obstacles.Count; i++)
        {
            ObstacleInfo info = rover.Gather.Info[i];
            string name = info.Source.ToString();
            counts[name] = (counts[name]?.GetValue<int>() ?? 0) + 1;
            if (info.Source == ObstacleSource.Pad) pads.Add(info.Handle);
            if (info.ClutterId >= 0) clutter++;
        }
        return new JsonObject { ["counts"] = counts, ["padColliders"] = pads.Count, ["clutter"] = clutter };
    }

    private static JsonObject GatherCounts(ObstacleGather gather)
    {
        var kinds = new JsonObject();
        for (int k = 0; k < KindNames.Length; k++) kinds[KindNames[k]] = gather.KindCounts[k];
        return new JsonObject
        {
            ["found"] = gather.Found, ["dropped"] = gather.Dropped, ["unsupported"] = gather.Unsupported,
            ["skippedTerrain"] = gather.SkippedTerrain, ["skippedOtherPads"] = gather.SkippedPads, ["hullsTooBig"] = gather.HullsTooBig,
            ["hullCache"] = gather.HullCacheEntries, ["kinds"] = kinds,
        };
    }

    /// <summary>The game's own nearest clutter instances, to check the obstacle list against.</summary>
    private static JsonObject NearestClutter(ConstraintSim sim, VehicleUpdateState state, Vec3d roverCcf, RoverInstance rover, HeightTiles tiles,
        Vector3 roverPhys, bool fixedFrame, Celestial body)
    {
        var list = new JsonArray();
        int matched = 0;
        var result = new JsonObject { ["instances"] = list };
        if (sim.ClutterStatics is not { } clutter || !fixedFrame) return result;
        Span<BubbleClutterStatics.ClutterShapeInstanceCcf> found = stackalloc BubbleClutterStatics.ClutterShapeInstanceCcf[6];
        int count = clutter.GatherNearestInstances(ToDouble3(roverCcf), 15, sim, in state.Origin, found);
        var ourMatched = new bool[rover.Obstacles.Count];
        for (int i = 0; i < count; i++)
        {
            var instance = found[i];
            Vec3d rel = new Vec3d(instance.PositionCcf.X, instance.PositionCcf.Y, instance.PositionCcf.Z) - roverCcf;
            ConstraintSim.ReadOnlyShapes[instance.Shape.Type].ComputeBounds(instance.Shape.Index, instance.RotationCcf.ToBepu(), out Vector3 min, out Vector3 max);
            // The game's pieces of this boulder (a compound's children, or the shape itself), each against our nearest obstacle.
            var pose = new RigidPose(rel.ToFloat(), Quaternion.Normalize(instance.RotationCcf.ToBepu()));
            var pieces = new JsonArray();
            int piecesMatched = 0;
            if (instance.Shape.Type == Compound.TypeId)
            {
                ref Compound compound = ref ConstraintSim.ReadOnlyShapes.GetShape<Compound>(instance.Shape.Index);
                for (int c = 0; c < compound.ChildCount; c++)
                {
                    ref CompoundChild child = ref compound.Children[c];
                    Compound.GetWorldPose(child.AsPose(), pose, out RigidPose childPose);
                    if (MatchPiece(rover, child.ShapeIndex, childPose, ourMatched, pieces)) piecesMatched++;
                }
            }
            else if (MatchPiece(rover, instance.Shape, pose, ourMatched, pieces)) piecesMatched++;
            list.Add(new JsonObject
            {
                ["east"] = Round(Vec3d.Dot(rel, tiles.East), 3),
                ["north"] = Round(Vec3d.Dot(rel, tiles.North), 3),
                ["up"] = Round(Vec3d.Dot(rel, tiles.Up), 3),
                ["size"] = Vec(max - min, 3),
                ["shapeType"] = instance.Shape.Type,
                ["piecesMatched"] = piecesMatched,
                ["pieces"] = pieces,
            });
        }
        for (int k = 0; k < rover.Obstacles.Count; k++)
            if (ourMatched[k]) matched++;
        result["count"] = count;
        // Our clutter obstacles that are one of the game's boulder pieces, same place and same box to the centimetre.
        result["matched"] = matched;
        return result;
    }

    /// <summary>Each wheel's hub over the ground: by our patch, and by a ray down to the game's own contact ground.</summary>
    private static JsonArray WheelClearances(ConstraintSim sim, VehicleUpdateState state, RoverInstance rover, HeightTiles tiles, bool fixedFrame,
        Celestial body, out double worstVsContact)
    {
        var list = new JsonArray();
        worstVsContact = 0;
        ReadOnlySpan<Vector3> hubs = rover.Hubs;
        Vector3 roverPhys = sim.Simulation.Bodies[state.BepuHandles.Body].Pose.Position;
        for (int i = 0; i < hubs.Length; i++)
        {
            RoverWheel wheel = rover.Layout.Wheels[i];
            float patch = rover.Patch.Sample(hubs[i] - roverPhys, out _) - wheel.Radius;
            tiles.ToMap(ToCcf(state, hubs[i], fixedFrame, body), out double x, out double y, out double z);
            double? contact = ContactHeight(sim, state, tiles, x, y, z - wheel.Radius, fixedFrame, body);
            if (contact is { } c0) worstVsContact = Math.Max(worstVsContact, Math.Abs(patch - (z - c0 - wheel.Radius)));
            list.Add(new JsonObject
            {
                ["part"] = wheel.Part,
                ["radius"] = wheel.Radius,
                ["east"] = Round(x, 3), ["north"] = Round(y, 3),
                ["clearance"] = Round(patch, 4),
                ["clearanceToContact"] = contact is { } h ? Round(z - h - wheel.Radius, 4) : null,
                ["colliders"] = WheelColliders(rover, wheel),
            });
        }
        return list;
    }

    /// <summary>The game's own colliders of a wheel part: centre relative to our hub and box, in the vehicle's frame.</summary>
    private static JsonArray WheelColliders(RoverInstance rover, RoverWheel wheel)
    {
        var list = new JsonArray();
        ReadOnlySpan<Part> parts = rover.Vehicle.Parts.Parts;
        if ((uint)wheel.Part >= (uint)parts.Length) return list;
        foreach (ColliderModule collider in parts[wheel.Part].SubtreeModules.Get<ColliderModule>())
        {
            if (!collider.Handle.Exists) continue;
            Vector3 centre = collider.PositionVehicleAsmb.ToBepu();
            ConstraintSim.ReadOnlyShapes[collider.Handle.Type].ComputeBounds(collider.Handle.Index, collider.Collider2VehicleAsmb.ToBepu(), out Vector3 min, out Vector3 max);
            list.Add(new JsonObject { ["fromHub"] = Vec(centre - wheel.Hub, 4), ["min"] = Vec(min + centre - wheel.Hub, 4), ["max"] = Vec(max + centre - wheel.Hub, 4) });
        }
        return list;
    }

    /// <summary>One piece of a game boulder: where it is, its box, and whether one of our obstacles is the same to 1 cm.</summary>
    private static bool MatchPiece(RoverInstance rover, TypedIndex shape, RigidPose pose, bool[] ourMatched, JsonArray pieces)
    {
        ConstraintSim.ReadOnlyShapes[shape.Type].ComputeBounds(shape.Index, pose.Orientation, out Vector3 min, out Vector3 max);
        int best = -1;
        float bestGap = float.MaxValue;
        for (int k = 0; k < rover.Obstacles.Count; k++)
        {
            if (rover.Gather.Info[k].ClutterId < 0) continue;
            float gap = Vector3.Distance(rover.Obstacles[k].Position, pose.Position);
            if (gap < bestGap)
            {
                bestGap = gap;
                best = k;
            }
        }
        bool same = best >= 0 && bestGap < 0.01f && Vector3.Distance(rover.Gather.Info[best].Extent, max - min) < 0.01f;
        if (same) ourMatched[best] = true;
        pieces.Add(new JsonObject
        {
            ["size"] = Vec(max - min, 3),
            ["ours"] = best >= 0 ? best : null,
            ["offset"] = best >= 0 ? Round(bestGap, 4) : null,
            ["same"] = same,
        });
        return same;
    }

    /// <summary>Height of the game's contact ground (its terrain collider for this vehicle) at a map point, by a ray down.</summary>
    private static double? ContactHeight(ConstraintSim sim, VehicleUpdateState state, HeightTiles tiles, double x, double y, double near,
        bool fixedFrame, Celestial body)
    {
        if (state.BepuHandles.Terrain is not { } terrain) return null;
        const double above = 5;
        Vec3d startCcf = tiles.Anchor + tiles.East * x + tiles.North * y + tiles.Up * (near + above);
        double3 startBub = ToBub(startCcf, state, fixedFrame, body) - state.Origin.PositionBub;
        Vec3d downCcf = -tiles.Up;
        Vector3 down = fixedFrame ? downCcf.ToFloat() : downCcf.Rotate(Quaternion.Normalize(body.GetCci2Ccf(state.Origin.Time).Inverse().ToBepu())).ToFloat();
        var hit = new TerrainRay { Terrain = terrain, T = float.NaN };
        sim.Simulation.RayCast(new Vector3((float)startBub.X, (float)startBub.Y, (float)startBub.Z), down, 20, sim.BufferPool, ref hit);
        return float.IsNaN(hit.T) ? null : near + above - hit.T;
    }

    private struct TerrainRay : IRayHitHandler
    {
        public StaticHandle Terrain;
        public float T;

        public bool AllowTest(CollidableReference collidable) =>
            collidable.Mobility == CollidableMobility.Static && collidable.StaticHandle.Value == Terrain.Value;

        public bool AllowTest(CollidableReference collidable, int childIndex) => true;

        public void OnRayHit(in RayData ray, ref float maximumT, float t, Vector3 normal, CollidableReference collidable, int childIndex)
        {
            if (float.IsNaN(T) || t < T) T = t;
            maximumT = t;
        }
    }

    /// <summary>Differences in metres, summed for maximum, mean and root mean square.</summary>
    private sealed class Comparison
    {
        public readonly Stat GridVsContact = new(), CentreVsFunction = new(), CentreVsContact = new(), ContactVsFunction = new(), RadialVsGrid = new();

        public JsonObject ToJson() => new()
        {
            ["gridVsContact"] = GridVsContact.ToJson(),
            ["centreVsFunction"] = CentreVsFunction.ToJson(),
            ["centreVsContact"] = CentreVsContact.ToJson(),
            ["contactVsFunction"] = ContactVsFunction.ToJson(),
            ["radialVsGrid"] = RadialVsGrid.ToJson(),
        };
    }

    private sealed class Stat
    {
        private int _n;
        private double _sum, _squares, _max;

        public void Add(double v)
        {
            if (!double.IsFinite(v)) return;
            _n++;
            _sum += v;
            _squares += v * v;
            _max = Math.Max(_max, Math.Abs(v));
        }

        public JsonObject ToJson() => new()
        {
            ["points"] = _n,
            ["maxAbs"] = _n == 0 ? null : Math.Round(_max, 4),
            ["mean"] = _n == 0 ? null : Math.Round(_sum / _n, 4),
            ["rms"] = _n == 0 ? null : Math.Round(Math.Sqrt(_squares / _n), 4),
        };
    }

    private static Vehicle FindVehicle(JsonDocument p)
    {
        if (p.RootElement.TryGetProperty("id", out JsonElement id) && id.GetString() is { Length: > 0 } name)
        {
            if (Universe.CurrentSystem is { } system)
                foreach (Vehicle v in system.All.OfType<Vehicle>())
                    if (v.Id == name) return v;
            throw new ArgumentException($"no vehicle {name}");
        }
        return Program.ControlledVehicle ?? throw new InvalidOperationException("no vehicle is controlled");
    }

    /// <summary>What a rover cannot sense in full: wheels past the limit, hulls too big to copy, an oversize patch.</summary>
    private static JsonArray RoverProblems(RoverInstance rover)
    {
        var list = new JsonArray();
        int wheels = rover.Layout.Wheels.Length;
        if (wheels > ObstacleGather.MaxWheels)
            list.Add($"{wheels} wheels: only the first {ObstacleGather.MaxWheels} feel the ground and obstacles");
        if (rover.Gather.HullsTooBig > 0) list.Add($"{rover.Gather.HullsTooBig} hull(s) too big to copy were left out of obstacles");
        if (rover.Tiles.LastPatchOversize) list.Add("wheels spread wider than 24 grid points: a larger ground patch is used");
        if (rover.RigFault is { } rig) list.Add("no rig: " + rig);
        if (rover.SwitchedOff) list.Add($"switched off after {RoverInstance.FailuresToSwitchOff} failed steps in a row: the game's own contact carries it");
        if (rover.LastSolverException is { } ex) list.Add($"solver threw {rover.SolverThrows}x: {ex.GetType().Name}: {ex.Message}");
        return list;
    }

    private static void ResetTimes(RoverInstance rover)
    {
        rover.GroundMicrosMax = rover.ObstacleMicrosMax = rover.GroundMicrosSum = rover.ObstacleMicrosSum = 0;
        rover.Steps = rover.Sensed = rover.SkippedFar = rover.SkippedOnRails = rover.SkippedAboveTerrain = rover.OnFloor = rover.Approaching = rover.AloftSteps = 0;
        rover.MostStepSamples = rover.SlowestStepSamples = 0;
        rover.SolveMicrosMax = rover.SolveMicrosSum = rover.StepMicrosMax = rover.StepMicrosSum = 0;
        rover.Solved = rover.Fallbacks = rover.SolverFailures = rover.SolverThrows = rover.BoulderHits = rover.Pushes = rover.ChassisContacts = 0;
        rover.GroundMicrosMax = 0;
    }

    /// <summary>Driving: power switch, set speed, keys, parking, the clock, the motors' draw, the looks and the HUD (Task 8 and 9).</summary>
    private static void AddDriveState(JsonObject result, RoverInstance rover)
    {
        DrivePower? power = RoverControl.PowerOfRover(rover);
        RoverControl.Controlled? current = RoverControl.Current;
        RoverSnapshot? seen = rover.Latest;
        bool showHud = RoverControl.Showing?.Rover == rover && RoverHud.Drawn > 0;
        result["drive"] = new JsonObject
        {
            ["speed"] = seen != null ? Round(seen.ForwardSpeed, 3) : null,
            ["velocity"] = seen != null ? Round(seen.Velocity.Length(), 3) : null,
            ["turnRate"] = seen != null ? Round(seen.AngularSpeed, 3) : null,
            ["wheelsTouching"] = seen?.WheelsTouching,
            ["rideHeight"] = Round(rover.Keys.RideHeight, 3),
            ["lastZeroWait"] = Round(rover.Keys.LastZeroWait, 3),
            ["joints"] = seen != null ? new JsonArray([.. seen.Q.Select(q => (JsonNode?)JsonValue.Create(Math.Round(q, 4)))]) : null,
            ["powerOn"] = rover.PowerOn,
            ["driven"] = rover.Driven,
            ["controlled"] = current?.Rover == rover,
            ["controlPart"] = rover.Vehicle.ControlPart?.Template.Id,
            ["thrusterFlags"] = KeyHooks.ThrusterFlags(rover.Vehicle),
            ["inAir"] = current?.Rover == rover && current.InAir,
            ["setSpeed"] = Round(rover.Keys.SetSpeed, 3),
            ["topSpeed"] = Round(rover.TopSpeed, 3),
            ["steer"] = Round(rover.Keys.Steer, 3),
            ["keys"] = current?.Rover == rover ? KeyHooks.Held.ToString() : null,
            ["park"] = rover.Latest?.Park.ToString(),
            ["parkedSteps"] = rover.ParkedSteps,
            ["stillFor"] = Round(rover.Parking.StillFor, 3),
            ["stillBroken"] = new JsonArray(Round(rover.Parking.LastBreak.Speed, 4), Round(rover.Parking.LastBreak.Turn, 4), rover.Parking.LastBreak.Touching, Round(rover.Parking.LastBreak.After, 3)),
            ["parkSeen"] = new JsonArray(Round(rover.ParkSpeed, 4), Round(rover.ParkTurn, 4), rover.ParkTouching),
            ["onRails"] = rover.Vehicle.Situation.IsOnRails(),
            ["motionless"] = rover.UpdateState is { } us ? Round(us.GetReadOnlyProps().MotionlessTime, 3) : null,
            ["motionlessBefore"] = Round(rover.MotionlessBefore, 3),
            // What keeps a parked rover off rails: the game's wake reasons (PhysicsBubble.StepFullPhysicsTo, the rails loop).
            ["wake"] = rover.UpdateState is { } wu ? new JsonObject
            {
                ["actuatorCommanded"] = wu.FlightComputerOutput.AnyActuatorCommanded,
                ["actuatorActive"] = wu.AnyActuatorActive(),
                ["animating"] = KeyframeAnimationModule.AnyAnimating(rover.Vehicle.Parts.States),
                ["nextWakeup"] = Round(wu.FlightComputerOutput.NextWakeupDeltaTime, 4),
            } : null,
            ["situation"] = rover.Vehicle.Situation.ToString(),
            ["pace"] = double.IsFinite(RoverControl.Pace) ? RoverControl.Pace : null,
            ["paceReason"] = RoverControl.PaceReason,
            ["inBubble"] = rover.Vehicle.HasPhysicsBubble,
            ["simSpeed"] = Universe.SimulationSpeed,
            ["powerOut"] = power?.Out,
            ["watts"] = power == null ? null : Round(power.Watts, 1),
            ["charge"] = power == null || !float.IsFinite(power.Charge) ? null : Round(power.Charge, 5),
            ["consumers"] = power?.Consumers,
            ["controlFaults"] = RoverControl.Faults,
            ["lastControlFault"] = RoverControl.LastFault,
            ["posedFrames"] = Poser.Frames,
            ["posedSubParts"] = Poser.LastWritten,
            ["posedItems"] = rover.Looks?.Items.Length,
            // Really drawn in the last interface frame, not merely asked for.
            ["hudShown"] = RoverHud.DrawnFor == rover,
            ["hudSpeed"] = Round(rover.ShownSpeed, 3),
            ["hudDrawn"] = RoverHud.Drawn,
            ["hudReason"] = RoverHud.LastReason.ToString(),
            ["hudSize"] = new JsonArray(Round(RoverHud.LastSize.X, 1), Round(RoverHud.LastSize.Y, 1)),
            ["hudScale"] = Round(RoverHud.Scale, 3),
            ["hudResize"] = Point(RoverHud.ResizeGrip),
            ["hudResizeGrow"] = Point(RoverHud.ResizeGrip + RoverHud.LastSize * .33f),
            ["hudResizeShrink"] = Point(RoverHud.ResizeGrip - RoverHud.LastSize * .4f),
            // A point on the HUD away from the bar to drag it by, and one 300 px left and 200 px up of it (drag tests).
            ["hudGrip"] = new JsonArray(Round(RoverHud.Corner.X + RoverHud.LastSize.X - 12, 1), Round(RoverHud.Corner.Y + 10, 1)),
            ["hudGripLess100"] = new JsonArray(Round(RoverHud.Corner.X + RoverHud.LastSize.X - 112, 1), Round(RoverHud.Corner.Y - 90, 1)),
            ["hudGripTarget"] = new JsonArray(Round(RoverHud.Corner.X + RoverHud.LastSize.X - 312, 1), Round(RoverHud.Corner.Y - 190, 1)),
            ["hudPlace"] = float.IsFinite(RoverHud.PlaceX) ? new JsonArray(Round(RoverHud.PlaceX, 4), Round(RoverHud.PlaceY, 4)) : null,
            ["hudCorner"] = new JsonArray(Round(RoverHud.Corner.X, 1), Round(RoverHud.Corner.Y, 1)),
            ["hudMeasures"] = new JsonArray(Round(RoverHud.Measures.X, 2), Round(RoverHud.Measures.Y, 3), Round(RoverHud.Measures.Z, 2)),
            ["hudBar"] = float.IsFinite(RoverHud.BarTop) ? new JsonArray(Round(RoverHud.BarX, 1), Round(RoverHud.BarTop, 1), Round(RoverHud.BarBottom, 1)) : null,
            ["hudSettings"] = showHud ? Point(RoverHud.SettingsCentre) : null,
            ["hudInfo"] = showHud ? Point(RoverHud.InfoCentre) : null,
            ["hudHotkeys"] = showHud && RoverHotkeys.Open && float.IsFinite(RoverHotkeys.CloseCentre.X)
                ? Point(RoverHotkeys.CloseCentre) : null,
            ["hudRoverSettings"] = showHud && RoverHotkeys.Open && float.IsFinite(RoverHotkeys.SettingsCentre.X)
                ? Point(RoverHotkeys.SettingsCentre) : null,
            ["hudPower"] = showHud ? Point(RoverHud.PowerCentre) : null,
            ["hudClutter"] = showHud ? Point(RoverHud.ClutterCentre) : null,
            ["clutterColliders"] = ClutterEcotypePhysicalData.DebugDrawColliders,
            ["hudBrake"] = RoverControl.Showing?.Rover == rover && RoverHud.Drawn > 0
                ? new JsonArray(Round(RoverHud.BrakeCentre.X, 1), Round(RoverHud.BrakeCentre.Y, 1)) : null,
            ["hudSpin"] = showHud ? new JsonObject
            {
                ["left"] = Point(RoverHud.SpinLeftCentre),
                ["right"] = Point(RoverHud.SpinRightCentre),
                ["ready"] = KeyHooks.CanHudSpin(rover),
                ["held"] = KeyHooks.HudSpin.ToString(),
                ["command"] = Round(rover.CommandAt(Universe.GetElapsedSeconds()).Spin, 3),
                ["eye"] = Point(RoverViews.EyeCentre),
            } : null,
            ["hudCrab"] = showHud ? new JsonObject
            {
                ["left"] = Point(RoverHud.CrabLeftCentre),
                ["right"] = Point(RoverHud.CrabRightCentre),
                ["ready"] = CrabAssist.Ready(rover),
                ["blocked"] = CrabAssist.Why.ToString(),
                ["direction"] = CrabAssist.Direction(rover),
                ["target"] = Round(CrabAssist.Speed(rover), 3),
                ["forward"] = Round(rover.Latest?.ForwardSpeed ?? 0, 3),
                ["side"] = Round(rover.Latest?.SideSpeed ?? 0, 3),
            } : null,
            ["hudReset"] = RoverControl.Showing?.Rover == rover && RoverHud.ResetVisible
                ? new JsonArray(Round(RoverHud.ResetCentre.X, 1), Round(RoverHud.ResetCentre.Y, 1)) : null,
            ["hudResetPopup"] = RoverControl.Showing?.Rover == rover && RoverResetPopup.Visible ? new JsonObject
            {
                ["height"] = Round(RoverResetPopup.Height, 2),
                ["slider"] = new JsonArray(Round(RoverResetPopup.HeightSlider.X, 1), Round(RoverResetPopup.HeightSlider.Y, 1)),
                ["distance"] = Round(RoverResetPopup.Distance, 2),
                ["distanceSlider"] = new JsonArray(Round(RoverResetPopup.DistanceSlider.X, 1), Round(RoverResetPopup.DistanceSlider.Y, 1)),
                ["heightMaximum"] = new JsonArray(Round(RoverResetPopup.HeightMaximum.X, 1), Round(RoverResetPopup.HeightMaximum.Y, 1)),
                ["distanceMaximum"] = new JsonArray(Round(RoverResetPopup.DistanceMaximum.X, 1), Round(RoverResetPopup.DistanceMaximum.Y, 1)),
                ["buttons"] = new JsonArray(RoverResetPopup.Buttons
                    .Select(p => (JsonNode)new JsonArray(Round(p.X, 1), Round(p.Y, 1))).ToArray()),
            } : null,
            ["manualResets"] = rover.Recovery.ManualResets,
            ["nativeRecoveries"] = rover.Recovery.Recovered,
            ["nativeRecoveryPaused"] = rover.Recovery.AwaitingPlayer,
        };
    }

    /// <summary>The rig, the solver's last step and its counters.</summary>
    private static void AddSolverState(JsonObject result, RoverInstance rover)
    {
        RoverRig? rig = rover.Rig;
        var warnings = new JsonArray();
        foreach (string w in rover.RigWarnings) warnings.Add(w);
        result["rig"] = rig == null ? null : new JsonObject
        {
            ["wheels"] = rig.WheelCount, ["joints"] = rig.JointCount, ["coordinates"] = rig.CoordCount, ["mass"] = Round(rig.TotalMass, 2),
            ["soil"] = rover.Solver?.Soil.Id, ["warnings"] = warnings,
        };
        result["canSolve"] = rover.CanSolve;
        result["tuning"] = rover.Solver is { } solver ? TuningValues(solver.Tuning) : null;
        result["switchedOff"] = rover.SwitchedOff;
        result["solved"] = rover.Solved;
        result["fallbacks"] = rover.Fallbacks;
        result["solverFailures"] = rover.SolverFailures;
        result["nativeHandoffRejections"] = rover.NativeHandoffRejections;
        result["handOvers"] = rover.HandOvers;
        result["solverThrows"] = rover.SolverThrows;
        result["lastFallback"] = rover.LastFallback.ToString();
        result["chassisContacts"] = rover.ChassisContacts;
        result["boulderHits"] = rover.BoulderHits;
        result["pushes"] = rover.Pushes;
        result["solveMicros"] = Round(rover.SolveMicros, 2);
        result["solveMicrosMean"] = rover.Solved > 0 ? Round(rover.SolveMicrosSum / rover.Solved, 2) : null;
        result["solveMicrosMax"] = Round(rover.SolveMicrosMax, 2);
        result["stepMicros"] = Round(rover.StepMicros, 2);
        result["stepMicrosMean"] = rover.Solved > 0 ? Round(rover.StepMicrosSum / rover.Solved, 2) : null;
        result["stepMicrosMax"] = Round(rover.StepMicrosMax, 2);
        AddDriveState(result, rover);
        RoverSnapshot? snap = rover.Latest;
        if (snap == null) return;
        Loads(snap, out double spread, out double sinkMin, out double sinkMax, out double slip, out JsonArray loads);
        result["speed"] = Round(snap.ForwardSpeed, 3);
        result["substeps"] = snap.Substeps;
        result["wheelsTouching"] = snap.WheelsTouching;
        result["loads"] = loads;
        result["loadSpread"] = Round(spread, 3);
        result["sinkage"] = new JsonArray(Round(sinkMin, 4), Round(sinkMax, 4));
        result["slipMax"] = Round(slip, 3);
        var wheels = new JsonArray();
        int[] parts = rover.RigLayout?.WheelParts ?? [];
        for (int i = 0; i < snap.Wheels.Length; i++)
        {
            WheelReport w = snap.Wheels[i];
            wheels.Add(new JsonObject
            {
                ["part"] = i < parts.Length ? parts[i] : null,
                ["radius"] = rig != null && i < rig.WheelCount ? rig.Wheels[i].Wheel.Radius : null,
                ["load"] = Round(w.Load, 1), ["slip"] = Round(w.Slip, 3), ["sinkage"] = Round(w.Sinkage, 4), ["torque"] = Round(w.Torque, 2),
                ["power"] = Round(w.Power, 1), ["soil"] = w.TouchingSoil, ["rock"] = w.TouchingRock,
            });
        }
        result["wheelStates"] = wheels;
        result["stance"] = Stance(rover, snap);
    }

    /// <summary>
    /// How the rover stands on whatever it stands on, so that a planet and a floor in orbit can be compared: height of the centre of
    /// mass and of the hubs over the contacts, m, the least that a wheel keeps of its radius, and the load as a share of the weight.
    /// </summary>
    private static JsonObject? Stance(RoverInstance rover, RoverSnapshot snap)
    {
        if (rover.Rig is not { } rig || snap.WheelsTouching == 0) return null;
        Vector3 up = default;
        foreach (WheelReport w in snap.Wheels) up += w.ContactNormal * w.Load;
        up = Vector3.Normalize(up);
        double centre = 0, hub = 0, load = 0, least = double.MaxValue;
        int touching = 0;
        for (int i = 0; i < snap.Wheels.Length; i++)
        {
            WheelReport w = snap.Wheels[i];
            if (!(w.TouchingSoil || w.TouchingRock)) continue;
            touching++;
            load += w.Load;
            centre -= Vector3.Dot(w.ContactPoint, up);
            double over = Vector3.Dot(w.Hub - w.ContactPoint, up);
            hub += over;
            least = Math.Min(least, over / rig.Wheels[i].Wheel.Radius);
        }
        return touching == 0 ? null : new JsonObject
        {
            ["wheels"] = touching, ["centre"] = Round(centre / touching, 4), ["hub"] = Round(hub / touching, 4), ["radiusKept"] = Round(least, 3),
            ["load"] = Round(load / (rig.TotalMass * Math.Max(snap.ApparentGravity, 0.01f)), 3),
        };
    }

    private static Vec3d ToCcf(VehicleUpdateState state, Vector3 phys, bool fixedFrame, Celestial body)
    {
        double3 bub = state.Origin.PositionBub + new double3(phys.X, phys.Y, phys.Z);
        if (!fixedFrame) bub = bub.Transform(body.GetCci2Ccf(state.Origin.Time));
        return new Vec3d(bub.X, bub.Y, bub.Z);
    }

    private static double3 ToBub(Vec3d ccf, VehicleUpdateState state, bool fixedFrame, Celestial body)
    {
        var v = new double3(ccf.X, ccf.Y, ccf.Z);
        return fixedFrame ? v : v.Transform(body.GetCci2Ccf(state.Origin.Time).Inverse());
    }

    private static double3 ToDouble3(Vec3d v) => new(v.X, v.Y, v.Z);

    private static JsonDocument Parse(string parameters) => JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);

    private static bool Flag(JsonDocument p, string name) =>
        p.RootElement.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static int CountDriven(RoverRig rig)
    {
        int n = 0;
        foreach (var w in rig.Wheels) if (w.Motor is not null) n++;
        return n;
    }

    private static double? Round(double v, int digits) => double.IsFinite(v) ? Math.Round(v, digits) : null;

    private static JsonArray Vec(Vector3 v, int digits) => new(Math.Round(v.X, digits), Math.Round(v.Y, digits), Math.Round(v.Z, digits));
}
