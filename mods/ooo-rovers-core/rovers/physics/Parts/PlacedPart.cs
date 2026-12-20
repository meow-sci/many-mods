using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// One part of a craft as the rig builder sees it, written down by the adapter from the game's part tree.
/// <see cref="Index"/> is the part's place in the list, <see cref="Parent"/> its parent's index (-1 for the root),
/// <see cref="ParentConnector"/> the key of the parent's connector it hangs on ("" when mounted on a surface).
/// <see cref="PartId"/> is the part id when the catalogue knows the part, "" otherwise. Position and orientation
/// are in the vehicle's own frame (the game's vehicle assembly frame, origin at the root part).
/// Scale is the instance's uniform editor scale relative to the catalogue part.
/// </summary>
public readonly record struct PlacedPart(int Index, int Parent, string ParentConnector, string PartId, Vector3 Position, Quaternion Orientation, float Scale = 1)
{
    public float VolumeScale => Scale * Scale * Scale;
}
