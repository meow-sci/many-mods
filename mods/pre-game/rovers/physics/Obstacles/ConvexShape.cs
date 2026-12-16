using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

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
    public Vector3 Velocity, AngularVelocity;

    /// <summary>0 for shapes that do not move when pushed.</summary>
    public float InverseMass;

    /// <summary>Inverse inertia about <see cref="Position"/> in the solver's (world) axes, not the shape's own: the adapter turns it.</summary>
    public Matrix4x4 InverseInertia;

    /// <summary>Friction of its surface against the tread, 0 to 1.</summary>
    public float Grip;

    /// <summary>The adapter's id, so contacts can be matched from one step to the next.</summary>
    public int Id;
}
