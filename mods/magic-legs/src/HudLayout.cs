// Adapted from the Conductor HUD. Only position and size are persisted.
using System.Text.Json;

namespace MeowSci.MagicLegs;

// Position is a fraction of the space left around the panel, so it survives a resolution change.
internal readonly record struct HudLayout(float X, float Y, float Scale, float Trim = 0)
{
    // Widths in font units. Allow 1.6 units of horizontal travel before scaling.
    internal const float FullWidth = 18.6f, MaxTrim = 1.6f;
    internal float Width => FullWidth - Trim;
    internal static HudLayout Default => new(.12f, .36f, 1);
    internal static float ClampScale(float value) => float.IsFinite(value) ? Math.Clamp(value, .6f, 1.8f) : 1;

    internal HudLayout Move(float x, float y, float roomX, float roomY) =>
        new(roomX > 0 ? Math.Clamp(x / roomX, 0, 1) : X,
            roomY > 0 ? Math.Clamp(y / roomY, 0, 1) : Y, Scale, Trim);

    // First use the free slider width. Scale only the distance beyond either endpoint.
    internal HudLayout ResizeWidth(float width, float dx)
    {
        if (width <= 0 || dx == 0) return this;
        float target = Width * (1 + dx / width);
        float next = Math.Clamp(target, FullWidth - MaxTrim, FullWidth);
        return this with { Trim = FullWidth - next, Scale = ClampScale(Scale * (target / next)) };
    }

    // Project onto the starting diagonal, as in the rover HUD. Never compound per-frame deltas.
    internal static float Resize(float scale, float width, float height, float dx, float dy)
    {
        float lengthSquared = width * width + height * height;
        return lengthSquared > 0 ? ClampScale(scale * (1 + (dx * width + dy * height) / lengthSquared)) : scale;
    }

    internal static HudLayout Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return Default;
            var layout = JsonSerializer.Deserialize<HudLayout>(File.ReadAllText(path));
            if (layout.Scale <= 0) return Default;
            return new(Math.Clamp(layout.X, 0, 1), Math.Clamp(layout.Y, 0, 1), ClampScale(layout.Scale),
                Math.Clamp(layout.Trim, 0, MaxTrim));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Default;
        }
    }

    internal void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[magic-legs] Could not save HUD layout: {ex.Message}");
        }
    }
}
