using System.Text.Json;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

internal static class RoverTuningWindow
{
    internal const string SpeedGripId = "rover-physics-speed-grip";
    internal const string ResetSpeedGripId = "rover-physics-speed-grip-reset";
    internal const string ProfileId = "rover-physics-profile";
    internal const string GripId = "rover-physics-grip";
    internal const string ResponseId = "rover-physics-response";
    internal const string SteeringId = "rover-physics-steering";
    internal const string ResetId = "rover-physics-reset";

    private static readonly string[] ProfileNames = ["Earth", "Moon", "Mars"];
    private static readonly RoverTuning[] Profiles = [RoverTuning.Default, RoverTuning.Default, RoverTuning.Default];
    private static int _profile;
    internal static bool Visible => RoverWindow.Visible && RoverWindow.ShowTuning;
    internal static int FrameDrawn { get; private set; } = -1;
    internal static string Selected => ProfileNames[_profile];
    private static float _speedGrip = RoverTuning.DefaultSpeedGrip;
    private static string SettingsPath => Path.Combine(KSA.Constants.DocumentsFolderPath, "ooo-rovers-core", "physics.json");
    private sealed record Settings(float SpeedGrip = RoverTuning.DefaultSpeedGrip);
    internal static RoverTuning Values => Profiles[_profile] with { SpeedGrip = _speedGrip };

    internal static RoverTuning For(SoilDef soil) =>
        Profiles[soil.Id switch { "luna" => 1, "mars" => 2, _ => 0 }] with { SpeedGrip = _speedGrip };

    internal static void LoadSettings(Action<string> log)
    {
        _speedGrip = RoverTuning.DefaultSpeedGrip;
        try
        {
            if (File.Exists(SettingsPath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) is { } settings)
                _speedGrip = Math.Clamp(settings.SpeedGrip, RoverTuning.MinPlayerSpeedGrip, RoverTuning.MaxSpeedGrip);
        }
        catch (Exception ex) { log("rover physics settings: " + ex.Message); }
    }

    private static void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings(_speedGrip)));
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
    }

    internal static void Reset()
    {
        RoverWindow.ShowTuning = false;
        _profile = 0;
        FrameDrawn = -1;
        Array.Fill(Profiles, RoverTuning.Default);
    }

    internal static void DrawBody()
    {
        FrameDrawn = ImGui.GetFrameCount();
        ConsoleUi.Section("All rovers", first: true);
        const float percent = 100f / RoverTuning.DefaultSpeedGrip;
        float speedGrip = _speedGrip * percent;
        if (ConsoleUi.SliderRow("Grip at speed", SpeedGripId, ref speedGrip,
                RoverTuning.MinPlayerSpeedGrip * percent, RoverTuning.MaxSpeedGrip * percent,
                decimals: 0, unit: "%", tip: "Sideways grip on soil at driving speed. 100% gives five times the low-speed stiffness."))
            _speedGrip = speedGrip / percent;
        bool save = ConsoleUi.LastReleased;
        ConsoleUi.Hint("Saved for all rovers. Sideways grip builds from 1 to 6 m/s on the Moon and later in stronger gravity.");
        if (ConsoleUi.Button("Reset grip at speed", ConsoleUi.FullWidth, id: ResetSpeedGripId))
        {
            _speedGrip = RoverTuning.DefaultSpeedGrip;
            save = true;
        }
        if (save) SaveSettings();

        ConsoleUi.Section("Session adjustments");
        ConsoleUi.Hint("Applies to this terrain for the current session.");
        ConsoleUi.ChoiceRow("Terrain profile", ProfileId, ProfileNames, ref _profile);
        ConsoleUi.Gap();

        var values = Values;
        float grip = values.LateralGrip, response = values.LateralResponse, steering = values.SteeringAtSpeed * 100f;
        bool changed = ConsoleUi.SliderRow("Lateral grip", GripId, ref grip, RoverTuning.MinGrip, RoverTuning.MaxGrip,
            unit: "x", tip: "Maximum force the terrain can hold across the tread.");
        changed |= ConsoleUi.SliderRow("Grip response", ResponseId, ref response, RoverTuning.MinResponse, RoverTuning.MaxResponse,
            unit: "x", tip: "How quickly lateral force builds as a tire starts to slide.");
        changed |= ConsoleUi.SliderRow("Steering at speed", SteeringId, ref steering, RoverTuning.MinSteering * 100, RoverTuning.MaxSteering * 100,
            decimals: 0, unit: "%", tip: "Raise this for tighter assisted turns. STEER 3 applies the full rollover limit.");
        if (changed) Profiles[_profile] = new RoverTuning(grip, response, steering * 0.01f);
        if (ConsoleUi.Button("Reset profile", ConsoleUi.FullWidth, id: ResetId)) Profiles[_profile] = RoverTuning.Default;

        if (Program.ControlledVehicle is { } vehicle && RoverSystem.Registry?.Find(vehicle)?.Latest is { Solved: true } snapshot)
        {
            float speed = MathF.Sqrt(snapshot.ForwardSpeed * snapshot.ForwardSpeed + snapshot.SideSpeed * snapshot.SideSpeed);
            float angle = MathF.Atan2(MathF.Abs(snapshot.SideSpeed), MathF.Abs(snapshot.ForwardSpeed)) * (180f / MathF.PI);
            ConsoleUi.Readout("Sideslip", speed >= 0.5f && snapshot.WheelsTouching > 0
                ? $"{ConsoleUi.Number(angle, 1)} deg at {ConsoleUi.Number(speed, 1)} m/s" : "—");
        }
    }
}
