using MeowSci.OutOfOptions.Rovers.Physics;
using System.Globalization;
using System.Text;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The HUD keeps one size: every text it can show fits the column measured from the widest one.</summary>
internal static class HudTests
{
    public static readonly (string, Action)[] All =
    [
        ("Suspension travel maps corner bump and droop, articulates rocker-bogie wheels and omits rigid mounts", Suspension_travel),
        ("Reset slider concentrates travel below 5 m and reaches 50 m", Reset_slider_range),
        ("HUD columns hold every value from empty to extreme at three font sizes", Columns_hold_every_value),
        ("HUD readouts keep exact rounding, units and number formats", Readouts_keep_format),
        ("HUD aid buttons have exact glyph insets and current intervention state", Aid_buttons_and_states),
        ("HUD readouts and layout allocate nothing after warmup", Readouts_do_not_allocate),
        ("Compact HUD clears the navball and rover at 720p and 1080p", Compact_hud_clears_rover),
        ("HUD says why the rover does not drive: the first of no power, no signal, no crew, switched off, wheels up", Reason_is_chosen_in_order),
        ("HUD place: dragged off screen it is clamped fully visible, saved and loaded, kept on screen at another resolution", Place_clamps_saves_and_loads),
    ];

    private static void Suspension_travel()
    {
        RoverRig buggy = Lab.ReadyMade.MoonBuggy().Build(9.81f, []);
        var ranges = SuspensionTravel.Build(buggy);
        var pose = new float[buggy.Coords.Length];
        for (int i = 0; i < buggy.WheelCount; i++)
        {
            int c = buggy.Joints[buggy.Wheels[i].Joint].Coord;
            Check.True(ranges[i].Available, "corner has travel");
            pose[c] = buggy.Coords[c].Min;
            Check.Near("full droop", ranges[i].Fraction(SuspensionTravel.Height(buggy, i, pose)), 0, .01);
            pose[c] = buggy.Coords[c].Max;
            Check.Near("full bump", ranges[i].Fraction(SuspensionTravel.Height(buggy, i, pose)), 1, .01);
            pose[c] = 0;
        }

        RoverRig surveyor = Lab.ReadyMade.Surveyor().Build(1.62f, []);
        ranges = SuspensionTravel.Build(surveyor);
        pose = new float[surveyor.Coords.Length];
        var before = Enumerable.Range(0, surveyor.WheelCount).Select(i => ranges[i].Fraction(SuspensionTravel.Height(surveyor, i, pose))).ToArray();
        pose[0] = surveyor.Coords[0].Max;
        var after = Enumerable.Range(0, surveyor.WheelCount).Select(i => ranges[i].Fraction(SuspensionTravel.Height(surveyor, i, pose))).ToArray();
        Check.True(after.All(v => float.IsFinite(v) && v >= 0 && v <= 1), "rocker-bogie wheels have valid positions");
        Check.True(after.Where((v, i) => v > before[i] + .05f).Any() && after.Where((v, i) => v < before[i] - .05f).Any(),
            "articulation displays both compression and extension");
        RoverRig plank = Lab.ReadyMade.Plank().Build(9.81f, []);
        Check.True(SuspensionTravel.Build(plank).All(r => !r.Available && float.IsNaN(r.Fraction(0))), "rigid mounts have no travel");
    }

    private static void Reset_slider_range()
    {
        foreach (float minimum in new[] { 0f, .1f })
        {
            Check.Near("lower bound", ResetRange.MetresAt(0f, minimum), minimum, .0001);
            Check.Near("70 percent is 5 m", ResetRange.MetresAt(.7f, minimum), 5f, .0001);
            Check.Near("85 percent is 27.5 m", ResetRange.MetresAt(.85f, minimum), 27.5f, .0001);
            Check.Near("upper bound", ResetRange.MetresAt(1f, minimum), 50f, .0001);
            float previous = minimum;
            for (int i = 0; i <= 1000; i++)
            {
                float metres = ResetRange.MetresAt(i / 1000f, minimum);
                Check.True(metres >= previous && metres <= 50f, "slider is monotonic and bounded");
                previous = metres;
            }
            for (int tenths = (int)(minimum * 10); tenths <= 500; tenths++)
            {
                float metres = tenths / 10f;
                float position = ResetRange.PositionAt(metres, minimum);
                Check.Near("every 0.1 m value round-trips", ResetRange.MetresAt(position, minimum), metres, .0001);
            }
        }
        Check.Near("horizontal default", ResetRange.MetresAt(ResetRange.PositionAt(1f, 0f), 0f), 1f, .0001);
        Check.Near("height default", ResetRange.MetresAt(ResetRange.PositionAt(.5f, .1f), .1f), .5f, .0001);
    }

    private static void Columns_hold_every_value()
    {
        var text = new HudText(stackalloc byte[HudText.BufferSize]);
        foreach (float em in new[] { 16f, 20f, 28f })
        {
            // Monospaced stand-in for KSA's font.
            static float Width(ReadOnlySpan<byte> value, float size) => Encoding.UTF8.GetCharCount(value) * size * .45f;
            var layout = HudText.Measure(Width, em);
            float Small(ReadOnlySpan<byte> value) => Width(value, layout.Small);
            float Status(ReadOnlySpan<byte> value) => Width(value, layout.StatusFont);
            float[] speeds = [0, -0f, 0.004f, -0.004f, 1.7f, -1.7f, 12.345f, -888.88f, 888.88f, 5000, -5000, float.NaN, float.PositiveInfinity];
            foreach (float v in speeds)
            {
                Check.True(Width(text.Speed(v), layout.Large) <= layout.SpeedColumn, $"speed {v} fits");
                Check.True(Small(text.Rpm(v * 100)) <= layout.Column, $"rpm {v * 100} fits");
            }
            Check.True(text.Speed(-.004f).SequenceEqual("0.00"u8), "no flickering minus at rest");
            foreach (float c in new[] { 0f, 1e-4f, -1e-4f, 0.0021f, -0.0021f, 0.5f, -3f, 1000f, float.NaN })
                foreach (bool spot in new[] { false, true })
                    Check.True(Small(text.Turn(spot, c)) + 1.6f * em <= layout.Column, $"turn {c} and dial fit");
            Check.True(text.Turn(false, 0, -1).SequenceEqual("Crab L"u8) && text.Turn(true, 0).SequenceEqual("Pivot"u8), "special steering modes");
            var lamps = layout.LampWidths;
            foreach (float charge in new[] { float.NaN, 0, .5f, 1, 7 })
                Check.True(Status(text.Power(charge)) <= lamps.Power, $"power {charge} fits");
            Check.True(Status("SLIP"u8) <= lamps.Slip, "slip fits");
            foreach (int wheelsOff in new[] { 0, 1, 88, 500 })
                Check.True(Status(text.Air(wheelsOff)) <= lamps.Air, $"air {wheelsOff} fits");
            foreach (double pace in new[] { double.NaN, 10, 50, 8888, 1e6 })
                Check.True(Status(text.Clock(pace)) + em <= lamps.Clock, $"clock {pace} fits");
            Check.True(layout.StatusFont >= .65f * em && layout.StatusFont <= layout.Small, "compacted status labels remain readable");
            Check.True(lamps.Width + layout.ModeWidth + .8f * em <= layout.BodyWidth + .001f, "status row and mode button fit");
            Check.True(layout.ModeLeft - (lamps.Width + 3 * layout.StatusGap) >= .2f * em - .001f, "clock has a full status gap before mode button");
            Check.True(layout.ModeTop + layout.ModeHeight < layout.BodyHeight - layout.ButtonHeight, "mode button clears action buttons");
            Check.True(layout.PowerTop + layout.PowerButtonSide <= layout.Small + .001f, "square power toggle clears the speed number");
            Check.True(layout.PowerTop + layout.PowerButtonSide * .5f < 0.5f * em, "power toggle centre is in the top header");
            Check.True(layout.ModeTop + layout.ModeHeight * .5f > layout.StatusTop, "mode button centre is in the status row");
            Check.Near("both swapped controls keep the same right edge", layout.PowerLeft + layout.PowerButtonSide, layout.ModeLeft + layout.ModeWidth, .001);
            foreach (HudText.Blocked why in HudText.AllBlocked)
                Check.True(Small(HudText.Reason(why)) <= layout.BodyWidth, $"reason {why} fits");
            Check.True(Small("TELEM"u8) + layout.Gap <= layout.ForceWidth, "telemetry button fits the force column");
            Check.True(Width("STICKY"u8, layout.ModeFont) + .5f * em <= layout.ModeWidth, "both drive-mode labels fit");
            Check.True(Small("COAST"u8) <= layout.SpeedColumn && Small(HudText.SpeedLabel) <= layout.SpeedColumn, "both headers fit");
            Check.Near("grid clears set speed", layout.InfoLeft - (2 * layout.SpeedColumn + layout.Gap), layout.ActionGap, .001);
            Check.Near("grid column gap", layout.PowerLeft - layout.InfoLeft - layout.PowerButtonSide, layout.ActionGap, .001);
            Check.Near("grid row gap", layout.LowerIconTop - layout.PowerTop - layout.PowerButtonSide, layout.ActionGap, .001);
            Check.True(layout.LowerIconTop + layout.PowerButtonSide < 2.55f * em, "lower icons clear steering readout");
            Check.True(layout.Width <= 26 * em && layout.Height <= 8 * em, "compact fixed overlay with forces");
            var again = HudText.Measure(Width, em);
            Check.True(again.Width == layout.Width && again.Height == layout.Height, "the layout depends on the font only");
        }
    }

    private static void Aid_buttons_and_states()
    {
        static float Width(ReadOnlySpan<byte> text, float size) => text.Length * size * .45f;
        foreach (float em in new[] { 16f, 20f, 36f })
        {
            var layout = HudText.Measure(Width, em);
            Check.Near("exact character-width padding", layout.AidPadding, Width("0"u8, layout.Small), .0001);
            float originalAidWidth = MathF.Ceiling(3 * layout.AidPadding + 2 * layout.AidDotRadius + Width("STEER"u8, layout.Small));
            Check.Near("two extra character widths within the aid column", layout.AidWidth - originalAidWidth, 2 * layout.AidPadding, .0001);
            Check.True(layout.AidWidth >= 5 * layout.AidPadding + 2 * layout.AidDotRadius + Width("STEER"u8, layout.Small), "longest label and dot fit with separate insets and wider gap");
            Check.True(layout.AidLabelPadding > layout.AidPadding + 2 * layout.AidBarStride + layout.AidBarWidth,
                "three separate level bars fit to the right of the label");
            Check.True(layout.AidBarStride > layout.AidBarWidth, "space between bars");
            Check.Near("three aid buttons and RESET fit the column", 4 * layout.AidButtonHeight + 3 * layout.AidGap, layout.BodyHeight, .0001);
            Check.True(layout.AidButtonHeight < layout.BodyHeight / 3, "shorter buttons leave an equivalent RESET slot");
            Check.Near("BRAKE and five equally sized square actions fill the body width", layout.BrakeWidth + 5 * (layout.ButtonHeight + layout.ActionGap), layout.BodyWidth, .0001);
            Check.True(layout.BrakeWidth >= Width("BRAKE"u8, layout.Small), "BRAKE remains readable without enlarging the HUD");
            Check.True(layout.AidOffset >= layout.ForceOffset + layout.ForceWidth + layout.Gap - .0001f, "space for vertical separator");
            Check.Near("both column dividers stop at the original force readout height", layout.DividerHeight, 4.7f * em, .0001);
            Check.True(layout.DividerHeight < layout.BodyHeight - layout.ButtonHeight, "matching dividers end above the action row");
            Check.True(layout.Gap + layout.GripGutter >= 1.06f * em, "outer resize grip cannot intercept a button");
            var fitted = HudText.Fit(Width, em, 400, 180);
            Check.True(fitted.Width <= 400 && fitted.Height <= 180, "scaled HUD stays entirely within its work area");
        }
        DriveAids saved = DriveAids.All;
        var effective = HudText.EffectiveAids(saved, shift: true);
        Check.True(saved == DriveAids.All && effective == (DriveAids.SteeringLimit | DriveAids.DownhillHold), "Shift bypasses only traction without changing saved bits");
        Check.True(HudText.EffectiveAids(saved, shift: false) == saved, "releasing Shift brings traction back");
        Check.True(HudText.VisibleAids(effective, DriveAids.All, fresh: true, coast: false) == effective, "disabled aid cannot appear active");
        Check.True(HudText.VisibleAids(saved, DriveAids.All, fresh: false, coast: false) == DriveAids.None, "stale, paused or parked step shows no intervention");
        Check.True(HudText.VisibleAids(saved, DriveAids.All, fresh: true, coast: true) == DriveAids.SteeringLimit, "coasting clears prior torque and hold flags but retains a real steering intervention");
    }

    private static void Readouts_keep_format()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NegativeSign = "−";
            CultureInfo.CurrentCulture = culture;
            var text = new HudText(stackalloc byte[HudText.BufferSize]);
            Check.True(text.Speed(-12.125f).SequenceEqual("-12.13"u8), "invariant speed with custom rounding");
            Check.True(text.Speed(float.NaN).SequenceEqual("0.00"u8), "invalid speed");
            Check.True(text.Speed(999).SequenceEqual("888.88"u8), "speed cap");
            Check.True(text.Rpm(-12.5f).SequenceEqual("-13 rpm"u8), "invariant rpm");
            Check.True(text.Turn(false, -.4f).SequenceEqual("L 2.5 m"u8), "invariant turn radius");
            Check.True(text.Turn(false, 0, 1).SequenceEqual("Crab R"u8), "crab right");
            Check.True(text.Air(999).SequenceEqual("AIR 88"u8), "air cap");
            Check.True(text.Power(.125f).SequenceEqual("PWR 13%"u8), "power percentage");
            Check.True(text.Clock(12.5).SequenceEqual("13x"u8), "clock multiplier");
            Check.True(text.Clock(-0d).SequenceEqual("−0x"u8), "clock retains current culture");
            culture.NumberFormat.NegativeSign = new string('−', HudText.BufferSize);
            Check.True(Encoding.UTF8.GetString(text.Power(-0f)) == $"PWR {-0f:0}%", "long custom sign preserves the full label");
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }

    private static void Readouts_do_not_allocate()
    {
        static int Frame(int i)
        {
            var text = new HudText(stackalloc byte[HudText.BufferSize]);
            var layout = HudText.Measure(static (label, size) => label.Length * size * .45f, 16 + i % 12);
            return (int)layout.Width + text.Speed(-i * .1f).Length + text.Speed(i).Length + text.Rpm(i).Length
                + text.Turn(false, .25f).Length + text.Power(.55f).Length + text.Air(i % 6).Length + text.Clock(i).Length;
        }
        for (int i = 0; i < 128; i++) Frame(i);
        int total = 0;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) total += Frame(i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check.True(total > 0 && bytes == 0, $"1000 HUD frames allocated {bytes} bytes");
    }

    private static void Compact_hud_clears_rover()
    {
        foreach (var (width, height) in new[] { (1280, 720), (1920, 1080) })
        {
            var layout = HudText.Fit(static (text, size) => text.Length * size * .45f, 20,
                width / 2f - HudPlace.RoverHalfWidth * height - .6f * 20, height - 26);
            var (x, y) = HudPlace.DefaultCorner(0, 26, width, height - 26, layout.Width, layout.Height, height, .5f, layout.Em);
            float gaugeScale = height / 1080f * .5f;
            Check.True(x > HudPlace.NavballRight1080 * gaugeScale
                || y + layout.Height < height - HudPlace.NavballTop1080 * gaugeScale, $"{height}p clears navball");
            Check.True(x + layout.Width <= width / 2f - HudPlace.RoverHalfWidth * height, $"{height}p clears rover");
            Check.True(y + layout.Height <= height && y >= 26, $"{height}p stays on screen");
        }
    }

    private static void Reason_is_chosen_in_order()
    {
        // (power out, signal lost, controllable, switched on, on wheels) -> reason
        (bool, bool, bool, bool, bool, HudText.Blocked)[] cases =
        [
            (false, false, true, true, true, HudText.Blocked.None),
            (false, true, false, true, true, HudText.Blocked.NoSignal),     // uncrewed, out of comms range: no commands
            (false, true, false, false, false, HudText.Blocked.NoSignal),   // no signal comes before off and wheels up
            (true, true, false, true, true, HudText.Blocked.NoPower),       // a flat battery also loses the core and its signal
            (false, false, false, true, true, HudText.Blocked.NoDriver),    // no able kitten, no powered core
            (false, false, false, false, true, HudText.Blocked.NoDriver),
            (false, false, true, false, true, HudText.Blocked.SwitchedOff),
            (false, false, true, false, false, HudText.Blocked.SwitchedOff),
            (false, false, true, true, false, HudText.Blocked.WheelsUp),
        ];
        foreach (var (power, signal, control, on, wheels, want) in cases)
        {
            HudText.Blocked got = HudText.Why(power, signal, control, on, wheels);
            Check.True(got == want, $"power out {power}, signal lost {signal}, controllable {control}, on {on}, on wheels {wheels}: {got}, expected {want}");
            Check.True((got == HudText.Blocked.None) == (HudText.Reason(got).Length == 0), $"{got}: text only when blocked");
        }
    }

    private static void Place_clamps_saves_and_loads()
    {
        var place = new HudPlace();
        // A deliberately oversized interface still needs the fallback above the navball at 1280x720.
        var d1 = HudPlace.DefaultCorner(0, 20, 1920, 1060, 408, 224, 1080, 0.5f, 20);
        Check.True(d1.X >= 155 && d1.X < 175 && d1.Y + 224 <= 1080 && d1.Y + 224 > 1060, $"1920x1080: right of the navball, bottom edge: {d1}");
        Check.True(d1.X + 408 <= 960 - 0.25f * 1080, "1920x1080: left of the rover");
        var d2 = HudPlace.DefaultCorner(0, 20, 1280, 700, 408, 224, 720, 0.5f, 20);
        Check.True(d2.X < 20 && d2.Y + 224 <= 720 - 360 * 720 / 1080f * 0.5f + 20 && d2.Y + 224 > 720 - 130 - 20, $"1280x720: above the navball: {d2}");
        Check.True(d2.X + 408 <= 640 - 0.25f * 720, "1280x720: left of the rover");
        var (dx, dy) = place.Corner(0, 20, 1920, 1060, 408, 224, d1);
        Check.True(dx == d1.X && dy == d1.Y, "no place chosen: the default");
        Check.True(!place.Chosen && float.IsNaN(place.X), "no place chosen yet");
        var byDefault = (5f, 6f);
        // Dragged past the bottom right corner: clamped so all of it shows.
        place.From(1900, 1070, 0, 0, 1920, 1080, 300, 200);
        Check.True(place.Chosen, "a drag chooses a place");
        var (x1, y1) = place.Corner(0, 0, 1920, 1080, 300, 200, byDefault);
        Check.True(x1 == 1620 && y1 == 880, $"clamped to {x1}, {y1}");
        place.From(-500, -50, 0, 0, 1920, 1080, 300, 200);
        var (x2, y2) = place.Corner(0, 0, 1920, 1080, 300, 200, byDefault);
        Check.True(x2 == 0 && y2 == 0, $"clamped to {x2}, {y2}");
        // Saved and loaded.
        place.From(810, 440, 0, 0, 1920, 1080, 300, 200);
        place.Scale = 1.45f;
        place.TelemetryScale = .8f;
        string file = Path.Combine(Path.GetTempPath(), "ooo-rovers-core-hud-" + Guid.NewGuid().ToString("N"), "settings.json");
        place.Save(file);
        HudPlace loaded = HudPlace.Load(file);
        Check.True(loaded.Chosen, "a chosen place is kept");
        Check.Near("loaded X", loaded.X, place.X, 1e-6);
        Check.Near("loaded Y", loaded.Y, place.Y, 1e-6);
        Check.Near("driving HUD scale", loaded.Scale, 1.45f, 1e-6);
        Check.Near("telemetry HUD scale", loaded.TelemetryScale, .8f, 1e-6);
        // Another resolution and a larger interface: still fully on screen, in the same proportion.
        var (x3, y3) = loaded.Corner(0, 0, 1280, 720, 450, 300, byDefault);
        Check.True(x3 >= 0 && y3 >= 0 && x3 + 450 <= 1280 && y3 + 300 <= 720, $"on a smaller screen at {x3}, {y3}");
        // A window larger than the screen sits at the corner, never off it.
        var (x4, y4) = loaded.Corner(0, 0, 400, 300, 450, 320, byDefault);
        Check.True(x4 == 0 && y4 == 0, $"oversized at {x4}, {y4}");
        // Missing or broken files give the default.
        Check.True(!HudPlace.Load(file + ".missing").Chosen, "missing file: default");
        File.WriteAllText(file, """{"HudX":0.2,"HudY":0.35}""");
        HudPlace legacy = HudPlace.Load(file);
        Check.True(legacy.Chosen && legacy.Scale == 1 && legacy.TelemetryScale == 1, "legacy settings keep position at default scale");
        Check.Near("minimum scale", HudPlace.ClampScale(.25f), .6f, 1e-6);
        Check.Near("maximum scale", HudPlace.ClampScale(2f), 1.8f, 1e-6);
        File.WriteAllText(file, "{ not json");
        Check.True(!HudPlace.Load(file).Chosen, "broken file: default");
        loaded.Reset();
        Check.True(!loaded.Chosen && loaded.Moved && loaded.Corner(0, 0, 1920, 1080, 300, 200, byDefault) == byDefault, "reset");
        loaded.Save(file);
        Check.True(!HudPlace.Load(file).Chosen, "a reset place saves as the default");
        Directory.Delete(Path.GetDirectoryName(file)!, true);
    }
}
