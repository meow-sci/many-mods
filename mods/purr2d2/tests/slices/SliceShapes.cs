using Brutal.Numerics;
using Purr2D2.Cutting;

/// <summary>Small meshes with known volumes, and ways to damage them.</summary>
internal sealed class SliceShape
{
    internal readonly List<float3> Positions = [], Normals = []; internal readonly List<float2> Uvs = []; internal readonly List<int> Indices = [];

    internal SlicePrimitive Primitive(int material = 0) => new(Positions.ToArray(), Normals.ToArray(), Uvs.ToArray(), Indices.ToArray(), material);
    internal SliceSource Source(int material = 0) => new([Primitive(material)], double4x4.Identity);
    internal SliceShape Copy() { var s = new SliceShape(); s.Add(this); return s; }
    internal int Faces => Indices.Count / 3;

    internal SliceShape Add(SliceShape other, bool reversed = false, float3 offset = default)
    {
        int first = Positions.Count;
        Positions.AddRange(other.Positions.Select(p => p + offset)); Normals.AddRange(reversed ? other.Normals.Select(n => -n) : other.Normals); Uvs.AddRange(other.Uvs);
        for (int i = 0; i < other.Indices.Count; i += 3)
        { Indices.Add(other.Indices[i] + first); Indices.Add(other.Indices[i + (reversed ? 2 : 1)] + first); Indices.Add(other.Indices[i + (reversed ? 1 : 2)] + first); }
        return this;
    }

    internal SliceShape Map(Func<float3, float3> map) { for (int i = 0; i < Positions.Count; i++) Positions[i] = map(Positions[i]); return this; }

    /// <summary>A flat corner of a face: the texture repeats the position, so any cut can be checked against it.</summary>
    private int Vertex(float3 p, float3 n) { Positions.Add(p); Normals.Add(n); Uvs.Add(new(p.X * .25f + p.Z * .5f, p.Y * .5f - p.Z * .125f)); return Positions.Count - 1; }

    internal SliceShape Triangle(float3 a, float3 b, float3 c)
    {
        var n = float3.Cross(b - a, c - a); float length = n.Length(); n = length > 0 ? n / length : new(0, 0, 1);
        Indices.Add(Vertex(a, n)); Indices.Add(Vertex(b, n)); Indices.Add(Vertex(c, n)); return this;
    }

    /// <summary>A grid of cells on each side, so that planes can run along edges and through vertices.</summary>
    internal static SliceShape Box(float3 min, float3 max, int cells = 1)
    {
        var s = new SliceShape(); var size = max - min;
        for (int axis = 0; axis < 3; axis++)
            for (int side = 0; side < 2; side++)
            {
                var n = Axis(axis, side * 2 - 1); int first = s.Positions.Count;
                for (int i = 0; i <= cells; i++)
                    for (int j = 0; j <= cells; j++)
                        s.Vertex(min + size * (Axis(axis, side) + Axis((axis + 1) % 3, i / (float)cells) + Axis((axis + 2) % 3, j / (float)cells)), n);
                for (int i = 0; i < cells; i++)
                    for (int j = 0; j < cells; j++)
                    {
                        int a = first + i * (cells + 1) + j, b = a + cells + 1, c = b + 1, d = a + 1;
                        s.Indices.AddRange(side == 1 ? [a, b, c, a, c, d] : [a, c, b, a, d, c]);
                    }
            }
        return s;
        static float3 Axis(int axis, float value) => new(axis == 0 ? value : 0, axis == 1 ? value : 0, axis == 2 ? value : 0);
    }

    internal static SliceShape Cube(float size = 1) => Box(new(0, 0, 0), new(size, size, size));

    internal static SliceShape Sphere(float radius, int rings)
    {
        var s = new SliceShape(); int around = rings * 2;
        for (int i = 0; i <= rings; i++)
            for (int j = 0; j <= around; j++)
            {
                // The last column repeats the first exactly, as an exporter would write it.
                double v = Math.PI * i / rings, u = 2 * Math.PI * (j % around) / around, r = i == 0 || i == rings ? 0 : Math.Sin(v);
                var n = new float3((float)(r * Math.Cos(u)), (float)Math.Cos(v), (float)(r * Math.Sin(u))); s.Vertex(n * radius, n);
            }
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < around; j++)
            {
                int a = i * (around + 1) + j, b = a + around + 1;
                if (i > 0) s.Indices.AddRange([a, a + 1, b + 1]);
                if (i < rings - 1) s.Indices.AddRange([a, b + 1, b]);
            }
        return s;
    }

    /// <summary>A closed pipe along Y.</summary>
    internal static SliceShape Tube(float inner, float outer, float length, int sides)
    {
        var s = new SliceShape();
        for (int i = 0; i < sides; i++)
        {
            float3 a = At(i), b = At(i + 1), up = new(0, length, 0);
            Quad(a * outer, a * outer + up, b * outer + up, b * outer); Quad(b * inner, b * inner + up, a * inner + up, a * inner);
            Quad(a * inner + up, b * inner + up, b * outer + up, a * outer + up); Quad(a * outer, b * outer, b * inner, a * inner);
        }
        return s;
        float3 At(int i) { double t = 2 * Math.PI * (i % sides) / sides; return new((float)Math.Cos(t), 0, (float)Math.Sin(t)); }
        void Quad(float3 a, float3 b, float3 c, float3 d) { s.Triangle(a, b, c); s.Triangle(a, c, d); }
    }

    internal static SliceShape Soup(int triangles, Random random)
    {
        var s = new SliceShape();
        for (int i = 0; i < triangles; i++) s.Triangle(Point(), Point(), Point());
        return s;
        float3 Point() => new(random.NextSingle(), random.NextSingle(), random.NextSingle());
    }
}
