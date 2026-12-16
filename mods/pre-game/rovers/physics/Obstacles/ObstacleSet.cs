using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// The solid shapes near one rover for one step, filled by the adapter, and the impulses the rover gives each of them.
/// Buffers are reused: only a hull with more vertices than ever before allocates.
/// </summary>
public sealed class ObstacleSet
{
    public const int MaxObstacles = 24;

    private readonly ConvexShape[] _shapes = new ConvexShape[MaxObstacles];
    private readonly Vector3[] _impulses = new Vector3[MaxObstacles];
    private readonly Vector3[] _angularImpulses = new Vector3[MaxObstacles];
    private readonly float[] _vertexReach = new float[MaxObstacles];
    private Vector3[] _vertices = new Vector3[MaxObstacles * 32];
    // The same vertices as separate x, y and z rows, which a hull's support scans several at a time.
    private float[] _x = new float[MaxObstacles * 32], _y = new float[MaxObstacles * 32], _z = new float[MaxObstacles * 32];
    private int _vertexCount;

    public int Count { get; private set; }

    public ref ConvexShape this[int i] => ref _shapes[i];

    /// <summary>The impulse the rover gave obstacle <paramref name="i"/> in this step, summed by the solver.</summary>
    public ref Vector3 ImpulseOn(int i) => ref _impulses[i];

    public ref Vector3 AngularImpulseOn(int i) => ref _angularImpulses[i];

    /// <summary>Hull and triangle vertices of every shape, in each shape's own axes.</summary>
    internal Vector3[] Vertices => _vertices;
    internal float[] VertexX => _x;
    internal float[] VertexY => _y;
    internal float[] VertexZ => _z;

    /// <summary>How far a hull's or triangle's farthest vertex lies from its origin, found once when it is added.</summary>
    internal float VertexReach(int i) => _vertexReach[i];

    /// <summary>A hull's or triangle's vertices in its own axes (for a broad phase or a drawing); empty for other kinds.</summary>
    public ReadOnlySpan<Vector3> VerticesOf(in ConvexShape shape) =>
        shape.Kind is ShapeKind.Hull or ShapeKind.Triangle ? _vertices.AsSpan(shape.FirstVertex, shape.VertexCount) : default;

    public void Clear()
    {
        Count = 0;
        _vertexCount = 0;
    }

    /// <summary>
    /// Adds a shape; false when the set is full or the shape cannot be used (not finite, no size, vertices missing).
    /// When there are more shapes than places, the adapter adds the nearest first.
    /// </summary>
    public bool TryAdd(in ConvexShape shape)
    {
        if (Count >= MaxObstacles || !IsUsable(shape)) return false;
        _shapes[Count] = shape;
        _shapes[Count].Orientation = Quaternion.Normalize(shape.Orientation);
        _impulses[Count] = default;
        _angularImpulses[Count] = default;
        float most = 0;
        if (shape.Kind is ShapeKind.Hull or ShapeKind.Triangle)
            foreach (var v in _vertices.AsSpan(shape.FirstVertex, shape.VertexCount)) most = MathF.Max(most, v.LengthSquared());
        _vertexReach[Count] = MathF.Sqrt(most);
        Count++;
        return true;
    }

    /// <summary>Stores vertices for a hull or triangle and returns the index of the first, for <see cref="ConvexShape.FirstVertex"/>.</summary>
    public int AddVertices(ReadOnlySpan<Vector3> vertices)
    {
        int first = _vertexCount;
        if (first + vertices.Length > _vertices.Length)
        {
            int size = Math.Max(_vertices.Length * 2, first + vertices.Length);
            Array.Resize(ref _vertices, size);
            Array.Resize(ref _x, size);
            Array.Resize(ref _y, size);
            Array.Resize(ref _z, size);
        }
        vertices.CopyTo(_vertices.AsSpan(first));
        for (int i = 0; i < vertices.Length; i++)
        {
            _x[first + i] = vertices[i].X;
            _y[first + i] = vertices[i].Y;
            _z[first + i] = vertices[i].Z;
        }
        _vertexCount += vertices.Length;
        return first;
    }

    private bool IsUsable(in ConvexShape s)
    {
        if (!Finite(s.Position) || !Finite(s.HalfSize) || !float.IsFinite(s.Orientation.X + s.Orientation.Y + s.Orientation.Z + s.Orientation.W)
            || s.Orientation.LengthSquared() < 1e-6f)
            return false;
        switch (s.Kind)
        {
            case ShapeKind.Sphere: return s.HalfSize.X > 0;
            case ShapeKind.Capsule: return s.HalfSize.X > 0 && s.HalfSize.Y >= 0;
            case ShapeKind.Cylinder: return s.HalfSize.X > 0 && s.HalfSize.Y > 0;
            case ShapeKind.Box: return s.HalfSize.X >= 0 && s.HalfSize.Y >= 0 && s.HalfSize.Z >= 0;
            case ShapeKind.Hull:
            case ShapeKind.Triangle:
                if (s.FirstVertex < 0 || s.VertexCount < 1 || s.FirstVertex + s.VertexCount > _vertexCount) return false;
                if (s.Kind == ShapeKind.Triangle && s.VertexCount != 3) return false;
                for (int i = 0; i < s.VertexCount; i++)
                    if (!Finite(_vertices[s.FirstVertex + i])) return false;
                return true;
            default: return false;
        }
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
