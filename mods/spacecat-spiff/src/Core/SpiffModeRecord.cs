using System;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>A kitten's saved Spacecat Spiff mode (JSON in the anchor record's Mode attribute, docs/saves.md).</summary>
internal sealed class SpiffModeRecord
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    /// <summary>The EVA flight-computer settings and control mode to restore on "Back to EVA".</summary>
    public SpiffFlightSettings.Saved Original { get; set; } = new();
    public KittenControlMode OriginalControlMode { get; set; }
    /// <summary>The flight-computer settings in Spacecat Spiff mode at save time.</summary>
    public SpiffFlightSettings.Saved? Current { get; set; }

    public static void Validate(SpiffModeRecord record)
    {
        if (record == null || record.Version != CurrentVersion)
            throw new InvalidOperationException("Unsupported Spacecat Spiff mode record.");
        SpiffFlightSettings.Validate(record.Original);
        if (!Enum.IsDefined(record.OriginalControlMode)) throw new InvalidOperationException("Invalid EVA control mode.");
        if (record.Current != null) SpiffFlightSettings.Validate(record.Current);
    }
}
