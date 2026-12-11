namespace MeowSci.Influenced.Core;

public sealed partial class PlacementPose
{
    /// <summary>
    /// The place-mode keys as shown to players: on the Settings tab and in the hint beside the cursor while placing.
    /// </summary>
    public static readonly (string Keys, string Action)[] KeyHints =
    [
        ("A / D", "Rotate"),
        ("W", "Vertical flip"),
        ("S", "Horizontal flip"),
        ("Q / E", "Resize"),
        ("R", "Wrap round hull / flat"),
    ];
}
