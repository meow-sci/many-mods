using System.Globalization;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The HUD's texts and its fixed layout (docs/rovers/integration.md, "HUD"). Every value has a column sized from the
/// widest text it can ever show, so the window never changes size when the values change; lamps keep their places
/// and only change colour. Game free: text is measured through a function, so the layout is tested without ImGui.
/// </summary>
internal static class HudText
{
    public const string SpeedLabel = "SPEED m/s", SetLabel = "SET m/s";

    public static string Speed(float metresPerSecond) => MathF.Abs(metresPerSecond) < .005f
        ? "0.00" : Clamp(metresPerSecond, 888.88f).ToString("0.00", CultureInfo.InvariantCulture);

    public static string Rpm(float rpm) => Clamp(rpm, 88888).ToString("0", CultureInfo.InvariantCulture) + " rpm";

    /// <summary>What the steering input does, with a radius for ordinary turns up to 500 m.</summary>
    public static string Turn(bool spot, float curvature, float crab = 0)
    {
        if (spot) return "Pivot";
        if (!float.IsFinite(curvature) || MathF.Abs(curvature) < 1 / 500f)
            return crab > 0 ? "Crab R" : crab < 0 ? "Crab L" : "Straight";
        float radius = MathF.Min(1 / MathF.Abs(curvature), 500);
        return (curvature > 0 ? "R " : "L ") + radius.ToString("0.0", CultureInfo.InvariantCulture) + " m";
    }

    public static string Air(int wheelsOff) => wheelsOff > 0 ? "AIR " + Math.Min(wheelsOff, 88).ToString(CultureInfo.InvariantCulture) : "AIR";

    public static string Power(float charge) => float.IsFinite(charge) ? $"PWR {Math.Clamp(charge, 0, 1) * 100:0}%" : "PWR";

    /// <summary>Why the controlled rover does not drive, in the order the player has to fix it.</summary>
    public enum Blocked { None, NoPower, NoSignal, NoDriver, SwitchedOff, WheelsUp }

    /// <summary>
    /// The first reason the rover does not drive: its battery is flat; the game leaves an uncrewed rover out of comms range
    /// only attitude control (<paramref name="signalLost"/>); nobody able drives it (no able kitten in a seat, no powered core:
    /// the game's control is none); it is switched off; it does not stand on its wheels.
    /// </summary>
    public static Blocked Why(bool powerOut, bool signalLost, bool controllable, bool switchedOn, bool onWheels) =>
        powerOut ? Blocked.NoPower
        : signalLost ? Blocked.NoSignal
        : !controllable ? Blocked.NoDriver
        : !switchedOn ? Blocked.SwitchedOff
        : !onWheels ? Blocked.WheelsUp
        : Blocked.None;

    /// <summary>The message that takes the place of motor speed and steering when the rover cannot drive.</summary>
    public static string Reason(Blocked why) => why switch
    {
        Blocked.NoPower => "NO POWER  Battery empty",
        Blocked.NoSignal => "NO SIGNAL  Out of range",
        Blocked.NoDriver => "NO DRIVER OR ACTIVE CORE",
        Blocked.SwitchedOff => "OFF  Press T to start",
        Blocked.WheelsUp => "WHEELS OFF THE GROUND",
        _ => "",
    };

    /// <summary>The rover window's sentence for a reason.</summary>
    public static string ReasonLine(Blocked why) => why switch
    {
        Blocked.NoPower => "No: the battery is flat",
        Blocked.NoSignal => "No: signal lost, out of comms range (attitude only)",
        Blocked.NoDriver => "No: no crew able to drive and no powered core",
        Blocked.SwitchedOff => "No: switched off (T)",
        Blocked.WheelsUp => "No: its wheels are off the ground",
        _ => "Yes",
    };

    public static readonly Blocked[] AllBlocked = Enum.GetValues<Blocked>();

    public static string Clock(double pace) => double.IsFinite(pace) ? $"{Math.Clamp(pace, 0, 8888):0}x" : "";

    private static float Clamp(float value, float limit) => float.IsFinite(value) ? Math.Clamp(value, -limit, limit) : 0;

    /// <summary>Two speed columns, a force column, status row and a full-height throttle target. All sizes in pixels.</summary>
    public readonly record struct Layout(float Em, float Small, float Large, float Column, float[] LampWidths)
    {
        public float Gap => .45f * Em;
        public float BarWidth => 1.5f * Em;
        public float BodyWidth => 2 * Column + Gap;
        public float ForceOffset => BodyWidth + Gap;
        public float ForceWidth => 5.3f * Em;
        public float BodyHeight => 6.65f * Em;
        public float ButtonHeight => 1.45f * Em;
        public float Width => MathF.Ceiling(BarWidth + ForceOffset + ForceWidth + 3 * Gap);
        public float Height => MathF.Ceiling(BodyHeight + 2 * Gap);
    }

    public static Layout Measure(Func<string, float, float> width, float em)
    {
        float small = MathF.Round(.85f * em), large = MathF.Round(1.5f * em);
        float W(string text) => width(text, small);
        float[] lamps = [W("PWR 100%"), W("SLIP"), W("AIR 88"), W("8888x") + em];
        float column = MathF.Max(width("-888.88", large), MathF.Max(W(SpeedLabel), W(SetLabel) + em));
        column = MathF.Max(column, MathF.Max(W("-88888 rpm"), MathF.Max(W("R 888.8 m"), W("Straight")) + 1.6f * em));
        column = MathF.Max(column, AllBlocked.Select(Reason).Max(W) / 2);
        column = MathF.Max(column, (lamps.Sum() + .9f * em) / 2);
        return new Layout(em, small, large, MathF.Ceiling(column), lamps);
    }
}
