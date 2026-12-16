using System.Globalization;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The HUD's texts and its fixed layout (docs/rovers/integration.md, "HUD"). Every value has a column sized from the
/// widest text it can ever show, so the window never changes size when the values change; lamps keep their places
/// and only change colour. Game free: text is measured through a function, so the layout is tested without ImGui.
/// </summary>
internal static class HudText
{
    public const string SpeedLabel = "Speed", SetLabel = "Set", MotorLabel = "Motor", TurnLabel = "Turn";

    /// <summary>The widest value of each row and the widest lamp texts.</summary>
    public static readonly string[] WidestValues = ["-888.88 m/s", "-88888 rpm", "8888.8 m right", "straight", "spot"];
    public static readonly string[] Lamps = ["BRAKE", "SLIP", "AIR 88", "PWR 100%", "CLOCK 8888x"];

    public static string Speed(float metresPerSecond) => Clamp(metresPerSecond, 888.88f).ToString("0.00", CultureInfo.InvariantCulture) + " m/s";

    public static string Rpm(float rpm) => Clamp(rpm, 88888).ToString("0", CultureInfo.InvariantCulture) + " rpm";

    /// <summary>The turn: "spot" on the spot, "straight" above 500 m radius, else the radius and side.</summary>
    public static string Turn(bool spot, float curvature)
    {
        if (spot) return "spot";
        if (!float.IsFinite(curvature) || MathF.Abs(curvature) < 1 / 500f) return "straight";
        float radius = MathF.Min(1 / MathF.Abs(curvature), 500);
        return radius.ToString("0.0", CultureInfo.InvariantCulture) + (curvature > 0 ? " m right" : " m left");
    }

    public static string Air(int wheelsOff) => wheelsOff > 0 ? "AIR " + Math.Min(wheelsOff, 88).ToString(CultureInfo.InvariantCulture) : "AIR";

    public static string Power(float charge) => float.IsFinite(charge) ? $"PWR {Math.Clamp(charge, 0, 1) * 100:0}%" : "PWR";

    public static string Clock(double pace) => double.IsFinite(pace) ? $"CLOCK {Math.Min(pace, 8888):0}x" : "CLOCK";

    private static float Clamp(float value, float limit) => float.IsFinite(value) ? Math.Clamp(value, -limit, limit) : 0;

    /// <summary>The fixed layout for a font: label column, value column, and one slot per lamp, all in pixels.</summary>
    public readonly record struct Layout(float LabelWidth, float ValueWidth, float[] LampWidths, float Gap)
    {
        public float TextWidth => LabelWidth + Gap + ValueWidth;
        public float LampsWidth => LampWidths.Sum() + Gap * (LampWidths.Length - 1);
    }

    public static Layout Measure(Func<string, float> width, float gap)
    {
        float label = new[] { SpeedLabel, SetLabel, MotorLabel, TurnLabel }.Max(width);
        float value = WidestValues.Max(width);
        float[] lamps = Lamps.Select(width).ToArray();
        return new Layout(label, value, lamps, gap);
    }
}
