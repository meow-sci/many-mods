using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Zoomies.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.Zoomies.Rovers;

/// <summary>
/// The rover window (docs/rovers/integration.md, "Window"), Mods menu "zoomies: Rovers": in flight the controlled rover's
/// drive, motor settings, wheels and power; in the editor the craft's setup and motor settings. The ready-made picker
/// opens from either view, and Physics Tuning is a tab.
/// The game's boulder collision setting is shown and can be turned on here; the mod never changes it by itself.
/// </summary>
internal static class RoverWindow
{
    private const string Id = "pregame-rovers", Signature = "MSC-PGR";
    internal const string DriveModeId = "pregame-rovers-drive-mode";
    internal const string TireTracksControlId = "zoomies-tire-tracks";
    private static readonly string[] DriveModes = ["Sticky", "Car"];
    private static readonly string TireTracksHint = $"Global mark limit. Default {TireTracks.DefaultLimit}. 0 disables.";

    public static bool Visible { get; set; }
    internal static bool ShowTuning { get; set; }
    internal const string BuildId = "zoomies-build-rover", TuningId = "zoomies-tuning-tab", RoversId = "zoomies-rovers-tab";
    internal const string StopId = "zoomies-stop-all", ResetHudId = "zoomies-reset-hud";
    private static (Contracts.RoverDesignChoice Design, string Id)[] _pickerDesigns = [];
    private static string? _pendingDesign;

    public static void Toggle() => Visible = !Visible;

    internal static void ToggleTuning()
    {
        ShowTuning = !RoverTuningWindow.Visible;
        if (ShowTuning) Visible = true;
    }

    internal static string DesignButtonId(string name) => "zoomies-design-" + name;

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

    /// <summary>The ready-made rovers shipped in the mod's Vehicles folder whose parts the game has.</summary>
    public static string[] ReadyMade() => [.. Shipped().Where(n => Missing(n).Count == 0)];

    /// <summary>The ready-made rovers the game cannot build, with the parts it lacks.</summary>
    public static List<(string Name, string Why)> NotOffered()
    {
        var list = new List<(string, string)>();
        foreach (string n in Shipped())
            if (Missing(n) is { Count: > 0 } missing)
                list.Add((n, "needs parts the game lacks: " + string.Join(", ", missing)));
        return list;
    }

    internal static DesignCatalog Catalog { get; set; } = null!;

    private static IReadOnlyList<string> Shipped() => Catalog.Names;

    private static readonly Dictionary<string, List<string>> _missing = [];
    private static int _catalogVersion = -1;

    // ModLibrary.AllParts is internal; the game's own missing-part check (PartInstance.CollectMissingParts) reads it.
    private static SerializedCollection<PartTemplate>? AllParts =>
        HarmonyLib.AccessTools.Field(typeof(ModLibrary), "AllParts")?.GetValue(null) as SerializedCollection<PartTemplate>;

    /// <summary>The part ids a design names that the game has not loaded (as UncompressedVehicleSave checks before loading).</summary>
    private static List<string> Missing(string name)
    {
        if (_catalogVersion != Catalog.Version)
        {
            _catalogVersion = Catalog.Version;
            _missing.Clear();
        }
        if (_missing.TryGetValue(name, out var known)) return known;
        var missing = new List<string>();
        try
        {
            string xml = File.ReadAllText(Path.Combine(Catalog.Find(name)!, "vehicle.xml"));
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(xml, "<(?:RootPartRef|PartRef) InstanceOf=\"([^\"]+)\""))
            {
                string id = m.Groups[1].Value;
                PartTemplate? t = AllParts?.Find(KeyHash.Make(id));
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

    public static bool TryLoadReadyMade(string name, out string message, bool openEditor = false)
    {
        if ((!Program.EditorFlag || Program.Editor == null) &&
            (!openEditor || Program.Editor != null || Program.IsEditorOpen || Universe.CurrentSystem == null))
        {
            message = Message = "Open the editor to load a rover.";
            return false;
        }
        if (Catalog.Find(name) is not { } directory)
        {
            message = Message = $"{name} is no longer available as a ready-made rover.";
            return false;
        }
        UncompressedVehicleSave? save = UncompressedVehicleSave.FromDirectory(directory);
        PartTree? tree = save?.Load(Program.MainViewport);
        if (tree == null)
        {
            message = Message = $"{name} could not be loaded.";
            return false;
        }
        // Open the editor exactly as the stock Launch Vehicle menu does, after the design has loaded.
        if (Program.Editor == null)
        {
            Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
            Program.ControlledVehicle = null;
            Program.EditorFlag = true;
        }
        var editor = Program.Editor;
        // It takes the craft's place (undo brings the old one back), rather than joining it as a loose group.
        if (editor.EditingSpace.Parts?.Root is { } root) editor.DeletePart(root);
        editor.LoadVehicle(tree);
        // Deleting the previous main tree can focus a pre-existing loose group. Keep the new rover in focus.
        if (!ReferenceEquals(editor.EditingSpace.Parts, tree)) editor.SetFocusedTree(tree);
        message = $"Loaded {name}.";
        EditorMessage(tree, message);
        return true;
    }

    /// <summary>What the editor's craft lacks or has as a rover (the Setup section and the harness).</summary>
    public static List<string> EditorSetup(out int wheels, out int driven)
    {
        var lines = new List<string>();
        wheels = driven = 0;
        if (RoverSystem.Registry is not { } registry) { lines.Add("Rovers are not running."); return lines; }
        if (!Program.EditorFlag || Program.Editor?.EditingSpace.Parts is not { } tree) { lines.Add("No craft in the editor."); return lines; }
        RoverLayout? layout = PartScan.Scan(tree.Parts, registry.Parts);
        if (layout == null) { lines.Add("No rover wheel on this craft."); return lines; }
        var warnings = new List<string>();
        RoverRig rig = PartScan.PreviewRig(tree, registry.Catalogue, layout, warnings, out _);
        wheels = rig.WheelCount;
        foreach (var w in rig.Wheels) if (w.Motor is not null) driven++;
        lines.Add($"{layout.Wheels.Length} {(layout.Wheels.Length == 1 ? "wheel" : "wheels")} found, {wheels} in the rig, {driven} driven; "
            + $"{layout.Cores} {(layout.Cores == 1 ? "core" : "cores")}, {layout.Batteries} {(layout.Batteries == 1 ? "battery" : "batteries")}, "
            + $"{layout.Motors} {(layout.Motors == 1 ? "motor" : "motors")}, {layout.Suspensions} {(layout.Suspensions == 1 ? "suspension" : "suspensions")}.");
        if (layout.Cores > 0 && layout.Batteries == 0) lines.Add("No battery: the core's own charge only.");
        if (wheels == 1) lines.Add("One wheel only: it will not stand.");
        if (layout.Cores > 0 && driven == 0 && wheels > 0) lines.Add("No wheel has a motor: it rolls but cannot drive.");
        int rockers = 0;
        foreach (PlacedPart p in layout.Parts)
            if (registry.Catalogue.Suspension(p.PartId) is { Kind: SuspensionKind.RockerBogie }) rockers++;
        if (rockers % 2 == 1) lines.Add("A rocker-bogie without its partner on the other side.");
        lines.AddRange(warnings);
        return lines;
    }

    private static float _maxSpeed = 2, _change = 1, _limit;
    private static float _editorTorque = 1, _editorRpm = 1;

    private static string BoostRange(float min, float max) => min == max ? $"{min:0.##}×" : $"{min:0.##}–{max:0.##}×";

    /// <summary>The OnDrawUiViewports postfix: never lets an exception into the game's frame.</summary>
    public static void DrawSafe()
    {
        try
        {
            Draw();
            // The popup is fully closed before changing the editor or active vehicle.
            if (_pendingDesign is { } design)
            {
                _pendingDesign = null;
                try { TryLoadReadyMade(design, out _, openEditor: true); }
                catch (Exception ex) { Message = ex.Message; }
            }
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }

    public static void Draw()
    {
        if (!Visible) return;
        bool open = true;
        ConsoleUi.PlaceFirstUse(0.02f, 0.12f, new float2(0f, 0f));   // left: the game's orbit gauges sit top right
        if (!ConsoleStyle.BeginWindow(Id, "ROVERS", Signature, ref open, ConsoleUi.InitialSize(30, 34),
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (!open) Visible = false;
            return;
        }
        try
        {
            ConsoleStyle.BeginBody("pregame-rovers-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                DrawTabs();
                float actionsHeight = ConsoleWidgets.ButtonHeight + ImGui.GetStyle().ItemSpacing.Y;
                bool page = ImGui.BeginChild("##zoomies-page"u8, new float2(0, -actionsHeight));
                try
                {
                    if (page)
                    {
                        if (ShowTuning) RoverTuningWindow.DrawBody();
                        else DrawRovers();
                    }
                }
                finally { ImGui.EndChild(); }
                DrawActions();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            ConsoleStyle.FooterStatus(Message.Length > 0 ? Message : (RoverSystem.Registry == null ? "Rovers are not running." : "Ready"), pending: false);
            ConsoleStyle.EndFooter();
        }
        finally { ConsoleStyle.EndWindow(); }
        if (!open) Visible = false;
    }

    private static void DrawTabs()
    {
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("Rovers", width, ShowTuning ? ConsoleButton.Normal : ConsoleButton.Primary,
                id: RoversId)) ShowTuning = false;
        ImGui.SameLine();
        if (ConsoleUi.Button("Physics Tuning", width, ShowTuning ? ConsoleButton.Primary : ConsoleButton.Normal,
                id: TuningId)) ShowTuning = true;
    }

    private static void DrawActions()
    {
        float width = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("Stop All Rovers", width, id: StopId))
        {
            RoverSystem.StopAllRovers();
            Message = "All rover set speeds cleared.";
        }
        ImGui.SameLine();
        if (ConsoleUi.Button("Reset HUD Position", width, id: ResetHudId))
        {
            RoverSystem.ResetHudPlace();
            Message = "Rover HUD position reset.";
        }
    }

    private static void DrawRovers()
    {
        DrawDesignPicker();
        if (Program.EditorFlag) DrawEditor();
        else DrawFlight();
        ConsoleUi.Section("Tire tracks");
        int marks = TireTracks.Limit;
        ImGui.SetNextItemWidth(ConsoleUi.FullWidth);
        if (ImGui.SliderInt("##zoomies-tire-tracks"u8, ref marks, 0, TireTracks.MaxLimit, "%d marks"u8))
            TireTracks.SetLimit(marks, persist: false);
        if (ImGui.IsItemDeactivatedAfterEdit()) TireTracks.SetLimit(marks, persist: true);
        if (ConsoleTrace.Enabled)
            ConsoleTrace.Record(TireTracksControlId, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        ConsoleUi.Hint(TireTracksHint);
        ConsoleUi.Section("Boulders");
        if (GameSettings.Current.Simulation.GroundClutterCollisions)
            ConsoleUi.Hint("Boulders are solid (the game's [Experimental] Enable Collisions is on).");
        else
        {
            ConsoleUi.Warning("Boulders are not solid: the game's [Experimental] Enable Collisions is off, so rovers drive through them.");
            if (ConsoleUi.Button("Turn collisions on and save", ConsoleUi.FullWidth, id: "pregame-rovers-collisions")) TurnCollisionsOn();
        }
    }

    private static void DrawDesignPicker()
    {
        bool inEditor = Program.EditorFlag && Program.Editor != null;
        if (ConsoleUi.Button("Build Ready-made Rover", ConsoleUi.FullWidth, ConsoleButton.Primary, id: BuildId,
                enabled: inEditor || (Program.Editor == null && Universe.CurrentSystem != null)))
        {
            _pickerDesigns = RoverSystem.Service?.Designs().Select(d => (d, DesignButtonId(d.Name))).ToArray() ?? [];
            ImGui.OpenPopup("##zoomies-ready-made"u8);
        }

        if (!ImGui.IsPopupOpen("##zoomies-ready-made"u8)) return;
        float width = MathF.Min(ImGui.GetMainViewport().WorkSize.X * .85f, 23 * ImGui.GetFontSize());
        ImGui.SetNextWindowSizeConstraints(new float2(width, 0), new float2(width, ImGui.GetMainViewport().WorkSize.Y * .8f));
        if (!ImGui.BeginPopup("##zoomies-ready-made"u8)) return;
        try
        {
            ConsoleUi.Section("Ready-made rovers", first: true);
            ConsoleUi.Hint(inEditor
                ? "Loading replaces the current assembly. Undo twice to restore the previous craft."
                : "Pick a rover to open in the vehicle editor.");
            foreach (var (design, id) in _pickerDesigns)
            {
                if (ConsoleUi.Button(design.Name, ConsoleUi.FullWidth, id: id,
                        enabled: design.Obstacle == null, tip: design.Obstacle))
                {
                    _pendingDesign = design.Name;
                    ImGui.CloseCurrentPopup();
                }
            }
        }
        finally { ImGui.EndPopup(); }
    }

    public static string TurnCollisionsOn()
    {
        GameSettings.Current.Simulation.GroundClutterCollisions = true;
        GameSettings.Current.Save();
        return Message = "Boulder collisions on and saved.";
    }

    private static void DrawFlight()
    {
        RoverInstance? shown = RoverControl.Current?.Rover ?? RoverControl.Showing?.Rover;
        if (shown is null || shown.Vehicle.IsDisposed)
        {
            ConsoleUi.Section("Drive", first: true);
            ConsoleUi.Hint("Take control of a rover to drive it here.");
            return;
        }
        RoverInstance rover = shown;
        HudText.Blocked why = RoverControl.Showing is { } s && ReferenceEquals(s.Rover, rover) ? s.Why : HudText.Blocked.None;
        RoverSnapshot? snap = rover.Latest;
        ConsoleUi.Section("Drive", first: true);
        bool on = rover.PowerOn;
        if (ConsoleUi.CheckboxRow("Power", "pregame-rovers-power", ref on, "T"))
            RoverSystem.Service?.TrySetPower(rover.Vehicle.Id, on ? Contracts.RoverPower.On : Contracts.RoverPower.Off);
        ConsoleUi.Readout("Drives", HudText.ReasonLine(why), "Why the keys do nothing: power, signal, crew, switch, wheels");
        int driveMode = (int)rover.DriveMode;
        if (ConsoleUi.ChoiceRow("Drive mode", DriveModeId, DriveModes, ref driveMode,
            "Sticky holds the speed you set with W or S. Car coasts when you release both keys. H, N and the speed bar set a target in either mode."))
            rover.DriveMode = (DriveMode)driveMode;
        ConsoleUi.Readout("Set speed", rover.Coasting ? "Coasting" : ConsoleUi.Number(rover.Keys.SetSpeed, 2, " m/s"));
        ConsoleUi.Readout("Speed", ConsoleUi.Number(snap?.ForwardSpeed ?? 0, 2, " m/s"));
        ConsoleUi.Readout("Top", ConsoleUi.Number(rover.Keys.Top(rover.TopSpeed), 2, " m/s"));
        ConsoleUi.Readout("Driven", ConsoleUi.Number(rover.Distance, 0, " m"));
        _limit = rover.Keys.Limit;
        if (ConsoleUi.DragRow("Limit", "pregame-rovers-limit", ref _limit, 0, 100, 0.05f, 2, " m/s", "0: none")) rover.Keys.Limit = MathF.Max(_limit, 0);
        var (side, along) = rover.TipAngles;
        ConsoleUi.Readout("Tips over at", float.IsFinite(side) ? $"{side:F0} deg sideways, {along:F0} deg along" : "-",
            "Slope at rest past which the centre of mass passes the outer wheels");

        ConsoleUi.Section("Steering and aids");
        int mode = ConsoleUi.ActionRow("A and D", SteerNames[(int)rover.SteerKeys], "pregame-rovers-steer", SteerNames);
        if (mode >= 0) rover.SteerKeys = (SteerKeys)mode;
        Aid(rover, "Traction limit", "pregame-rovers-aid-traction", DriveAids.TractionLimit, "Motors back off before the wheels spin (Shift lifts it while held)");
        Aid(rover, "Steering limit", "pregame-rovers-aid-steer", DriveAids.SteeringLimit, "Less steering at speed, so the rover does not tip in a turn");
        Aid(rover, "Downhill hold", "pregame-rovers-aid-hold", DriveAids.DownhillHold, "Brakes hold the rover standing on a slope");

        ConsoleUi.Section("Motor settings");
        if (RoverSystem.Registry is { } registry)
        {
            var boosts = MotorSettings.Boosts(rover.Vehicle.Parts, registry.Catalogue);
            float torque = boosts.MinTorque, rpm = boosts.MinRpm;
            ConsoleUi.Readout("Current boost", $"{BoostRange(boosts.MinTorque, boosts.MaxTorque)} torque / {BoostRange(boosts.MinRpm, boosts.MaxRpm)} RPM");
            if (ConsoleUi.SliderRow("Stall torque", "pregame-rovers-boost-torque", ref torque, 1, MotorSpec.MaxTorqueMultiplier, 2, "×",
                    "All motors: multiple of rated stall torque. One is the rated setting."))
                rover.SetMotorSettings(null, null, torqueScale: torque);
            if (ConsoleUi.SliderRow("No-load RPM", "pregame-rovers-boost-rpm", ref rpm, 1, MotorSpec.MaxSpeedMultiplier, 2, "×",
                    "All motors: multiple of rated no-load RPM; cruise is 85 percent."))
                rover.SetMotorSettings(null, null, rpmScale: rpm);
        }
        _maxSpeed = rover.TopSpeed;
        float max = MotorSettings.CruiseCeiling(rover.Vehicle.Parts, rover.Rig, rover.RigLayout);
        if (ConsoleUi.DragRow("Cruise limit", "pregame-rovers-max", ref _maxSpeed, MathF.Min(MotorSettings.LeastSpeed, max), max, 0.05f, 2, " m/s",
                "All driven motors: the highest set speed they drive the rover at"))
            rover.SetMotorSettings(_maxSpeed, null);
        _change = rover.SpeedChange;
        if (ConsoleUi.DragRow("Speed change", "pregame-rovers-change", ref _change, MotorSettings.LeastChange, MotorSettings.MostChange, 0.02f, 2,
                " m/s²", "How fast W and S change the set speed; Shift three times that"))
            rover.SetMotorSettings(null, _change);
        if (ConsoleUi.Button("Back to the parts' own", ConsoleUi.FullWidth, id: "pregame-rovers-reset"))
            rover.SetMotorSettings(float.NaN, float.NaN, float.NaN, float.NaN);

        ConsoleUi.Section("Wheels");
        if (snap == null) ConsoleUi.Hint("Not on the ground yet.");
        else
        {
            // Slip means nothing at rest: shown only while the rover or a tread moves, as the HUD's lamp.
            ReadOnlySpan<WheelMount> mounts = rover.Rig is { } rig ? rig.Wheels : default;
            for (int i = 0; i < snap.Wheels.Length; i++)
            {
                WheelReport w = snap.Wheels[i];
                float tread = i < mounts.Length && i < snap.SpinRate.Length ? MathF.Abs(snap.SpinRate[i]) * mounts[i].Wheel.Radius : 0;
                bool moving = MathF.Abs(snap.ForwardSpeed) >= SlipMinSpeed || tread >= SlipMinSpeed;
                ConsoleUi.Readout($"Wheel {i + 1}", w.Load > 0
                    ? $"{w.Load:F0} N, {(moving ? $"slip {w.Slip * 100:F0} %, " : "")}sinks {w.Sinkage * 1000:F0} mm, {w.Torque:F0} N m"
                    : "in the air");
            }
        }

        ConsoleUi.Section("Power");
        DrivePower? power = RoverControl.PowerOfRover(rover);
        ConsoleUi.Readout("Motors draw", ConsoleUi.Number(power?.Watts ?? 0, 0, " W"));
        ConsoleUi.Readout("Battery", power is { } p && float.IsFinite(p.Charge) ? ConsoleUi.Number(p.Charge * 100, 0, " %") : "none");
        ConsoleUi.Readout("Range at this rate", Range(power, snap), "Distance the charge left lasts at the present draw and speed");
        if (power is { Out: true }) ConsoleUi.Warning("No charge reaches the motors.");
        if (rover.SwitchedOff) ConsoleUi.Warning("The simulation gave up on this rover: switch it off and on (T).");
    }

    private const float SlipMinSpeed = 0.1f;
    private static readonly string[] SteerNames = ["Steer", "Crab", "Spin"];

    private static void Aid(RoverInstance rover, string label, string id, DriveAids aid, string tip)
    {
        bool on = (rover.Aids & aid) != 0;
        if (ConsoleUi.CheckboxRow(label, id, ref on, tip)) rover.Aids = on ? rover.Aids | aid : rover.Aids & ~aid;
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

    private static void DrawEditor()
    {
        ConsoleUi.Section("Setup", first: true);
        List<string> setup = EditorSetup(out int wheels, out int driven);
        foreach (string line in setup) ConsoleUi.Hint(line);
        if (wheels > 0 && Program.Editor?.EditingSpace.Parts is { } arrowTree && RoverSystem.Registry is { } reg
            && PartScan.Scan(arrowTree.Parts, reg.Parts) is { Core: >= 0 } arrowLayout)
        {
            ForwardArrow(arrowTree, arrowLayout.Core);
            ConsoleUi.Hint("The amber arrow shows the core's forward: W drives that way.");
        }
        if (Program.Editor?.EditingSpace.Parts is { } tree && RoverSystem.Registry is { } registry)
        {
            var boosts = MotorSettings.Boosts(tree, registry.Catalogue);
            if (boosts.Count > 0)
            {
                ConsoleUi.Section("Motor settings (all motors)");
                ConsoleUi.Readout("Current boost", $"{BoostRange(boosts.MinTorque, boosts.MaxTorque)} torque / {BoostRange(boosts.MinRpm, boosts.MaxRpm)} RPM");
                ConsoleUi.SliderRow("Stall torque", "pregame-rovers-eboost-torque", ref _editorTorque, 1, MotorSpec.MaxTorqueMultiplier, 2, "×");
                ConsoleUi.SliderRow("No-load RPM", "pregame-rovers-eboost-rpm", ref _editorRpm, 1, MotorSpec.MaxSpeedMultiplier, 2, "×",
                    "Cruise is 85 percent of no-load speed.");
                if (ConsoleUi.Button("Apply boost", ConsoleUi.FullWidth, id: "pregame-rovers-eboost-apply"))
                    EditorMessage(tree, SetEditorMotors(tree, null, null, _editorTorque, _editorRpm));
                if (WheelPartMenu.PreviewOf(tree, registry) is { } preview)
                {
                    float max = MotorSettings.CruiseCeiling(tree, preview.Rig, preview.Layout);
                    _maxSpeed = Math.Clamp(_maxSpeed, MathF.Min(MotorSettings.LeastSpeed, max), max);
                    ConsoleUi.DragRow("Cruise limit", "pregame-rovers-emax", ref _maxSpeed, MathF.Min(MotorSettings.LeastSpeed, max), max, 0.05f, 2, " m/s");
                }
                ConsoleUi.DragRow("Speed change", "pregame-rovers-echange", ref _change, MotorSettings.LeastChange, MotorSettings.MostChange, 0.02f, 2, " m/s²");
                if (ConsoleUi.Button("Put on all motors", ConsoleUi.FullWidth, id: "pregame-rovers-eapply"))
                    EditorMessage(tree, SetEditorMotors(tree, driven > 0 ? _maxSpeed : null, _change));
                if (ConsoleUi.Button("Back to the parts' own", ConsoleUi.FullWidth, id: "pregame-rovers-ereset"))
                {
                    EditorMessage(tree, SetEditorMotors(tree, float.NaN, float.NaN, float.NaN));
                    _editorTorque = _editorRpm = 1;
                }
            }
        }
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
