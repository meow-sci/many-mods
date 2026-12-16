namespace MeowSci.PreGame.Rovers.Game.Tests;

/// <summary>The HUD keeps one size: every text it can show fits the column measured from the widest one.</summary>
internal static class HudTests
{
    public static readonly (string, Action)[] All =
    [
        ("HUD columns hold every value from empty to extreme, at two font sizes", Columns_hold_every_value),
        ("HUD says why the rover does not drive: the first of no power, no signal, no crew, switched off, wheels up", Reason_is_chosen_in_order),
        ("HUD place: dragged off screen it is clamped fully visible, saved and loaded, kept on screen at another resolution", Place_clamps_saves_and_loads),
    ];

    private static void Columns_hold_every_value()
    {
        foreach (float charWidth in new[] { 7f, 13.5f })
        {
            // Monospace stand-in for the font: width by characters.
            float Width(string t) => t.Length * charWidth;
            HudText.Layout layout = HudText.Measure(Width, charWidth);
            float[] speeds = [0, -0f, 0.004f, -0.004f, 1.7f, -1.7f, 12.345f, -888.88f, 888.88f, 5000, -5000, float.NaN, float.PositiveInfinity];
            foreach (float v in speeds)
            {
                Check.True(Width(HudText.Speed(v)) <= layout.ValueWidth, $"speed {v}: '{HudText.Speed(v)}' fits");
                Check.True(Width(HudText.Rpm(v * 100)) <= layout.ValueWidth, $"rpm {v * 100}: '{HudText.Rpm(v * 100)}' fits");
            }
            foreach (float c in new[] { 0f, 1e-4f, -1e-4f, 0.0021f, -0.0021f, 0.5f, -3f, 1000f, float.NaN })
                foreach (bool spot in new[] { false, true })
                    Check.True(Width(HudText.Turn(spot, c)) <= layout.ValueWidth, $"turn {c}: '{HudText.Turn(spot, c)}' fits");
            string[][] lamps =
            [
                ["BRAKE"], ["SLIP"],
                [HudText.Air(0), HudText.Air(1), HudText.Air(88), HudText.Air(500)],
                [HudText.Power(float.NaN), HudText.Power(0), HudText.Power(0.5f), HudText.Power(1), HudText.Power(7)],
                [HudText.Clock(double.NaN), HudText.Clock(10), HudText.Clock(50), HudText.Clock(8888), HudText.Clock(1e6)],
            ];
            for (int slot = 0; slot < lamps.Length; slot++)
                foreach (string t in lamps[slot]) Check.True(Width(t) <= layout.LampWidths[slot], $"lamp '{t}' fits slot {slot}");
            foreach (HudText.Blocked why in HudText.AllBlocked)
                Check.True(Width(HudText.Reason(why)) <= layout.ReasonWidth && layout.ReasonWidth <= layout.LampsWidth + layout.TextWidth,
                    $"reason '{HudText.Reason(why)}' fits its line");
            HudText.Layout again = HudText.Measure(Width, charWidth);
            Check.True(again.TextWidth == layout.TextWidth && again.LampsWidth == layout.LampsWidth, "the layout depends on the font only");
        }
    }

    private static void Reason_is_chosen_in_order()
    {
        // (power out, signal lost, controllable, switched on, on wheels) -> reason
        (bool, bool, bool, bool, bool, HudText.Blocked)[] cases =
        [
            (false, false, true, true, true, HudText.Blocked.None),
            (false, true, false, true, true, HudText.Blocked.NoSignal),     // uncrewed, out of comms range: attitude only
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
        // The default at 1920x1080 with the harness's gauge scale 0.5: on the bottom edge right of the navball (155 px), left
        // of the rover in the middle. At 1280x720 the HUD (same pixels) does not fit there: on top of the navball instead.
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
        string file = Path.Combine(Path.GetTempPath(), "pregame-hud-" + Guid.NewGuid().ToString("N"), "settings.json");
        place.Save(file);
        HudPlace loaded = HudPlace.Load(file);
        Check.True(loaded.Chosen, "a chosen place is kept");
        Check.Near("loaded X", loaded.X, place.X, 1e-6);
        Check.Near("loaded Y", loaded.Y, place.Y, 1e-6);
        // Another resolution and a larger interface: still fully on screen, in the same proportion.
        var (x3, y3) = loaded.Corner(0, 0, 1280, 720, 450, 300, byDefault);
        Check.True(x3 >= 0 && y3 >= 0 && x3 + 450 <= 1280 && y3 + 300 <= 720, $"on a smaller screen at {x3}, {y3}");
        // A window larger than the screen sits at the corner, never off it.
        var (x4, y4) = loaded.Corner(0, 0, 400, 300, 450, 320, byDefault);
        Check.True(x4 == 0 && y4 == 0, $"oversized at {x4}, {y4}");
        // Missing or broken files give the default.
        Check.True(!HudPlace.Load(file + ".missing").Chosen, "missing file: default");
        File.WriteAllText(file, "{ not json");
        Check.True(!HudPlace.Load(file).Chosen, "broken file: default");
        loaded.Reset();
        Check.True(!loaded.Chosen && loaded.Moved && loaded.Corner(0, 0, 1920, 1080, 300, 200, byDefault) == byDefault, "reset");
        loaded.Save(file);
        Check.True(!HudPlace.Load(file).Chosen, "a reset place saves as the default");
        Directory.Delete(Path.GetDirectoryName(file)!, true);
    }
}
