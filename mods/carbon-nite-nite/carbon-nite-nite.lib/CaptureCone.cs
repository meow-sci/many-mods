using Brutal.Numerics;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Cryotube
{
    // Trace the exact intersection of the flared opening with the range sphere.
    // u and v span [-1, 1] along the height and width at each forward distance.
    private static double3 RangePoint(double u, double v)
    {
        var origin = new double3(u * HalfHeight, v * HalfWidth, 0);
        var ray = new double3(u * Flare, v * Flare, -1);
        var a = ray.LengthSquared();
        var b = origin.X * ray.X + origin.Y * ray.Y;
        var c = origin.LengthSquared() - Reach * Reach;
        return origin + ray * ((Math.Sqrt(b * b - a * c) - b) / a);
    }

    private readonly record struct Edge(double3 From, double3 To, bool CapGuide = false);
    private static readonly Edge[] Outline = BuildOutline();

    private static Edge[] BuildOutline()
    {
        List<Edge> edges = [];
        for (int side = -1; side <= 1; side += 2)
        {
            var corner = new double3(HalfHeight, side * HalfWidth, 0);
            edges.Add(new Edge(corner, new double3(-HalfHeight, corner.Y, 0)));
            edges.Add(new Edge(new double3(side * HalfHeight, HalfWidth, 0),
                new double3(side * HalfHeight, -HalfWidth, 0)));
            edges.Add(new Edge(corner, RangePoint(1, side)));
            edges.Add(new Edge(new double3(-HalfHeight, corner.Y, 0), RangePoint(-1, side)));
        }

        // The two softer guide arcs show the extra reach at the centre.
        const int segments = 32;
        for (int side = -1; side <= 1; ++side)
        {
            for (int i = 0; i < segments; ++i)
            {
                double start = 2d * i / segments - 1;
                double end = 2d * (i + 1) / segments - 1;
                edges.Add(new Edge(RangePoint(side, start), RangePoint(side, end), side == 0));
                edges.Add(new Edge(RangePoint(start, side), RangePoint(end, side), side == 0));
            }
        }
        return edges.ToArray();
    }

    private void DrawCone(double4x4 matrix)
    {
        using var zone = Performance.Measure(Performance.Cpu.Cone);
        if (zone.IsOpen) Performance.AddLines(Outline.Length);
        // The part transform includes scale. The eligibility test uses metres.
        var scale = Parent.ScaleTotal;
        var rim = new float4(.04f, .85f, 1, 1);
        var guide = new float4(.06f, .39f, .64f, .7f);
        foreach (ref readonly var edge in Outline.AsSpan())
            Program.GizmosRenderer.DrawLine((Glass + edge.From / scale).Transform(matrix),
                (Glass + edge.To / scale).Transform(matrix), edge.CapGuide ? guide : rim);
    }
}
