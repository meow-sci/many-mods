using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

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
    /// Share (0 to 1) of the tread behind the deepest point that unloads from the deepest overlap. It rises over a tenth
    /// of a contact length rolling forward and falls over a full contact length rolling back. Its rise is limited by
    /// <see cref="TravelBehind"/>.
    /// </summary>
    public float UnloadBehind;

    /// <summary>The same for the tread ahead of the deepest point: 1 while rolling backward.</summary>
    public float UnloadAhead;

    /// <summary>
    /// Signed hub travel accumulated while touching, in local contact lengths, clamped from zero to one and a half.
    /// Forward travel increases the reach behind the hub and reverse travel subtracts it. Kept with the unload shares
    /// at rest and through loss of contact.
    /// </summary>
    public float TravelBehind;

    /// <summary>The same ahead of the hub, increasing with reverse travel.</summary>
    public float TravelAhead;

    /// <summary>Depth of the pit the wheel has dug, metres, at its deepest point <see cref="PitCentre"/>.</summary>
    public float Dig;

    /// <summary>
    /// Where the pit lies on the map that ruts are kept on (<see cref="GroundPatch.MapPoint"/>). The pit stays in the
    /// ground: the wheel climbs out of it like out of any hollow, and it is forgotten once the wheel cannot reach it.
    /// </summary>
    public Vector2 PitCentre;
}
