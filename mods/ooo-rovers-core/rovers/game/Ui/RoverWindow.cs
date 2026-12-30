using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>The standalone OutOfOptions console window and its flight, editor and world settings.</summary>
internal static partial class RoverWindow
{
    internal const string DriveModeId = "ooo-rovers-core-rovers-drive-mode";
    internal const string TireTracksControlId = "ooo-rovers-core-tire-tracks";
    private static readonly string[] AidLevels = ["Off", "1", "2", "3"];
    private static readonly string[] DriveModes = ["Sticky", "Car"];
    private static readonly string TireTracksHint = $"Global mark limit. Default {TireTracks.DefaultLimit}. 0 disables.";

    private static bool _pendingFrame;

    /// <summary>The last action's outcome, in the footer.</summary>
    private static string _message = "";
    private static WeakReference<PartTree>? _messageTree;
    public static string Message
    {
        get
        {
            if (_messageTree != null && (!Program.EditorFlag || !_messageTree.TryGetTarget(out PartTree? tree)
                || !ReferenceEquals(tree, Program.Editor?.EditingSpace.Parts)))
                Message = "";
            return _message;
        }
        private set
        {
            _message = value;
            _messageTree = null;
        }
    }

    private static void EditorMessage(PartTree tree, string message)
    {
        Message = message;
        _messageTree = new WeakReference<PartTree>(tree);
    }

    /// <summary>The registered ready-made rovers whose parts the game has.</summary>
    public static string[] ReadyMade() => [.. Shipped().Where(n => Missing(n).Count == 0)];

    /// <summary>The ready-made rovers the game cannot build, with the parts it lacks.</summary>
    public static List<(string Name, string Why)> NotOffered()
    {
        var list = new List<(string, string)>();
        foreach (string n in Shipped())
            if (Missing(n) is { Count: > 0 } missing)
                list.Add((n, Catalog.Problem(n) ?? "needs parts the game lacks: " + string.Join(", ", missing)));
        return list;
    }

    internal static DesignCatalog Catalog { get; set; } = null!;

    private static IReadOnlyList<string> Shipped() => Catalog.Names;

    private static readonly Dictionary<string, List<string>> _missing = [];
    private static DesignCatalog? _cachedCatalog;
    private static int _catalogVersion = -1;

    // ModLibrary.AllParts is internal; the game's own missing-part check (PartInstance.CollectMissingParts) reads it.
    private static SerializedCollection<PartTemplate>? AllParts =>
        HarmonyLib.AccessTools.Field(typeof(ModLibrary), "AllParts")?.GetValue(null) as SerializedCollection<PartTemplate>;

    /// <summary>The part ids a design names that the game has not loaded (as UncompressedVehicleSave checks before loading).</summary>
    private static List<string> Missing(string name)
    {
        if (!ReferenceEquals(_cachedCatalog, Catalog) || _catalogVersion != Catalog.Version)
        {
            _cachedCatalog = Catalog;
            _catalogVersion = Catalog.Version;
            _missing.Clear();
        }
        if (_missing.TryGetValue(name, out var known)) return known;
        var missing = new List<string>();
        if (Catalog.Problem(name) is { } obstacle) return _missing[name] = [obstacle];
        try
        {
            var xml = System.Xml.Linq.XDocument.Load(Path.Combine(Catalog.Find(name)!, "vehicle.xml"));
            if (xml.Root?.Name.LocalName != "VehicleSaveData")
                throw new InvalidDataException("Expected a native VehicleSaveData document.");
            var parts = AllParts;
            foreach (var part in xml.Descendants())
            {
                if (part.Name.LocalName is not ("RootPartRef" or "PartRef" or "SubPartRef")) continue;
                string id = (string?)part.Attribute("InstanceOf") ?? throw new InvalidDataException("A part reference has no InstanceOf attribute.");
                PartTemplate? t = parts?.Find(KeyHash.Make(id));
                if ((t == null || t.LoadFailed) && !missing.Contains(id)) missing.Add(id);
            }
        }
        catch (Exception ex) { missing.Add("(unreadable: " + ex.Message + ")"); }
        return _missing[name] = missing;
    }

    /// <summary>Loads a ready-made rover into the open editor, as the Vehicle Saves window does. Main thread.</summary>
    public static string LoadReadyMade(string name)
    {
        TryLoadReadyMade(name, out string message);
        return message;
    }

    public static bool TryLoadReadyMade(string name, out string message)
    {
        if (!Program.EditorFlag || Program.Editor == null)
        {
            message = Message = "Open the editor to load a rover.";
            return false;
        }
        if (Catalog.Find(name) is not { } directory)
        {
            message = Message = $"{name} is no longer available as a ready-made rover.";
            return false;
        }
        if (Missing(name) is { Count: > 0 } missing)
        {
            message = Message = Catalog.Problem(name) ?? $"{name} is unavailable: {string.Join(", ", missing)}";
            return false;
        }
        UncompressedVehicleSave? save = UncompressedVehicleSave.FromDirectory(directory);
        PartTree? tree = save?.Load(Program.MainViewport);
        if (tree == null)
        {
            message = Message = $"{name} could not be loaded.";
            return false;
        }
        var editor = Program.Editor!;
        // It takes the craft's place (undo brings the old one back), rather than joining it as a loose group.
        if (editor.EditingSpace.Parts?.Root is { } root) editor.DeletePart(root);
        editor.LoadVehicle(tree);
        // Deleting the previous main tree can focus a pre-existing loose group. Keep the new rover in focus.
        if (!ReferenceEquals(editor.EditingSpace.Parts, tree)) editor.SetFocusedTree(tree);
        message = $"Loaded {name}.";
        EditorMessage(tree, message);
        Select(Page.Build);
        return true;
    }

    /// <summary>What the editor's craft lacks or has as a rover (the Setup section and the harness).</summary>
    public static IReadOnlyList<string> EditorSetup(out int wheels, out int driven)
    {
        wheels = driven = 0;
        if (RoverSystem.Registry is not { } registry) return ["Rovers are not running."];
        if (!Program.EditorFlag || Program.Editor?.EditingSpace.Parts is not { } tree) return ["No craft in the editor."];
        var preview = EditorRoverPreview.For(tree, registry);
        wheels = preview.Wheels;
        driven = preview.Driven;
        return preview.Setup;
    }

    private static float _editorMaxSpeed = 2, _editorChange = 1;
    private static float _editorTorque = 1, _editorRpm = 1;

    private static string BoostRange(float min, float max) => min == max ? $"{min:0.##}×" : $"{min:0.##}–{max:0.##}×";

    /// <summary>The OnDrawUiViewports postfix: never lets an exception into the game's frame.</summary>
    public static void DrawSafe()
    {
        try
        {
            Draw();
            if (_pendingFrame)
            {
                _pendingFrame = false;
                FrameLoadedDesign();
            }
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }

    private static void FrameLoadedDesign()
    {
        if (Program.Editor is not { } editor || editor.EditingSpace.Parts is not { } tree || Program.MainViewport.Mode != CameraMode.Orbit) return;
        var (min, max) = tree.ComputeBoundingBoxAsmb();
        double radius = (max - min).Length() * .5;
        double fov = Program.MainViewport.GetCamera().GetFieldOfView();
        double visibleFraction = ImGui.GetMainViewport().WorkSize.X < 75f * ImGui.GetFontSize() ? .22 : .32;
        double distance = radius / (visibleFraction * Math.Tan(fov * .5));
        if (!double.IsFinite(distance) || distance <= 0) return;
        editor.CameraOffset = ((min + max) * .5).Transform(editor.EditingSpace.Asmb2Ecl);
        editor.EditingSpace.OrbitView.DistancePower = Math.Clamp(distance, 5, 100);
    }

    private static void DrawWorld()
    {
        ConsoleUi.Section("Tire tracks", first: true);
        int marks = TireTracks.Limit;
        ImGui.SetNextItemWidth(ConsoleUi.FullWidth);
        if (ImGui.SliderInt("##ooo-rovers-core-tire-tracks"u8, ref marks, 0, TireTracks.MaxLimit, "%d marks"u8))
            TireTracks.SetLimit(marks, persist: false);
        if (ImGui.IsItemDeactivatedAfterEdit()) TireTracks.SetLimit(marks, persist: true);
        if (ConsoleTrace.Enabled)
            ConsoleTrace.Record(TireTracksControlId, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ConsoleUi.Hint(TireTracksHint);
        // The native capacity trial measured mean strips of 0.835 m (six wheels) and 0.588 m (four wheels).
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped($"Approx. {marks * (0.835 / 6000):F2}–{marks * (0.588 / 4000):F2} km for one typical rover.");
        ImGui.PopStyleColor();
        ConsoleUi.Section("Boulders");
        if (GameSettings.Current.Simulation.GroundClutterCollisions)
            ConsoleUi.Hint("Boulders are solid (the game's [Experimental] Enable Collisions is on).");
        else
        {
            ConsoleUi.Warning("Boulders are not solid: the game's [Experimental] Enable Collisions is off, so rovers drive through them.");
            if (ConsoleUi.Button("Turn collisions on and save", ConsoleUi.FullWidth, id: "ooo-rovers-core-rovers-collisions")) TurnCollisionsOn();
        }
    }

    private static void DrawBuild()
    {
        bool inEditor = Program.EditorFlag && Program.Editor != null;
        if (!inEditor)
        {
            ConsoleUi.Section("Rovers", first: true);
            ConsoleUi.Hint("Choose File > Launch Existing Vehicle to fly a saved rover.");
            ConsoleUi.Hint("Choose File > Build New Vehicle to make a rover from parts.");
            DrawBuildGuide();
            return;
        }

        ConsoleUi.Section("Your assembly", first: true);
        if (RoverSystem.Registry is not { } registry)
        {
            ConsoleUi.Warning("Rovers are not running.");
            return;
        }
        var editor = Program.Editor!;
        if (editor.EditingSpace.Parts is not { } tree)
        {
            ConsoleUi.Hint("Choose a chassis under Rovers or load a design from Vehicle Saves.");
            ConsoleUi.Gap();
            DrawBuildGuide();
            return;
        }
        var preview = EditorRoverPreview.For(tree, registry);
        if (preview.Core >= 0) ForwardArrow(tree, preview.Core);
        bool incomplete = preview.Cores == 0 || preview.Wheels < 2 || preview.Driven == 0;
        if (preview.Cores == 0) ConsoleUi.Hint("Add a Rover Core and point FWD toward the nose.");
        else if (preview.Wheels < 2 || preview.Driven == 0)
            ConsoleUi.Hint("Attach motors and outward-facing wheels on both sides.");
        ConsoleUi.Hint(preview.DisplaySummary);
        foreach (string warning in preview.Warnings) ConsoleUi.Warning(warning);
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Frame assembly", ConsoleUi.FullWidth, id: "ooo-rovers-core-frame-assembly",
                tip: "Fit the craft in the editor orbit view", enabled: Program.MainViewport.Mode == CameraMode.Orbit))
            _pendingFrame = true;
        if (!incomplete)
        {
            ConsoleUi.Hint("Check the wheel layout, balance and clearance before launching.");
            if (editor.ExistingVehicle == null)
                ConsoleUi.Hint("In the Launch panel (bottom right), check Vehicle Name (no spaces), choose Launch Body and Location, then Launch Vehicle.");
            ConsoleUi.Hint("A powered rover core can drive without crew while in signal range.");
        }
        if (preview.Core >= 0) ConsoleUi.Hint("The amber arrow points forward for the driving keys.");
        ConsoleUi.Gap();
        if (incomplete) DrawBuildGuide();
    }

    private static void DrawBuildGuide()
    {
        ConsoleUi.Section("Build from parts");
        ConsoleUi.Hint("Scroll the left parts list to Rovers. Start with a chassis or use an existing structure such as a tank or panel.");
        ConsoleUi.Hint("Add a Rover Core pointing forward and a battery. Fit corner suspension or a pair of rocker-bogies if desired.");
        ConsoleUi.Hint("Connect hub motors and outward-facing wheels on both sides. Wheels without motors roll freely. You can tune motors and steering in each part's details.");
    }

    public static string TurnCollisionsOn()
    {
        GameSettings.Current.Simulation.GroundClutterCollisions = true;
        GameSettings.Current.Save();
        return Message = "Boulder collisions on and saved.";
    }

    private static RoverInstance? ShownRover()
    {
        if (Program.EditorFlag) return null;
        var rover = RoverControl.Current?.Rover ?? RoverControl.Showing?.Rover;
        return rover is { Vehicle.IsDisposed: false } ? rover : null;
    }

    private static void DrawDrive()
    {
        if (ShownRover() is not { } rover)
        {
            ConsoleUi.Section("Drive", first: true);
            ConsoleUi.Hint(Program.EditorFlag ? "Drive controls become available after launch." : "Take control of a rover to drive it here.");
            return;
        }
        HudText.Blocked why = RoverControl.Showing is { } s && ReferenceEquals(s.Rover, rover) ? s.Why : HudText.Blocked.None;
        ConsoleUi.Section("Drive", first: true);
        ConsoleUi.Readout("Rover", rover.Vehicle.Id);
        bool on = rover.PowerOn;
        if (ConsoleUi.CheckboxRow("Power", "ooo-rovers-core-rovers-power", ref on, "T"))
            RoverSystem.Service?.TrySetPower(rover.Vehicle.Id, on ? Contracts.RoverPower.On : Contracts.RoverPower.Off);
        if (why != HudText.Blocked.None) ConsoleUi.Warning(HudText.ReasonLine(why));
        int driveMode = (int)rover.DriveMode;
        if (ConsoleUi.ChoiceRow("Drive mode", DriveModeId, DriveModes, ref driveMode,
            "Sticky holds the speed you set with W or S. Car coasts when you release both keys. H, N and the speed bar set a target in either mode."))
            rover.DriveMode = (DriveMode)driveMode;
        ConsoleUi.Readout("Set speed", rover.Coasting ? "Coasting" : ConsoleUi.Number(rover.Keys.SetSpeed, 2, " m/s"));
        ConsoleUi.Readout("Speed", ConsoleUi.Number(rover.ShownSpeed, 2, " m/s"));
        float limit = rover.Keys.Limit;
        if (ConsoleUi.DragRow("Limit", "ooo-rovers-core-rovers-limit", ref limit, 0, 100, 0.05f, 2, " m/s", "0: none")) rover.Keys.Limit = MathF.Max(limit, 0);
        ConsoleUi.Hint(rover.DriveMode == DriveMode.Sticky ? "Sticky holds the speed you set with the driving keys." : "Car coasts when you release both driving keys.");

        ConsoleUi.Section("Steering and aids");
        int mode = (int)rover.SteerKeys;
        if (ConsoleUi.ChoiceRow("Steering mode", "ooo-rovers-core-rovers-steer", SteerNames, ref mode,
                "Controls what the left and right driving keys do."))
            rover.SteerKeys = (SteerKeys)mode;
        Aid(rover, "Traction limit", "ooo-rovers-core-rovers-aid-traction", DriveAids.TractionLimit, "Higher levels reduce wheelspin more. Hold Shift to bypass traction control.");
        Aid(rover, "Steering limit", "ooo-rovers-core-rovers-aid-steer", DriveAids.SteeringLimit, "Higher levels reduce tight turns at speed. Lower levels allow more steering and more sliding.");
        Aid(rover, "Downhill hold", "ooo-rovers-core-rovers-aid-hold", DriveAids.DownhillHold, "Brakes hold the rover standing on a slope");

        if (rover.SwitchedOff) ConsoleUi.Warning("The simulation gave up on this rover: switch it off and on (T).");
    }

    private static void DrawMotors()
    {
        if (Program.EditorFlag)
        {
            DrawEditorMotors();
            return;
        }
        ConsoleUi.Section("Motor settings", first: true);
        if (ShownRover() is not { } rover)
        {
            ConsoleUi.Hint("Take control of a rover to change its motors.");
            return;
        }
        ConsoleUi.Hint("Changes apply to all motors on the controlled rover.");
        ConsoleUi.Readout("Rover", rover.Vehicle.Id);
        if (RoverSystem.Registry is { } registry)
        {
            var boosts = MotorSettings.Boosts(rover.Vehicle.Parts, registry.Catalogue);
            float torque = boosts.MinTorque, rpm = boosts.MinRpm;
            ConsoleUi.Readout("Torque boost", BoostRange(boosts.MinTorque, boosts.MaxTorque));
            ConsoleUi.Readout("RPM boost", BoostRange(boosts.MinRpm, boosts.MaxRpm));
            if (ConsoleUi.SliderRow("Stall torque", "ooo-rovers-core-rovers-boost-torque", ref torque, 1, MotorSpec.MaxTorqueMultiplier, 2, "×",
                    "All motors: multiple of rated stall torque. One is the rated setting."))
                rover.SetMotorSettings(null, null, torqueScale: torque);
            if (ConsoleUi.SliderRow("No-load RPM", "ooo-rovers-core-rovers-boost-rpm", ref rpm, 1, MotorSpec.MaxSpeedMultiplier, 2, "×",
                    "All motors: multiple of rated no-load RPM; cruise is 85 percent."))
                rover.SetMotorSettings(null, null, rpmScale: rpm);
        }
        float maxSpeed = rover.TopSpeed;
        float max = MotorSettings.CruiseCeiling(rover.Vehicle.Parts, rover.Rig, rover.RigLayout);
        if (ConsoleUi.DragRow("Cruise limit", "ooo-rovers-core-rovers-max", ref maxSpeed, MathF.Min(MotorSettings.LeastSpeed, max), max, 0.05f, 2, " m/s",
                "All driven motors: the highest set speed they drive the rover at"))
            rover.SetMotorSettings(maxSpeed, null);
        float change = rover.SpeedChange;
        if (ConsoleUi.DragRow("Speed change", "ooo-rovers-core-rovers-change", ref change, MotorSettings.LeastChange, MotorSettings.MostChange, 0.02f, 2,
                " m/s²", "How fast W and S change the set speed; Shift three times that"))
            rover.SetMotorSettings(null, change);
        if (ConsoleUi.Button("Reset all motors to default", ConsoleUi.FullWidth, id: "ooo-rovers-core-rovers-reset"))
            rover.SetMotorSettings(float.NaN, float.NaN, float.NaN, float.NaN);

    }

    private static void DrawStatus()
    {
        ConsoleUi.Section("Rover status", first: true);
        if (ShownRover() is not { } rover)
        {
            ConsoleUi.Hint(Program.EditorFlag ? "Live status becomes available after launch." : "Take control of a rover to view its status.");
            return;
        }
        RoverSnapshot? snap = rover.Latest;
        DrivePower? power = RoverControl.PowerOfRover(rover);
        ConsoleUi.Readout("Rover", rover.Vehicle.Id);
        ConsoleUi.Readout("Motors draw", ConsoleUi.Number(power?.Watts ?? 0, 0, " W"));
        ConsoleUi.Readout("Battery", power is { } p && float.IsFinite(p.Charge) ? ConsoleUi.Number(p.Charge * 100, 0, " %") : "none");
        ConsoleUi.Readout("Range at this rate", Range(power, snap), "Distance the charge left lasts at the present draw and speed");
        if (power is { Out: true }) ConsoleUi.Warning("No charge reaches the motors.");
        ConsoleUi.Readout("Driven", ConsoleUi.Number(rover.Distance, 0, " m"));
        ConsoleUi.Readout("Top speed", ConsoleUi.Number(rover.Keys.Top(rover.TopSpeed), 2, " m/s"));
        var (side, along) = rover.TipAngles;
        ConsoleUi.Readout("Tips over at", float.IsFinite(side) ? $"{side:F0} deg sideways, {along:F0} deg along" : "-",
            "Slope at rest past which the centre of mass passes the outer wheels");
        ConsoleUi.Section("Wheels");
        if (snap == null) ConsoleUi.Hint("Waiting for wheel readings.");
        else if (ImGui.BeginTable("##ooo-rovers-core-wheel-status"u8, 5, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoSavedSettings))
        {
            try
            {
                ImGui.TableSetupColumn("Wheel"u8);
                ImGui.TableSetupColumn("Load N"u8);
                ImGui.TableSetupColumn("Slip %"u8);
                ImGui.TableSetupColumn("Sink mm"u8);
                ImGui.TableSetupColumn("Torque Nm"u8);
                ImGui.TableHeadersRow();
                ReadOnlySpan<WheelMount> mounts = rover.Rig is { } rig ? rig.Wheels : default;
                for (int i = 0; i < snap.Wheels.Length; i++)
                {
                    WheelReport w = snap.Wheels[i];
                    float tread = i < mounts.Length && i < snap.SpinRate.Length ? MathF.Abs(snap.SpinRate[i]) * mounts[i].Wheel.Radius : 0;
                    bool moving = MathF.Abs(snap.ForwardSpeed) >= SlipMinSpeed || tread >= SlipMinSpeed;
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn(); ImGui.Text($"W{i + 1}");
                    ImGui.TableNextColumn(); if (w.Load > 0) ImGui.Text($"{w.Load:F0}"); else ImGui.TextDisabled("Air"u8);
                    ImGui.TableNextColumn(); if (w.Load > 0 && moving) ImGui.Text($"{w.Slip * 100:F0}"); else ImGui.TextDisabled("-"u8);
                    ImGui.TableNextColumn(); if (w.Load > 0) ImGui.Text($"{w.Sinkage * 1000:F0}"); else ImGui.TextDisabled("-"u8);
                    ImGui.TableNextColumn(); if (w.Load > 0) ImGui.Text($"{w.Torque:F0}"); else ImGui.TextDisabled("-"u8);
                }
            }
            finally { ImGui.EndTable(); }
        }

    }

    private const float SlipMinSpeed = 0.1f;
    private static readonly string[] SteerNames = ["Steer", "Crab", "Spin"];

    private static void Aid(RoverInstance rover, string label, string id, DriveAids aid, string tip)
    {
        int level = rover.Assists.Level(aid);
        if (aid == DriveAids.DownhillHold)
        {
            bool on = rover.Assists.Hold;
            if (ConsoleUi.CheckboxRow(label, id, ref on, tip)) rover.Assists = rover.Assists.WithLevel(aid, on ? 1 : 0);
        }
        else if (ConsoleUi.ChoiceRow(label, id, AidLevels, ref level, tip))
            rover.Assists = rover.Assists.WithLevel(aid, level);
    }

    /// <summary>How far the charge left lasts at the present draw and speed.</summary>
    internal static string Range(DrivePower? power, RoverSnapshot? snap)
    {
        if (power == null || !double.IsFinite(power.Energy)) return "no battery";
        float speed = MathF.Abs(snap?.ForwardSpeed ?? 0);
        if (power.Watts < 1 || speed < 0.05f) return "-";
        double metres = power.Energy / power.Watts * speed;
        return metres >= 10000 ? $"{metres / 1000:F0} km" : metres >= 1000 ? $"{metres / 1000:F1} km" : $"{metres:F0} m";
    }

    /// <summary>The core's forward direction over the craft in the editor: an arrow from the core along its +Z.</summary>
    private static void ForwardArrow(PartTree tree, int core)
    {
        if (core < 0 || core >= tree.Parts.Length || Program.Editor is not { } editor) return;
        Part part = tree.Parts[core];
        Camera camera = Program.MainViewport.GetCamera();
        double4x4 space = editor.EditingSpace.GetMatrixAsmb2Ego(camera);
        double4x4 toEgo = part.MatrixAsmb2Ego(in space);
        float2 origin = ImGui.GetMainViewport().Pos;
        float2 a = origin + camera.EgoToScreen(new double3(0, 0, 0).Transform(toEgo));
        float2 b = origin + camera.EgoToScreen(new double3(0, 0, 1.5).Transform(toEgo));
        if (!float.IsFinite(a.X) || !float.IsFinite(b.X) || float2.Distance(a, b) < 4) return;
        ImDrawListPtr draw = ImGui.GetBackgroundDrawList(ImGui.GetMainViewport());
        float2 d = (b - a) / float2.Distance(a, b), n = new(-d.Y, d.X);
        const uint Colour = 0xFF30D0FF;   // amber, ABGR
        draw.AddLine(in a, in b, Colour, 4f);
        float2 l = b - d * 16 + n * 9, r = b - d * 16 - n * 9;
        draw.AddTriangleFilled(in b, in l, in r, Colour);
        draw.AddText(b + n * 12, Colour, "forward");
    }

    private static WeakReference<PartTree>? _motorTree;
    private static int _motorRevision = -1, _motorVersion = -1;
    private static bool _torqueEdited, _rpmEdited, _speedEdited, _changeEdited;

    private static void DrawEditorMotors()
    {
        ConsoleUi.Section("Motor settings", first: true);
        if (Program.Editor?.EditingSpace.Parts is not { } tree || RoverSystem.Registry is not { } registry)
        {
            ConsoleUi.Hint("Add a rover motor to an assembly to tune it here.");
            return;
        }
        var boosts = MotorSettings.Boosts(tree, registry.Catalogue);
        if (boosts.Count == 0)
        {
            ConsoleUi.Hint("Add a rover motor to this assembly to tune it here.");
            return;
        }

        var preview = EditorRoverPreview.For(tree, registry);
        float max = MotorSettings.CruiseCeiling(tree, preview.Built?.Rig, preview.Built?.Layout);
        if (_motorTree == null || !_motorTree.TryGetTarget(out PartTree? prior) || !ReferenceEquals(prior, tree)
            || _motorRevision != preview.Revision || _motorVersion != MotorSettings.Version)
        {
            _motorTree = new(tree);
            _motorRevision = preview.Revision;
            _motorVersion = MotorSettings.Version;
            _editorTorque = boosts.MinTorque;
            _editorRpm = boosts.MinRpm;
            (_editorMaxSpeed, _editorChange) = EditorMotorLimits(tree, registry, preview, max);
            _torqueEdited = _rpmEdited = _speedEdited = _changeEdited = false;
        }
        ConsoleUi.Hint("Changes apply after pressing the action buttons. For one motor, use the part's details.");
        ConsoleUi.Readout("Torque boost", BoostRange(boosts.MinTorque, boosts.MaxTorque));
        ConsoleUi.Readout("RPM boost", BoostRange(boosts.MinRpm, boosts.MaxRpm));
        _torqueEdited |= ConsoleUi.SliderRow("Stall torque", "ooo-rovers-core-rovers-eboost-torque", ref _editorTorque, 1, MotorSpec.MaxTorqueMultiplier, 2, "×");
        _rpmEdited |= ConsoleUi.SliderRow("No-load RPM", "ooo-rovers-core-rovers-eboost-rpm", ref _editorRpm, 1, MotorSpec.MaxSpeedMultiplier, 2, "×",
            "Cruise is 85 percent of no-load speed.");
        if (ConsoleUi.Button("Apply boost", ConsoleUi.FullWidth, id: "ooo-rovers-core-rovers-eboost-apply", enabled: _torqueEdited || _rpmEdited))
        {
            EditorMessage(tree, SetEditorMotors(tree, null, null, _torqueEdited ? _editorTorque : null, _rpmEdited ? _editorRpm : null));
            _motorVersion = MotorSettings.Version;
            _torqueEdited = _rpmEdited = false;
            max = MotorSettings.CruiseCeiling(tree, preview.Built?.Rig, preview.Built?.Layout);
            if (!_speedEdited) (_editorMaxSpeed, _) = EditorMotorLimits(tree, registry, preview, max);
        }
        ConsoleUi.Section("Speed control");
        if (preview.Driven > 0)
        {
            _editorMaxSpeed = Math.Clamp(_editorMaxSpeed, MathF.Min(MotorSettings.LeastSpeed, max), max);
            _speedEdited |= ConsoleUi.DragRow("Cruise limit", "ooo-rovers-core-rovers-emax", ref _editorMaxSpeed, MathF.Min(MotorSettings.LeastSpeed, max), max, 0.05f, 2, " m/s");
        }
        else ConsoleUi.Hint("Connect a wheel to a motor to set a cruise limit.");
        _changeEdited |= ConsoleUi.DragRow("Speed change", "ooo-rovers-core-rovers-echange", ref _editorChange, MotorSettings.LeastChange, MotorSettings.MostChange, 0.02f, 2, " m/s²");
        if (ConsoleUi.Button("Apply speed settings", ConsoleUi.FullWidth, id: "ooo-rovers-core-rovers-eapply", enabled: _speedEdited || _changeEdited))
        {
            EditorMessage(tree, SetEditorMotors(tree, preview.Driven > 0 && _speedEdited ? _editorMaxSpeed : null, _changeEdited ? _editorChange : null));
            _motorVersion = MotorSettings.Version;
            _speedEdited = _changeEdited = false;
        }
        if (ConsoleUi.Button("Reset all motors to default", ConsoleUi.FullWidth, id: "ooo-rovers-core-rovers-ereset"))
        {
            EditorMessage(tree, SetEditorMotors(tree, float.NaN, float.NaN, float.NaN, float.NaN));
            _editorTorque = _editorRpm = 1;
            _motorTree = null;
        }
    }

    /// <summary>Seed editor controls from the limits actually stored on the motors, including saved and mixed values.</summary>
    private static (float Top, float Change) EditorMotorLimits(PartTree tree, RoverRegistry registry, EditorRoverPreview preview, float max)
    {
        float top = max, change = float.MaxValue;
        foreach (Part part in tree.Parts)
            if (MotorSettings.Rated(part, registry.Catalogue) is { } rated)
                change = MathF.Min(change, MotorSettings.Of(part)?.Effective(rated).SpeedChange ?? rated.SpeedChange);

        if (preview.Built is { } built)
            for (int i = 0; i < built.Rig.WheelCount; i++)
            {
                int motorPart = built.Layout.MotorParts[i];
                if (built.Rig.Wheels[i].Motor is not { } rated || (uint)motorPart >= (uint)tree.Parts.Length) continue;
                var saved = MotorSettings.Of(tree.Parts[motorPart]);
                if (saved != null) top = MathF.Min(top, saved.Top(saved.Effective(rated), built.Rig.Wheels[i].Wheel.Radius));
            }
        return (top, change == float.MaxValue ? OutOfOptionsMotor.DefaultSpeedChange : change);
    }

    /// <summary>The settings on every motor of the editor's craft. Main thread.</summary>
    public static string SetEditorMotors(PartTree tree, float? maxSpeed, float? change, float? torqueScale = null, float? rpmScale = null)
    {
        if (RoverSystem.Registry is not { } registry) return "Rovers are not running.";
        var preview = WheelPartMenu.PreviewOf(tree, registry);
        VehicleEditor.SyncHistoryBeforeEditFor(tree);
        int n = MotorSettings.SetAll(tree, registry.Catalogue, preview?.Rig, preview?.Layout, maxSpeed, change, torqueScale, rpmScale);
        if (n > 0)
        {
            tree.HasUnsavedChanges = true;
            VehicleEditor.MarkHistoryStepFor(tree, EditorHistoryAction.PartSettings);
        }
        return $"Settings on {n} motors.";
    }
}
