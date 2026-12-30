using System.Globalization;
using System.Text;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The HUD's texts and its fixed layout (docs/rovers/integration.md, "HUD"). Every value has a column sized from the
/// widest text it can ever show, so the window never changes size when the values change; lamps keep their places
/// and only change colour. Game free: text is measured through a function, so the layout is tested without ImGui.
/// </summary>
internal readonly ref struct HudText(Span<byte> buffer)
{
    // AddText reads the span immediately. Reuse one stack buffer for successive labels, never retain a result.
    public const int BufferSize = 32;
    private readonly Span<byte> _buffer = buffer;
    public static ReadOnlySpan<byte> SpeedLabel => "SPEED m/s"u8;
    public static ReadOnlySpan<byte> SetLabel => "SET"u8;

    public ReadOnlySpan<byte> Speed(float metresPerSecond) => MathF.Abs(metresPerSecond) < .005f
        ? "0.00"u8 : Format(Clamp(metresPerSecond, 888.88f), "0.00", CultureInfo.InvariantCulture);

    public ReadOnlySpan<byte> Rpm(float rpm) =>
        Format(Clamp(rpm, 88888), "0", CultureInfo.InvariantCulture, suffix: " rpm"u8);

    /// <summary>What the steering input does, with a radius for ordinary turns up to 500 m.</summary>
    public ReadOnlySpan<byte> Turn(bool spot, float curvature, float crab = 0)
    {
        if (spot) return "Pivot"u8;
        if (!float.IsFinite(curvature) || MathF.Abs(curvature) < 1 / 500f)
            return crab > 0 ? "Crab R"u8 : crab < 0 ? "Crab L"u8 : "Straight"u8;
        float radius = MathF.Min(1 / MathF.Abs(curvature), 500);
        return Format(radius, "0.0", CultureInfo.InvariantCulture, curvature > 0 ? "R "u8 : "L "u8, " m"u8);
    }

    public ReadOnlySpan<byte> Air(int wheelsOff) => wheelsOff > 0
        ? Format(Math.Min(wheelsOff, 88), null, CultureInfo.InvariantCulture, "AIR "u8) : "AIR"u8;

    public ReadOnlySpan<byte> Power(float charge) => float.IsFinite(charge)
        ? Format(Math.Clamp(charge, 0, 1) * 100, "0", CultureInfo.CurrentCulture, "PWR "u8, "%"u8) : "PWR"u8;

    public ReadOnlySpan<byte> Clock(double pace) => double.IsFinite(pace)
        ? Format(Math.Clamp(pace, 0, 8888), "0", CultureInfo.CurrentCulture, suffix: "x"u8) : ""u8;

    private ReadOnlySpan<byte> Format<T>(T value, string? format, CultureInfo culture,
        ReadOnlySpan<byte> prefix = default, ReadOnlySpan<byte> suffix = default) where T : struct, IUtf8SpanFormattable, IFormattable
    {
        if (!value.TryFormat(_buffer[prefix.Length..^suffix.Length], out int n, format, culture))
        {
            // A custom culture can give even negative zero an arbitrarily long sign.
            byte[] expanded = [.. prefix, .. Encoding.UTF8.GetBytes(value.ToString(format, culture)), .. suffix];
            return expanded;
        }
        prefix.CopyTo(_buffer);
        suffix.CopyTo(_buffer[(prefix.Length + n)..]);
        return _buffer[..(prefix.Length + n + suffix.Length)];
    }

    /// <summary>Why the controlled rover does not drive, in the order the player has to fix it.</summary>
    public enum Blocked { None, NoPower, NoSignal, NoDriver, SwitchedOff, WheelsUp }

    /// <summary>
    /// The first reason the rover does not drive: its battery is flat; the game takes no commands for an uncrewed rover
    /// without signal (<paramref name="signalLost"/>); nobody able drives it (no able kitten in a seat, no powered core:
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
    public static ReadOnlySpan<byte> Reason(Blocked why) => why switch
    {
        Blocked.NoPower => "NO POWER  Battery empty"u8,
        Blocked.NoSignal => "NO SIGNAL  Out of range"u8,
        Blocked.NoDriver => "NO DRIVER OR ACTIVE CORE"u8,
        Blocked.SwitchedOff => "OFF  Press T to start"u8,
        Blocked.WheelsUp => "WHEELS OFF THE GROUND"u8,
        _ => ""u8,
    };

    /// <summary>The rover window's sentence for a reason.</summary>
    public static string ReasonLine(Blocked why) => why switch
    {
        Blocked.NoPower => "No: the battery is flat",
        Blocked.NoSignal => "No: signal lost, out of comms range",
        Blocked.NoDriver => "No: no crew able to drive and no powered core",
        Blocked.SwitchedOff => "No: switched off (T)",
        Blocked.WheelsUp => "No: its wheels are off the ground",
        _ => "Yes",
    };

    public static readonly Blocked[] AllBlocked = Enum.GetValues<Blocked>();

    private static float Clamp(float value, float limit) => float.IsFinite(value) ? Math.Clamp(value, -limit, limit) : 0;

    public readonly record struct Lamps(float Power, float Slip, float Air, float Clock)
    {
        public float Width => (float)((double)Power + Slip + Air + Clock);
    }

    /// <summary>Two speed columns, force and driver-aid columns, status row and a full-height throttle target. All sizes in pixels.</summary>
    public readonly record struct Layout(float Em, float Small, float Large, float StatusFont, float Column, Lamps LampWidths, float ModeWidth, float AidPadding, float AidWidth)
    {
        public float Gap => ColumnGap * Em;
        public float BarWidth => 1.5f * Em;
        public float BodyWidth => 2 * Column + Gap;
        public float ForceOffset => BodyWidth + Gap;
        public float ForceWidth => 5.3f * Em;
        public float AidOffset => ForceOffset + ForceWidth + Gap;
        public float DividerHeight => 4.7f * Em;
        public float AidGap => .25f * Em;
        public float AidDotRadius => .14f * Em;
        // Reserve the existing right gutter and part of the label gap for three level bars.
        public float AidLabelPadding => 3 * AidPadding;
        public float AidBarWidth => .48f * AidPadding;
        public float AidBarStride => .75f * AidPadding;
        public float AidButtonHeight => (BodyHeight - 3 * AidGap) / 4;
        // The fourth row holds RESET. The outer gutter keeps drag and resize clear of the controls.
        public float GripGutter => .75f * Em;
        public float BodyHeight => 6.65f * Em;
        public float ButtonHeight => 1.45f * Em;
        public float ActionGap => .25f * Em;
        public float PowerButtonSide => IconSide * Em;
        public float SpeedColumn => Column - PowerButtonSide - ActionGap;
        public float BrakeWidth => BodyWidth - 5 * (ButtonHeight + ActionGap);
        public float ModeFont => .75f * Em;
        public float ModeHeight => .95f * Em;
        public float StatusTop => 4f * Em;
        public float StatusGap => (BodyWidth - LampWidths.Width - ModeWidth) / 4;
        public float ModeLeft => BodyWidth - ModeWidth;
        public float ModeTop => StatusTop - .10f * Em;
        public float PowerLeft => BodyWidth - PowerButtonSide;
        public float PowerTop => -.20f * Em;
        public float InfoLeft => PowerLeft - ActionGap - PowerButtonSide;
        public float LowerIconTop => PowerTop + PowerButtonSide + ActionGap;
        public float Width => MathF.Ceiling(BarWidth + AidOffset + AidWidth + GripGutter + 3 * Gap);
        public float Height => MathF.Ceiling(BodyHeight + 2 * Gap);
    }

    private const float IconSide = 1.05f, ColumnGap = .35f;

    public static Layout Measure(Func<ReadOnlySpan<byte>, float, float> width, float em)
    {
        float small = .85f * em, large = 1.5f * em;
        float W(ReadOnlySpan<byte> text) => width(text, small);
        Lamps LampsAt(float size) => new(width("PWR 100%"u8, size), width("SLIP"u8, size),
            width("AIR 88"u8, size), width("8888x"u8, size) + em);
        var lamps = LampsAt(small);
        float mode = MathF.Ceiling(width("STICKY"u8, .75f * em) + .5f * em);
        float header = MathF.Max(W("COAST"u8), MathF.Max(W("CRAB"u8), W(SetLabel)));
        // Two readouts share the top row with a 2x2 icon grid. RPM and turn radius below use the full width.
        float speedColumn = MathF.Max(width("-888.88"u8, large), MathF.Max(W(SpeedLabel), header));
        float column = speedColumn + (IconSide + .25f) * em;
        column = MathF.Max(column, MathF.Max(W("-88888 rpm"u8), MathF.Max(W("R 888.8 m"u8), W("Straight"u8)) + 1.6f * em));
        foreach (var reason in AllBlocked) column = MathF.Max(column, W(Reason(reason)) / 2);
        column = MathF.Max(column, (lamps.Width + 1.05f * em + .35f * em) / 2);
        column = MathF.Ceiling(column);

        // Fit the four lamp labels beside the mode button, allowing a fifth of an em between neighbours.
        float statusFont = small;
        float lampRoom = 2 * column + ColumnGap * em - mode - .8f * em;
        if (lamps.Width > lampRoom)
        {
            statusFont *= MathF.Max(.1f, (lampRoom - 1.05f * em) / (lamps.Width - em));
            lamps = LampsAt(statusFont);
        }
        float aidPad = W("0"u8);
        float aidLabel = MathF.Max(W("STEER"u8), MathF.Max(W("TRAC"u8), W("HOLD"u8)));
        // One digit left, one and a half digits right, and two extra digit widths of breathing room.
        float aidWidth = MathF.Ceiling(3 * aidPad + .28f * em + aidLabel) + 2 * aidPad;
        return new Layout(em, small, large, statusFont, column, lamps, mode, aidPad, aidWidth);
    }

    /// <summary>Keep the entire fixed layout within its available space without changing the saved scale.</summary>
    public static Layout Fit(Func<ReadOnlySpan<byte>, float, float> width, float em, float maxWidth, float maxHeight)
    {
        var layout = Measure(width, em);
        if (layout.Width <= maxWidth && layout.Height <= maxHeight) return layout;
        float fit = MathF.Min(MathF.Max(1, maxWidth - 2) / layout.Width, MathF.Max(1, maxHeight - 2) / layout.Height);
        return Measure(width, em * fit);
    }

    public static DriveAids EffectiveAids(DriveAids saved, bool shift) => shift ? saved & ~DriveAids.TractionLimit : saved;

    public static DriveAids VisibleAids(DriveAids effective, DriveAids active, bool fresh, bool coast) =>
        fresh ? effective & active & (coast ? DriveAids.SteeringLimit : DriveAids.All) : DriveAids.None;

}
