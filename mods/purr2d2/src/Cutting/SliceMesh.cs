using Brutal.Numerics;

namespace Purr2D2.Cutting;

internal readonly record struct SlicePlane(CutPoint Normal, double Offset)
{
    internal double Distance(CutPoint point) => CutPoint.Dot(Normal, point) - Offset;
}
internal enum SliceCutKind { Metal, Wood }

/// <summary>Everything a vertex carries besides its position, at the precision the game stores it.</summary>
internal readonly record struct SliceAttribute(float3 Normal, float2 Uv)
{
    internal static SliceAttribute Lerp(in SliceAttribute a, in SliceAttribute b, float t) => new(
        Unit(a.Normal + (b.Normal - a.Normal) * t, a.Normal), a.Uv + (b.Uv - a.Uv) * t);
    internal static float3 Unit(float3 value, float3 fallback)
    {
        float length = value.Length();
        return length > 1e-12f && float.IsFinite(length) ? value / length : fallback;
    }
    internal SliceAttribute Reversed => new(-Normal, Uv);
}

/// <summary>Indexed triangles: three corners per face, one material per face.</summary>
internal sealed record SliceMesh(CutPoint[] Positions, SliceAttribute[] Attributes, int[] Corners, int[] Materials)
{
    internal static readonly SliceMesh Empty = new([], [], [], []);
    internal int FaceCount => Materials.Length;
}

/// <summary>One native primitive, copied as it is stored.</summary>
internal sealed record SlicePrimitive(float3[] Positions, float3[] Normals, float2[] Uvs, int[] Indices, int Material);

/// <summary>
/// The surfaces of one subpart. The game thread only copies buffers; <see cref="Load"/> turns them into geometry on
/// the worker. Missing or damaged data is repaired here, so that nothing after this has to consider it.
/// </summary>
internal sealed class SliceSource
{
    private readonly SliceMesh? _ready;
    private readonly SlicePrimitive[] _primitives = [];
    private readonly double4x4 _transform = double4x4.Identity;
    private readonly Action<SlicePrimitive>? _deform;

    internal SliceSource(SliceMesh ready) => _ready = ready;
    /// <param name="deform">Runs on the worker before the transform; may move the copied positions and normals.</param>
    internal SliceSource(SlicePrimitive[] primitives, double4x4 transform, Action<SlicePrimitive>? deform = null)
    { _primitives = primitives; _transform = transform; _deform = deform; }

    internal int FaceCount => _ready?.FaceCount ?? _primitives.Sum(p => p.Indices.Length / 3);
    internal long Bytes => _ready != null ? _ready.Positions.LongLength * 44 + _ready.Corners.LongLength * 4 + _ready.Materials.LongLength * 4
        : _primitives.Sum(p => p.Positions.LongLength * 32 + p.Indices.LongLength * 4);

    internal SliceMesh Load()
    {
        if (_ready != null) return _ready;
        int vertices = _primitives.Sum(p => p.Positions.Length), faces = _primitives.Sum(p => p.Indices.Length / 3);
        var positions = new CutPoint[vertices]; var attributes = new SliceAttribute[vertices];
        var corners = new int[faces * 3]; var materials = new int[faces];
        var m = _transform;
        // Normals follow the cofactor matrix: the inverse transpose without needing an inverse.
        double n11 = m.M22 * m.M33 - m.M23 * m.M32, n12 = m.M23 * m.M31 - m.M21 * m.M33, n13 = m.M21 * m.M32 - m.M22 * m.M31;
        double n21 = m.M32 * m.M13 - m.M33 * m.M12, n22 = m.M33 * m.M11 - m.M31 * m.M13, n23 = m.M31 * m.M12 - m.M32 * m.M11;
        double n31 = m.M12 * m.M23 - m.M13 * m.M22, n32 = m.M13 * m.M21 - m.M11 * m.M23, n33 = m.M11 * m.M22 - m.M12 * m.M21;
        double determinant = m.M11 * n11 + m.M12 * n12 + m.M13 * n13;
        bool reflected = determinant < 0; double sign = reflected ? -1 : 1;
        int vertexBase = 0, face = 0;
        foreach (var primitive in _primitives)
        {
            _deform?.Invoke(primitive);
            int count = primitive.Positions.Length;
            bool normals = primitive.Normals.Length == count, uvs = primitive.Uvs.Length == count, missing = !normals;
            for (int i = 0; i < count; i++)
            {
                var p = primitive.Positions[i];
                positions[vertexBase + i] = new(p.X * m.M11 + p.Y * m.M21 + p.Z * m.M31 + m.M41,
                    p.X * m.M12 + p.Y * m.M22 + p.Z * m.M32 + m.M42, p.X * m.M13 + p.Y * m.M23 + p.Z * m.M33 + m.M43);
                var normal = default(float3);
                if (normals)
                {
                    var n = primitive.Normals[i];
                    var turned = new CutPoint(n.X * n11 + n.Y * n21 + n.Z * n31, n.X * n12 + n.Y * n22 + n.Z * n32,
                        n.X * n13 + n.Y * n23 + n.Z * n33);
                    double length = turned.Length;
                    // Some stock vertices have a normal of 1e-17: no direction, only rounding.
                    if (n.Length() > 1e-6f && length > 0 && double.IsFinite(length)) normal = Float(turned * (sign / length));
                    else missing = true;
                }
                var uv = uvs ? primitive.Uvs[i] : default;
                attributes[vertexBase + i] = new(normal, float.IsFinite(uv.X) && float.IsFinite(uv.Y) ? uv : default);
            }
            int first = face;
            for (int i = 0; i + 2 < primitive.Indices.Length; i += 3)
            {
                int a = primitive.Indices[i], b = primitive.Indices[i + 1], c = primitive.Indices[i + 2];
                if ((uint)a >= count || (uint)b >= count || (uint)c >= count) continue;
                if (!positions[vertexBase + a].Finite || !positions[vertexBase + b].Finite || !positions[vertexBase + c].Finite) continue;
                corners[face * 3] = vertexBase + a;
                corners[face * 3 + 1] = vertexBase + (reflected ? c : b); corners[face * 3 + 2] = vertexBase + (reflected ? b : c);
                materials[face++] = primitive.Material;
            }
            if (missing) AddNormals(positions, attributes, corners.AsSpan(first * 3, (face - first) * 3));
            vertexBase += count;
        }
        if (face != faces) { Array.Resize(ref corners, face * 3); Array.Resize(ref materials, face); }
        return new(positions, attributes, corners, materials);
    }

    /// <summary>Vertices without a usable normal get the average of their faces.</summary>
    private static void AddNormals(CutPoint[] positions, SliceAttribute[] attributes, ReadOnlySpan<int> corners)
    {
        var sums = new Dictionary<int, CutPoint>();
        for (int i = 0; i < corners.Length; i += 3)
        {
            var a = positions[corners[i]];
            var normal = CutPoint.Cross(positions[corners[i + 1]] - a, positions[corners[i + 2]] - a);
            for (int k = 0; k < 3; k++)
                if (attributes[corners[i + k]].Normal == default)
                    sums[corners[i + k]] = sums.GetValueOrDefault(corners[i + k]) + normal;
        }
        foreach (var (vertex, sum) in sums)
        {
            double length = sum.Length;
            attributes[vertex] = attributes[vertex] with { Normal = length > 0 ? Float(sum * (1 / length)) : new float3(0, 0, 1) };
        }
    }

    internal static float3 Float(CutPoint p) => new((float)p.X, (float)p.Y, (float)p.Z);
}

/// <summary>Volume integrals of closed triangles at density one. Adding the two sides of a cut gives the whole.</summary>
internal struct SliceVolume(CutPoint origin)
{
    // Relative to a point near the geometry, so that large assembly coordinates cost no precision.
    private readonly CutPoint _origin = origin;
    private double _volume, _x, _y, _z, _xx, _yy, _zz, _xy, _xz, _yz;

    internal void Add(CutPoint a, CutPoint b, CutPoint c)
    {
        a -= _origin; b -= _origin; c -= _origin;
        double d = CutPoint.Dot(a, CutPoint.Cross(b, c));
        double x = a.X + b.X + c.X, y = a.Y + b.Y + c.Y, z = a.Z + b.Z + c.Z;
        _volume += d; _x += d * x; _y += d * y; _z += d * z;
        _xx += d * (a.X * a.X + b.X * b.X + c.X * c.X + x * x);
        _yy += d * (a.Y * a.Y + b.Y * b.Y + c.Y * c.Y + y * y);
        _zz += d * (a.Z * a.Z + b.Z * b.Z + c.Z * c.Z + z * z);
        _xy += d * (a.X * a.Y + b.X * b.Y + c.X * c.Y + x * y);
        _xz += d * (a.X * a.Z + b.X * b.Z + c.X * c.Z + x * z);
        _yz += d * (a.Y * a.Z + b.Y * b.Z + c.Y * c.Z + y * z);
    }

    /// <summary>Only for integrals about the same origin.</summary>
    internal void Add(in SliceVolume other)
    {
        _volume += other._volume; _x += other._x; _y += other._y; _z += other._z;
        _xx += other._xx; _yy += other._yy; _zz += other._zz; _xy += other._xy; _xz += other._xz; _yz += other._yz;
    }

    internal readonly SliceMassProperties Properties()
    {
        double volume = _volume / 6;
        if (!(volume > 0)) return new(volume, _origin, default);
        var c = new CutPoint(_x, _y, _z) / (24 * volume);
        double xx = _xx / 120 - volume * c.X * c.X, yy = _yy / 120 - volume * c.Y * c.Y, zz = _zz / 120 - volume * c.Z * c.Z;
        double xy = _xy / 120 - volume * c.X * c.Y, xz = _xz / 120 - volume * c.X * c.Z, yz = _yz / 120 - volume * c.Y * c.Z;
        return new(volume, _origin + c, new(yy + zz, xx + zz, xx + yy, -xy, -xz, -yz));
    }
}

internal readonly record struct SliceInertia(double XX, double YY, double ZZ, double XY, double XZ, double YZ);
/// <summary>At density one; the inertia tensor is about the centroid.</summary>
internal readonly record struct SliceMassProperties(double Volume, CutPoint Centroid, SliceInertia Inertia);
