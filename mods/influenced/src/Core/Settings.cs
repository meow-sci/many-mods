using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MeowSci.Influenced.Core;

/// <summary>How much branding "Auto apply brand" puts on a vessel at launch.</summary>
public enum BrandingLevel
{
    /// <summary>One logo on a small vessel, two on a large one.</summary>
    Tasteful,

    /// <summary>Several logos, bigger, on more sides. Called "Not Tasteful" (NotTasteful) before 2026-12-09.</summary>
    Tacky,

    /// <summary>Logos everywhere: overlapping, oversized, at odd angles.</summary>
    Influencer,
}

/// <summary>Reading a <see cref="BrandingLevel"/> from text, old names included.</summary>
public static class BrandingLevels
{
    /// <summary>
    /// Parses a level name ("Tasteful", "Tacky", "Influencer", case and spaces ignored). "NotTasteful", Tacky's name
    /// until 2026-12-09, still reads as <see cref="BrandingLevel.Tacky"/> so older settings keep their choice.
    /// </summary>
    public static bool TryParse(string? text, out BrandingLevel level)
    {
        var name = (text ?? "").Replace(" ", "");
        if (name.Equals("NotTasteful", StringComparison.OrdinalIgnoreCase))
        {
            level = BrandingLevel.Tacky;
            return true;
        }
        return Enum.TryParse(name, ignoreCase: true, out level) && Enum.IsDefined(level)
               && !int.TryParse(name, out _);
    }
}

/// <summary>Writes a level by name; reads names old and new (see <see cref="BrandingLevels.TryParse"/>), else Tasteful.</summary>
public sealed class BrandingLevelConverter : JsonConverter<BrandingLevel>
{
    public override BrandingLevel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number)
            && Enum.IsDefined((BrandingLevel)number))
            return (BrandingLevel)number;
        return reader.TokenType == JsonTokenType.String && BrandingLevels.TryParse(reader.GetString(), out var level)
            ? level
            : BrandingLevel.Tasteful;
    }

    public override void Write(Utf8JsonWriter writer, BrandingLevel value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString());
}

/// <summary>The mod's global settings, saved as settings.json in the mod's data folder.</summary>
public sealed class InfluencedSettings
{
    /// <summary>The brand other screens default to (a brand name; empty while there are none).</summary>
    public string CurrentBrand { get; set; } = "";

    /// <summary>Brand every vessel automatically when it is launched.</summary>
    public bool AutoApplyEnabled { get; set; }

    /// <summary>How much "Auto apply brand" applies.</summary>
    [JsonConverter(typeof(BrandingLevelConverter))]
    public BrandingLevel AutoApplyLevel { get; set; } = BrandingLevel.Tasteful;

    /// <summary>The longer side of a logo placed by hand, in metres (Q/E change it while placing).</summary>
    public double PlaceSizeMetres { get; set; } = 2.0;

    /// <summary>Opacity of the hover preview while placing.</summary>
    public double PreviewAlpha { get; set; } = 0.6;

    /// <summary>Keep placing after a click (Esc or right-click ends); otherwise one click places one logo.</summary>
    public bool StayInPlaceMode { get; set; }

    /// <summary>Smallest logo preview on the Brands tab, in text heights.</summary>
    public const double MinThumbnailScale = 3.0;

    /// <summary>Largest logo preview on the Brands tab, in text heights.</summary>
    public const double MaxThumbnailScale = 14.0;

    /// <summary>Side of a logo preview on the Brands tab, in text heights (so it follows the interface scale).</summary>
    public double ThumbnailScale { get; set; } = 6.0;

    /// <summary>
    /// Built-in brands already copied into the player's brands (see <see cref="BuiltInBrands"/>), so one the player
    /// deleted or renamed is not copied back.
    /// </summary>
    public List<string> InstalledBuiltInBrands { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Reads settings from <paramref name="path"/>; defaults when it is missing or unreadable.</summary>
    public static InfluencedSettings Load(string path, out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(path))
                return new InfluencedSettings();
            var settings = JsonSerializer.Deserialize<InfluencedSettings>(File.ReadAllText(path), Options)
                           ?? new InfluencedSettings();
            settings.Sanitize();
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"settings.json unreadable, using defaults: {ex.Message}";
            return new InfluencedSettings();
        }
    }

    /// <summary>Writes settings atomically (temp file + move).</summary>
    public void Save(string path)
    {
        Sanitize();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Clamps values a hand-edited file could break.</summary>
    public void Sanitize()
    {
        CurrentBrand ??= "";
        InstalledBuiltInBrands ??= new List<string>();
        if (!Enum.IsDefined(AutoApplyLevel))
            AutoApplyLevel = BrandingLevel.Tasteful;
        PlaceSizeMetres = double.IsFinite(PlaceSizeMetres) ? Math.Clamp(PlaceSizeMetres, 0.05, 100.0) : 2.0;
        PreviewAlpha = double.IsFinite(PreviewAlpha) ? Math.Clamp(PreviewAlpha, 0.1, 1.0) : 0.6;
        ThumbnailScale = double.IsFinite(ThumbnailScale)
            ? Math.Clamp(ThumbnailScale, MinThumbnailScale, MaxThumbnailScale)
            : 6.0;
    }
}
