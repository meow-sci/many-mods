using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// One step seen from the floor of a much heavier free body, such as the inside of a turning drum (docs/rovers/physics.md,
/// "Floors that move"). The frame goes with the body's material at the craft's reference point and does not turn: there a
/// craft at rest on the floor has no speed, the floor turns under it about its own reference point, and its pull towards
/// the body's axis is a plain uniform acceleration. The solver itself needs to know nothing of it.
/// </summary>
public readonly struct FloorFrame
{
    /// <summary>The craft's reference point from the body's centre of mass, and the body's spin, host axes.</summary>
    public readonly Vector3 FromCentre, Spin;

    /// <summary>Velocity and acceleration of the body's material at the reference point.</summary>
    public readonly Vector3 Material, Acceleration;

    /// <summary>
    /// What to take off the velocities the host has now, and what to add to the one the solver gives back. The host moves a
    /// body straight on by the velocity a step ends with, so a velocity belongs to the middle of the step it was made in,
    /// not to the pose. Taken at the pose, a floor turning at 1 g seems to rise by 0.08 m/s for ever, and dampers stand a
    /// rover 9 mm too high.
    /// </summary>
    public readonly Vector3 Before, After;

    /// <summary>With less pull than this, m/s2, a body is nothing to stand on: it hardly turns, or its axis is right here.</summary>
    public const float LeastPull = 0.05f;

    public bool Pulls => Acceleration.LengthSquared() > LeastPull * LeastPull;

    /// <param name="last">Length of the step that made the craft's velocity: 0 when it was not one in this frame.</param>
    /// <param name="dt">Length of the step to come. The game cuts its last step of a frame short, so the two differ.</param>
    public FloorFrame(Vector3 fromCentre, Vector3 bodyVelocity, Vector3 spin, float last, float dt)
    {
        FromCentre = fromCentre;
        Spin = spin;
        Material = bodyVelocity + Vector3.Cross(spin, fromCentre);
        Acceleration = Vector3.Cross(spin, Vector3.Cross(spin, fromCentre));
        Before = Material - Acceleration * (0.5f * last);
        After = Material - Acceleration * (0.5f * dt);
    }

    /// <summary>A shape of the body itself: it only turns, about the reference point (where the solver has its origin).</summary>
    public static void CarryOwn(ref ConvexShape shape)
    {
        shape.Velocity = default;
        shape.BodyOffset = shape.Position;
    }

    /// <summary>A shape of anything else, moving on its own.</summary>
    public void CarryOther(ref ConvexShape shape) => shape.Velocity -= Before;

    /// <summary>The angular impulse on the body about its centre of mass, from the solver's, which is about the reference point.</summary>
    public Vector3 AboutCentre(Vector3 impulse, Vector3 angularImpulse) => angularImpulse + Vector3.Cross(FromCentre, impulse);

    /// <summary>
    /// What pulls a craft moving at <paramref name="velocity"/> (host frame) onto the floor, m/s2, against
    /// <paramref name="up"/>, which points towards the axis. Only where <see cref="Pulls"/>.
    /// </summary>
    public float Gravity(Vector3 hostAcceleration, Vector3 velocity, out Vector3 up)
    {
        up = Vector3.Normalize(Acceleration);
        Vector3 felt = hostAcceleration - Acceleration - 2 * Vector3.Cross(Spin, velocity - Material);
        return MathF.Max(0, -Vector3.Dot(felt, up));
    }
}
