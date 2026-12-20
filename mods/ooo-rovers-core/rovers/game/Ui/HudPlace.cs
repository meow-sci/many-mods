using System.Text.Json;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Where the drive HUD stands (docs/rovers/integration.md, "HUD"): a fraction of the room the screen leaves around the
/// window, 0 at the left or top edge and 1 at the right or bottom edge, so it stays on screen at any resolution or
/// interface scale. Kept in the mod's settings file. Game free.
/// </summary>
internal sealed class HudPlace
{
    /// <summary>
    /// Right edge of the game's navball gauge at gauge scale 1 on a 1080 pixel high screen (bottom left; measured: 155 px
    /// at the harness's gauge scale 0.5). Gauges grow with screen height and gauge scale (<c>ScreenReference.ResolutionScale</c>).
    /// </summary>
    public const float NavballRight1080 = 310;

    /// <summary>Top of the navball gauge cluster above the screen's bottom edge, same units as <see cref="NavballRight1080"/>.</summary>
    public const float NavballTop1080 = 360;

    /// <summary>How far either side of the screen centre a rover in a centred view reaches, in screen heights (measured 2026-12-16).</summary>
    public const float RoverHalfWidth = 0.25f;

    /// <summary>
    /// The default place: on the bottom edge just right of the navball, so it covers neither the navball, the flight
    /// panel (lower right), the FPS display (upper right) nor the rover in the middle of a centred view. Where the screen is
    /// too narrow for that (the HUD keeps its size in pixels), it stands on top of the navball at the left edge instead.
    /// </summary>
    public static (float X, float Y) DefaultCorner(float areaX, float areaY, float areaWidth, float areaHeight, float width, float height,
        float screenHeight, float gaugeScale, float em)
    {
        float scale = MathF.Max(0.01f, screenHeight / 1080f) * gaugeScale;
        float x = NavballRight1080 * scale + 0.6f * em;
        if (x + width <= areaWidth / 2 - RoverHalfWidth * screenHeight)
            return (areaX + x, areaY + MathF.Max(0, areaHeight - height - 0.3f * em));
        float top = areaHeight - NavballTop1080 * scale - 0.3f * em - height;
        return (areaX + 0.6f * em, areaY + MathF.Max(0, top));
    }

    /// <summary>False until the player drags the HUD: then it stands at its default place, worked out for each screen.</summary>
    public bool Chosen { get; private set; }

    public float X { get; private set; } = float.NaN;
    public float Y { get; private set; } = float.NaN;
    public float Scale { get; set; } = 1;
    public float TelemetryScale { get; set; } = 1;

    public static float ClampScale(float scale) => float.IsFinite(scale) ? Math.Clamp(scale, .6f, 1.8f) : 1;

    /// <summary>Set by a drag or a reset; the window takes it on the next frame.</summary>
    public bool Moved { get; set; } = true;

    /// <summary>Back to the default place.</summary>
    public void Reset()
    {
        Chosen = false;
        X = Y = float.NaN;
        Moved = true;
    }

    /// <summary>The window's top left corner for this place, fully on the work area; <paramref name="byDefault"/> when the player chose none.</summary>
    public (float X, float Y) Corner(float areaX, float areaY, float areaWidth, float areaHeight, float width, float height, (float X, float Y) byDefault) =>
        Chosen ? (areaX + X * MathF.Max(0, areaWidth - width), areaY + Y * MathF.Max(0, areaHeight - height)) : byDefault;

    /// <summary>Takes the place from where the window was dragged to, clamped so all of it stays visible. True when it changed.</summary>
    public bool From(float cornerX, float cornerY, float areaX, float areaY, float areaWidth, float areaHeight, float width, float height)
    {
        float x = Fraction(cornerX - areaX, areaWidth - width), y = Fraction(cornerY - areaY, areaHeight - height);
        bool changed = !Chosen || MathF.Abs(x - X) > 1e-4f || MathF.Abs(y - Y) > 1e-4f;
        X = x;
        Y = y;
        Chosen = true;
        return changed;
    }

    private static float Fraction(float offset, float room) => room > 0 && float.IsFinite(offset) ? Math.Clamp(offset / room, 0, 1) : 0;

    private sealed record Saved(float? HudX, float? HudY, float? HudScale, float? TelemetryScale);

    /// <summary>Reads the place from the settings file; the default when it is missing, unset or unreadable.</summary>
    public static HudPlace Load(string path)
    {
        var place = new HudPlace();
        try
        {
            if (!File.Exists(path)) return place;
            Saved? saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
            place.Scale = ClampScale(saved?.HudScale ?? 1);
            place.TelemetryScale = ClampScale(saved?.TelemetryScale ?? 1);
            if (saved is { HudX: float x, HudY: float y } && float.IsFinite(x) && float.IsFinite(y))
            {
                place.X = Math.Clamp(x, 0, 1);
                place.Y = Math.Clamp(y, 0, 1);
                place.Chosen = true;
            }
        }
        catch (Exception)
        {
            // A broken file gives the default place; the next save writes a good one.
        }
        return place;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new Saved(Chosen ? X : null, Chosen ? Y : null, Scale, TelemetryScale)));
    }
}
