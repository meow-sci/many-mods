using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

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
    private readonly int[] _body = new int[MaxObstacles];
    private readonly float[] _radius = new float[MaxObstacles], _bodyReach = new float[MaxObstacles];
    private Vector3[] _vertices = new Vector3[MaxObstacles * 32];
    // The same vertices as separate x, y and z rows, which a hull's support scans several at a time.
    private float[] _x = new float[MaxObstacles * 32], _y = new float[MaxObstacles * 32], _z = new float[MaxObstacles * 32];
    private int _vertexCount;

    public int Count { get; private set; }

    public ref ConvexShape this[int i] => ref _shapes[i];

    /// <summary>The first child of a loose body holds its motion and summed impulses. Other shapes represent themselves.</summary>
    internal int BodyIndex(int i) => _body[i];

    /// <summary>The impulse the rover gave the body, summed on its first child for a compound.</summary>
    public ref Vector3 ImpulseOn(int i) => ref _impulses[i];

    /// <summary>The angular impulse about the body's centre of mass, also summed on its first child.</summary>
    public ref Vector3 AngularImpulseOn(int i) => ref _angularImpulses[i];

    /// <summary>Hull and triangle vertices of every shape, in each shape's own axes.</summary>
    internal Vector3[] Vertices => _vertices;
    internal float[] VertexX => _x;
    internal float[] VertexY => _y;
    internal float[] VertexZ => _z;

    /// <summary>Bounding radius around the shape's own origin, including the farthest vertex of a hull or triangle.</summary>
    internal float Radius(int i) => _radius[i];

    /// <summary>How far any child of this body can reach from its centre of mass, for swept bounds and energy.</summary>
    internal float BodyReach(int i) => _bodyReach[_body[i]];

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
        Vector3 size = shape.HalfSize;
        _radius[Count] = shape.Kind switch
        {
            ShapeKind.Sphere => size.X,
            ShapeKind.Capsule => size.X + size.Y,
            ShapeKind.Cylinder => MathF.Sqrt(size.X * size.X + size.Y * size.Y),
            ShapeKind.Box => size.Length(),
            _ => MathF.Sqrt(most)
        };
        int body = Count;
        float reach = _radius[Count];
        if (shape.BodyId != 0)
        {
            reach += shape.BodyOffset.Length();
            for (int i = 0; i < Count; i++)
                if (_shapes[i].BodyId == shape.BodyId) { body = i; break; }
        }
        if (!float.IsFinite(reach)) return false;
        _body[Count] = body;
        _bodyReach[body] = body == Count ? reach : MathF.Max(reach, _bodyReach[body]);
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
        float norm = s.Orientation.LengthSquared();
        if (!Finite(s.Position) || !Finite(s.HalfSize) || !float.IsFinite(norm) || norm < 1e-6f
            || !Finite(s.Velocity) || !Finite(s.AngularVelocity) || !float.IsFinite(s.InverseMass) || s.InverseMass < 0
            || !float.IsFinite(s.Grip) || (s.BodyId == 0 ? s.BodyOffset != Vector3.Zero : s.InverseMass == 0 || !Finite(s.BodyOffset)))
            return false;
        if (s.InverseMass > 0)
        {
            ref readonly Matrix4x4 m = ref s.InverseInertia;
            if (!float.IsFinite(m.M11 + m.M12 + m.M13 + m.M21 + m.M22 + m.M23 + m.M31 + m.M32 + m.M33)) return false;
        }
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
