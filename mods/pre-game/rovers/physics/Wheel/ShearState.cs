using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>What a wheel's tread remembers between steps. Starts at zero.</summary>
public struct ShearState
{
    /// <summary>Mean shear displacement of the patch, (along the tread, along the axle), metres.</summary>
    public Vector2 Shear;

    /// <summary>
    /// Shear strength, N, that the soil under the tread had when it was sheared to B: the force never uses more, so
    /// strength gained while B stands carries no shear yet.
    /// </summary>
    public float Strength;

    /// <summary>
    /// Mobilised share (0 to 1) of B where its last unloading began, and where that unloading turned back: the ends of
    /// the open shear loop. Equal when B is on fresh soil (no loop).
    /// </summary>
    public float TurnShare, ReverseShare;

    /// <summary>-1 to 1: which side of the patch leads (+1 toward the axle-cross-down direction). Kept at rest.</summary>
    public float RollSide;

    /// <summary>Depth of the pit the wheel has dug, metres, at its deepest point <see cref="PitCentre"/>.</summary>
    public float Dig;

    /// <summary>
    /// Where the pit lies on the map that ruts are kept on (<see cref="GroundPatch.MapPoint"/>). The pit stays in the
    /// ground: the wheel climbs out of it like out of any hollow, and it is forgotten once the wheel cannot reach it.
    /// </summary>
    public Vector2 PitCentre;
}
