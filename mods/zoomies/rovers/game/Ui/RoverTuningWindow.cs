using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Zoomies.Rovers.Physics;
using MeowSci.Ui;

namespace MeowSci.Zoomies.Rovers;

internal static class RoverTuningWindow
{
    internal const string Title = "Rover Physics Tuning";
    internal const string ProfileId = "rover-physics-profile";
    internal const string GripId = "rover-physics-grip";
    internal const string ResponseId = "rover-physics-response";
    internal const string SteeringId = "rover-physics-steering";
    internal const string ResetId = "rover-physics-reset";
    private const string WindowId = "pregame-rover-physics";

    private static readonly string[] ProfileNames = ["Earth", "Moon", "Mars"];
    private static readonly RoverTuning[] Profiles = [RoverTuning.Default, RoverTuning.Default, RoverTuning.Default];
    private static int _profile;
    internal static bool Visible;
    internal static int FrameDrawn { get; private set; } = -1;
    internal static string Selected => ProfileNames[_profile];
    internal static RoverTuning Values => Profiles[_profile];

    internal static RoverTuning For(SoilDef soil) => Profiles[soil.Id switch { "luna" => 1, "mars" => 2, _ => 0 }];

    internal static void Reset()
    {
        Visible = false;
        _profile = 0;
        FrameDrawn = -1;
        Array.Fill(Profiles, RoverTuning.Default);
    }

    internal static void Draw()
    {
        if (!Visible) return;
        ConsoleUi.PlaceFirstUse(0.58f, 0.16f, new float2(0.5f, 0f));
        if (!ConsoleStyle.BeginWindow(WindowId, Title, "", ref Visible, ConsoleUi.InitialSize(34, 18),
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) return;
        try
        {
            ConsoleStyle.BeginBody(WindowId + "-body");
            ConsoleStyle.PushWidgetStyle();
            try { DrawBody(); }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    private static void DrawBody()
    {
        FrameDrawn = ImGui.GetFrameCount();
        ConsoleUi.ChoiceRow("Terrain profile", ProfileId, ProfileNames, ref _profile);
        ConsoleUi.Gap();

        var values = Values;
        float grip = values.LateralGrip, response = values.LateralResponse, steering = values.SteeringAtSpeed * 100f;
        bool changed = ConsoleUi.SliderRow("Lateral grip", GripId, ref grip, RoverTuning.MinGrip, RoverTuning.MaxGrip,
            unit: "x", tip: "Maximum force the terrain can hold across the tread.");
        changed |= ConsoleUi.SliderRow("Grip response", ResponseId, ref response, RoverTuning.MinResponse, RoverTuning.MaxResponse,
            unit: "x", tip: "How quickly lateral force builds as a tire starts to slide.");
        changed |= ConsoleUi.SliderRow("Steering at speed", SteeringId, ref steering, RoverTuning.MinSteering * 100, 100,
            decimals: 0, unit: "%", tip: "Share of the normal steering cap. Requires the Steering limit aid.");
        if (changed) Profiles[_profile] = new RoverTuning(grip, response, steering * 0.01f);
        if (ConsoleUi.Button("Reset profile", ConsoleUi.FullWidth, id: ResetId)) Profiles[_profile] = RoverTuning.Default;

        if (Program.ControlledVehicle is { } vehicle && RoverSystem.Registry?.Find(vehicle)?.Latest is { Solved: true } snapshot)
        {
            float speed = MathF.Sqrt(snapshot.ForwardSpeed * snapshot.ForwardSpeed + snapshot.SideSpeed * snapshot.SideSpeed);
            float angle = MathF.Atan2(MathF.Abs(snapshot.SideSpeed), MathF.Abs(snapshot.ForwardSpeed)) * (180f / MathF.PI);
            ConsoleUi.Readout("Sideslip", speed >= 0.5f && snapshot.WheelsTouching > 0
                ? $"{ConsoleUi.Number(angle, 1)} deg at {ConsoleUi.Number(speed, 1)} m/s" : "—");
        }
        ConsoleUi.Hint("Live for this session. Grip applies to terrain.");
    }
}
