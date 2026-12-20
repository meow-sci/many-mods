using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

public enum ShapeKind : byte { Sphere, Capsule, Box, Cylinder, Hull, Triangle }

/// <summary>
/// A solid convex shape near the rover: a boulder, a floor, a pad, another vehicle's part (docs/rovers/physics.md, "Obstacles").
/// Sizes and vertices are in the shape's own axes; <see cref="Orientation"/> turns them into the solver's frame and
/// <see cref="Position"/> places them. Capsules and cylinders lie along their local Y, as in Bepu.
/// </summary>
public struct ConvexShape
{
    public ShapeKind Kind;

    /// <summary>Box: half extents. Sphere: X = radius. Capsule and cylinder: X = radius, Y = half length.</summary>
    public Vector3 HalfSize;

    /// <summary>Hull and triangle: where their vertices start in <see cref="ObstacleSet"/> and how many (3 for a triangle).</summary>
    public int FirstVertex, VertexCount;

    public Vector3 Position;
    public Quaternion Orientation;

    /// <summary>Velocity at the body's centre of mass, and its spin, both in world axes.</summary>
    public Vector3 Velocity, AngularVelocity;

    /// <summary>Children of the same loose body share a nonzero id. Zero identifies an independent shape.</summary>
    public int BodyId;

    /// <summary>From the body's centre of mass to this shape's origin, in world axes.</summary>
    public Vector3 BodyOffset;
    public readonly Vector3 BodyCentre => Position - BodyOffset;

    internal readonly Vector3 VelocityAt(Vector3 point) => Velocity + Vector3.Cross(AngularVelocity, point - BodyCentre);

    /// <summary>Predict the same translation and turn for plate contact memory and for substep motion.</summary>
    internal readonly Vector3 Travel(float dt, out Quaternion turn, out Vector3 offset)
    {
        turn = Orientation;
        offset = BodyOffset;
        Vector3 travel = Velocity * dt;
        if (InverseMass > 0 && AngularVelocity != Vector3.Zero)
        {
            turn = HostPose.Turn(Orientation, AngularVelocity, dt);
            if (BodyOffset != Vector3.Zero)
            {
                offset = Vector3.Transform(BodyOffset, turn * Quaternion.Conjugate(Orientation));
                travel += offset - BodyOffset;
            }
        }
        return travel;
    }

    /// <summary>0 for shapes that do not move when pushed.</summary>
    public float InverseMass;

    /// <summary>Inverse inertia about <see cref="BodyCentre"/> in the solver's world axes.</summary>
    public Matrix4x4 InverseInertia;

    /// <summary>Friction of its surface against the tread, 0 to 1.</summary>
    public float Grip;

    /// <summary>The adapter's id, so contacts can be matched from one step to the next.</summary>
    public int Id;
}
