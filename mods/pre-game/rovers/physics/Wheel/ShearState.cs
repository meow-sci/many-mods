using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>What a wheel's tread remembers between steps. Starts at zero.</summary>
public struct ShearState
{
    /// <summary>Mean shear displacement of the patch, (along the tread, along the axle), metres.</summary>
    public Vector2 Shear;

    /// <summary>-1 to 1: which side of the patch leads (+1 toward the axle-cross-down direction). Kept at rest.</summary>
    public float RollSide;

    /// <summary>How far the wheel has dug itself in, metres.</summary>
    public float Dig;
}
