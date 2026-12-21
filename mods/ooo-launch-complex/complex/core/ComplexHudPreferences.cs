using System.Text.Json;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>Corner within the free space around a window (0 on the left/top, 1 on the right/bottom).</summary>
public readonly record struct HudCorner(float X, float Y)
{
    public (float X, float Y) Place(float areaX, float areaY, float areaWidth, float areaHeight, float width, float height) =>
        (areaX + X * MathF.Max(0, areaWidth - width), areaY + Y * MathF.Max(0, areaHeight - height));

    public static HudCorner From(float x, float y, float areaX, float areaY, float areaWidth, float areaHeight,
        float width, float height, HudCorner? previous = null) =>
        new(Fraction(x - areaX, areaWidth - width, previous?.X ?? 0), Fraction(y - areaY, areaHeight - height, previous?.Y ?? 0));

    private static float Fraction(float offset, float room, float fallback) => room > 0 && float.IsFinite(offset)
        ? Math.Clamp(offset / room, 0, 1) : fallback;

    internal static HudCorner? Checked(HudCorner? corner) => corner is { } value && float.IsFinite(value.X) && float.IsFinite(value.Y)
        ? new HudCorner(Math.Clamp(value.X, 0, 1), Math.Clamp(value.Y, 0, 1)) : null;
}

/// <summary>Local UI preferences. A file from a future schema is left untouched; a missing or damaged file gives the defaults.</summary>
public sealed class ComplexHudPreferences
{
    private const int Schema = 1;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public HudCorner? Launcher { get; set; }
    public HudCorner? Panel { get; set; }
    public float Scale { get; set; } = 1;
    public bool GuideSeen { get; set; }
    public bool QuickSwitchShown { get; set; } = true;
    public bool FloatingButtonShown { get; set; } = true;
    public bool KittenHudShown { get; set; } = true;
    public bool TrenchSmokeEnabled { get; set; } = true;
    public HudCorner? KittenPanel { get; set; }
    public float KittenScale { get; set; } = 1;
    public bool CanSave { get; private set; } = true;

    private sealed record Saved(int Schema, HudCorner? Launcher, HudCorner? Panel, float? Scale, bool GuideSeen,
        bool? QuickSwitchShown, bool? FloatingButtonShown, bool? KittenHudShown, HudCorner? KittenPanel, float? KittenScale,
        bool? TrenchSmokeEnabled);

    public static float ClampScale(float scale) => float.IsFinite(scale) ? Math.Clamp(scale, .6f, 1.8f) : 1;

    public void ResetLayout()
    {
        Launcher = Panel = null;
        KittenPanel = null;
        Scale = KittenScale = 1;
        QuickSwitchShown = true;
    }

    public static ComplexHudPreferences Load(string path)
    {
        var result = new ComplexHudPreferences();
        try
        {
            if (!File.Exists(path)) return result;
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (!json.RootElement.TryGetProperty("schema", out var version) || !version.TryGetInt32(out int schema)) return result;
            if (schema > Schema)
            {
                result.CanSave = false;
                return result;
            }
            if (schema != Schema || json.RootElement.Deserialize<Saved>(JsonOptions) is not { } saved) return result;
            result.Launcher = HudCorner.Checked(saved.Launcher);
            result.Panel = HudCorner.Checked(saved.Panel);
            result.Scale = ClampScale(saved.Scale ?? 1);
            result.GuideSeen = saved.GuideSeen;
            result.QuickSwitchShown = saved.QuickSwitchShown ?? true;
            result.FloatingButtonShown = saved.FloatingButtonShown ?? true;
            result.KittenHudShown = saved.KittenHudShown ?? true;
            result.TrenchSmokeEnabled = saved.TrenchSmokeEnabled ?? true;
            result.KittenPanel = HudCorner.Checked(saved.KittenPanel);
            result.KittenScale = ClampScale(saved.KittenScale ?? 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Use defaults when the local preference file cannot be read.
        }
        return result;
    }

    public void Save(string path)
    {
        if (!CanSave) return;
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
        string next = path + ".new";
        File.WriteAllText(next, JsonSerializer.Serialize(new Saved(Schema, HudCorner.Checked(Launcher), HudCorner.Checked(Panel),
            ClampScale(Scale), GuideSeen, QuickSwitchShown, FloatingButtonShown, KittenHudShown,
            HudCorner.Checked(KittenPanel), ClampScale(KittenScale), TrenchSmokeEnabled), JsonOptions));
        File.Move(next, path, overwrite: true);
    }
}
