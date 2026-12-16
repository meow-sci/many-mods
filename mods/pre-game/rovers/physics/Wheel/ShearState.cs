using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>What a wheel's tread remembers between steps. Starts at zero.</summary>
public struct ShearState
{
    /// <summary>
    /// Shear force the soil holds against the tread, N, (along the tread, along the axle), in the direction the tread
    /// has slipped: the soil pushes the wheel the other way.
    /// </summary>
    public Vector2 Shear;

    /// <summary>Share of the strength (0 to 1) the soil has yielded to: within it the shear is elastic.</summary>
    public float Yield;

    /// <summary>Elastic stiffness of the held shear, N/m, (along, across): follows strength / K slowly.</summary>
    public Vector2 Stiffness;

    /// <summary>
    /// Share (0 to 1) of the tread behind the deepest point (against the axle-cross-down direction) that rests on soil
    /// it pressed deeper before, so presses it along the unloading line. 1 while rolling forward. Kept at rest.
    /// </summary>
    public float UnloadBehind;

    /// <summary>The same for the tread ahead of the deepest point: 1 while rolling backward.</summary>
    public float UnloadAhead;

    /// <summary>Depth of the pit the wheel has dug, metres, at its deepest point <see cref="PitCentre"/>.</summary>
    public float Dig;

    /// <summary>
    /// Where the pit lies on the map that ruts are kept on (<see cref="GroundPatch.MapPoint"/>). The pit stays in the
    /// ground: the wheel climbs out of it like out of any hollow, and it is forgotten once the wheel cannot reach it.
    /// </summary>
    public Vector2 PitCentre;
}
