namespace MeowSci.PreGame.Rovers.Game.Tests;

/// <summary>The HUD keeps one size: every text it can show fits the column measured from the widest one.</summary>
internal static class HudTests
{
    public static readonly (string, Action)[] All =
    [
        ("HUD columns hold every value from empty to extreme, at two font sizes", Columns_hold_every_value),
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
            HudText.Layout again = HudText.Measure(Width, charWidth);
            Check.True(again.TextWidth == layout.TextWidth && again.LampsWidth == layout.LampsWidth, "the layout depends on the font only");
        }
    }

    private static void Place_clamps_saves_and_loads()
    {
        var place = new HudPlace();
        var (x0, y0) = place.Corner(0, 0, 1920, 1080, 300, 200);
        Check.True(x0 < 1920 * 0.25f && y0 > 1080 * 0.6f, $"default low on the left, clear of the centre: {x0}, {y0}");
        Check.True(x0 + 300 < 1920 / 2f - 100, "default window ends left of the centre");
        // Dragged past the bottom right corner: clamped so all of it shows.
        place.From(1900, 1070, 0, 0, 1920, 1080, 300, 200);
        var (x1, y1) = place.Corner(0, 0, 1920, 1080, 300, 200);
        Check.True(x1 == 1620 && y1 == 880, $"clamped to {x1}, {y1}");
        place.From(-500, -50, 0, 0, 1920, 1080, 300, 200);
        var (x2, y2) = place.Corner(0, 0, 1920, 1080, 300, 200);
        Check.True(x2 == 0 && y2 == 0, $"clamped to {x2}, {y2}");
        // Saved and loaded.
        place.From(810, 440, 0, 0, 1920, 1080, 300, 200);
        string file = Path.Combine(Path.GetTempPath(), "pregame-hud-" + Guid.NewGuid().ToString("N"), "settings.json");
        place.Save(file);
        HudPlace loaded = HudPlace.Load(file);
        Check.Near("loaded X", loaded.X, place.X, 1e-6);
        Check.Near("loaded Y", loaded.Y, place.Y, 1e-6);
        // Another resolution and a larger interface: still fully on screen, in the same proportion.
        var (x3, y3) = loaded.Corner(0, 0, 1280, 720, 450, 300);
        Check.True(x3 >= 0 && y3 >= 0 && x3 + 450 <= 1280 && y3 + 300 <= 720, $"on a smaller screen at {x3}, {y3}");
        // A window larger than the screen sits at the corner, never off it.
        var (x4, y4) = loaded.Corner(0, 0, 400, 300, 450, 320);
        Check.True(x4 == 0 && y4 == 0, $"oversized at {x4}, {y4}");
        // Missing or broken files give the default.
        Check.True(HudPlace.Load(file + ".missing").X == HudPlace.DefaultX, "missing file: default");
        File.WriteAllText(file, "{ not json");
        Check.True(HudPlace.Load(file).Y == HudPlace.DefaultY, "broken file: default");
        loaded.Reset();
        Check.True(loaded.X == HudPlace.DefaultX && loaded.Y == HudPlace.DefaultY && loaded.Moved, "reset");
        Directory.Delete(Path.GetDirectoryName(file)!, true);
    }
}
