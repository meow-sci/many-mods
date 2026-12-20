using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// One step of the host, in its physics frame with the chassis reference point (the craft's centre of mass) at the
/// origin: <see cref="GroundPatch"/> and <see cref="ObstacleSet"/> are placed relative to it.
/// </summary>
public struct StepInput
{
    public float Dt;

    /// <summary>Velocity of the reference point and angular velocity of the craft, as the host has them now.</summary>
    public Vector3 Velocity, AngularVelocity;

    /// <summary>Turns the rover frame (+X up, +Y right, +Z forward) into the solver's frame.</summary>
    public Quaternion Orientation;

    /// <summary>
    /// What the host adds itself in its step (gravity, thrust, drag): acceleration of every mass, and angular
    /// acceleration of the whole craft. The solver includes them and leaves them out of what it hands back.
    /// </summary>
    public Vector3 Acceleration, AngularAcceleration;

    /// <summary>Against gravity, unit.</summary>
    public Vector3 Up;

    /// <summary>Surface gravity, m/s2, for the soil's weight.</summary>
    public float Gravity;

    /// <summary>Report the net wheel contact force for the live telemetry HUD.</summary>
    public bool MeasureForces;
}
