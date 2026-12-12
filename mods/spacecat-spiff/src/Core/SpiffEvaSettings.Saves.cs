using KSA;

namespace MeowSci.SpacecatSpiff;

internal sealed partial class SpiffEvaSettings
{
    /// <summary>What a save keeps of these settings. The original control part is not kept; after a load "Back to EVA" uses the kitten's default control frame.</summary>
    public SpiffModeRecord Capture(SpiffFlightSettings? current) => new()
    {
        Original = _flight.Capture(),
        OriginalControlMode = _controlMode,
        Current = current?.Capture(),
    };

    public SpiffEvaSettings(SpiffModeRecord record)
    {
        _flight = new SpiffFlightSettings(record.Original);
        _controlPart = null;
        _controlConnector = null;
        _controlMode = record.OriginalControlMode;
    }
}
