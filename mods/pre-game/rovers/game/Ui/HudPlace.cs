using System.Text.Json;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// Where the drive HUD stands (docs/rovers/integration.md, "HUD"): a fraction of the room the screen leaves around the
/// window, 0 at the left or top edge and 1 at the right or bottom edge, so it stays on screen at any resolution or
/// interface scale. Kept in the mod's settings file. Game free.
/// </summary>
internal sealed class HudPlace
{
    /// <summary>The default: low on the left above the game's navball, clear of the screen centre (the rover), the flight panel (lower right) and the FPS display (upper right).</summary>
    public const float DefaultX = 0.02f, DefaultY = 0.72f;

    public float X { get; private set; } = DefaultX;
    public float Y { get; private set; } = DefaultY;

    /// <summary>Set by a drag or a reset; the window takes it on the next frame.</summary>
    public bool Moved { get; set; } = true;

    /// <summary>Back to the default place.</summary>
    public void Reset()
    {
        X = DefaultX;
        Y = DefaultY;
        Moved = true;
    }

    /// <summary>The window's top left corner for this place, fully on the work area.</summary>
    public (float X, float Y) Corner(float areaX, float areaY, float areaWidth, float areaHeight, float width, float height) =>
        (areaX + X * MathF.Max(0, areaWidth - width), areaY + Y * MathF.Max(0, areaHeight - height));

    /// <summary>Takes the place from where the window was dragged to, clamped so all of it stays visible. True when it changed.</summary>
    public bool From(float cornerX, float cornerY, float areaX, float areaY, float areaWidth, float areaHeight, float width, float height)
    {
        float x = Fraction(cornerX - areaX, areaWidth - width), y = Fraction(cornerY - areaY, areaHeight - height);
        bool changed = MathF.Abs(x - X) > 1e-4f || MathF.Abs(y - Y) > 1e-4f;
        X = x;
        Y = y;
        return changed;
    }

    private static float Fraction(float offset, float room) => room > 0 && float.IsFinite(offset) ? Math.Clamp(offset / room, 0, 1) : 0;

    private sealed record Saved(float HudX, float HudY);

    /// <summary>Reads the place from the settings file; the default when it is missing or unreadable.</summary>
    public static HudPlace Load(string path)
    {
        var place = new HudPlace();
        try
        {
            if (!File.Exists(path)) return place;
            Saved? saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(path));
            if (saved != null && float.IsFinite(saved.HudX) && float.IsFinite(saved.HudY))
            {
                place.X = Math.Clamp(saved.HudX, 0, 1);
                place.Y = Math.Clamp(saved.HudY, 0, 1);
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
        File.WriteAllText(path, JsonSerializer.Serialize(new Saved(X, Y)));
    }
}
