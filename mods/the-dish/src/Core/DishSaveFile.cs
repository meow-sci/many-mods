using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MeowSci.TheDish.Core;

/// <summary>One dish as a game save keeps it: the vessel, which of its dishes, and what the player set.</summary>
public sealed class SavedDish
{
    public string Vehicle { get; set; } = "";
    public int Index { get; set; }
    public string Mode { get; set; } = nameof(DishMode.Track);
    public double AzimuthDegrees { get; set; }
    public double ZenithDegrees { get; set; }
}

/// <summary>
/// <c>the-dish.json</c> in a game save's folder: the player's choices. Where a dish points is not stored, it follows
/// from them. A missing or unreadable file means every dish tracks.
/// </summary>
public sealed class DishSaveFile
{
    public const string FileName = "the-dish.json";
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public int Version { get; set; } = CurrentVersion;
    public bool RealParkesSpeed { get; set; }
    public List<SavedDish> Dishes { get; set; } = new();

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>The file's contents; null when it is not a file this version can read.</summary>
    public static DishSaveFile? Parse(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize<DishSaveFile>(json, Options);
            if (file is not { Version: CurrentVersion }) return null;
            file.Dishes ??= new List<SavedDish>();
            file.Dishes.RemoveAll(d => d is null || string.IsNullOrEmpty(d.Vehicle) || d.Index < 0
                || !double.IsFinite(d.AzimuthDegrees) || !double.IsFinite(d.ZenithDegrees));
            return file;
        }
        catch (JsonException) { return null; }
    }

    public void Write(string folder) => File.WriteAllText(Path.Combine(folder, FileName), ToJson());

    public static DishSaveFile? Read(string folder)
    {
        string path = Path.Combine(folder, FileName);
        return File.Exists(path) ? Parse(File.ReadAllText(path)) : null;
    }

    public static DishMode ModeOf(SavedDish dish)
        => Enum.TryParse(dish.Mode, ignoreCase: true, out DishMode mode) && Enum.IsDefined(mode) ? mode : DishMode.Track;
}
