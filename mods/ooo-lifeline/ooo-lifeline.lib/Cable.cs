using Brutal.Numerics;

namespace OutOfOptions.Lifeline;

// The weightless sleeve has no gameplay mass. Integrate only relative motion,
// in a translating, nonrotating frame at the rail. Never subtract orbital floats.
internal sealed class Cable
{
    internal const int N = 16;
    internal readonly float3[] Nodes = new float3[N+1];
    private readonly float3[] previous = new float3[N+1];
    private bool seeded;
    private float remainder;
    private const float H = 1f / 90;

    internal static float3 Perpendicular(float3 axis) =>
        float3.NormalizeOrZero(float3.Cross(axis, Math.Abs(axis.Z) < .9f ? float3.UnitZ : float3.UnitY));

    internal void Step(float3 end, float length, float dt)
    {
        float distance = end.Length();
        if (!seeded || distance >= length)
        {
            // At full extension use the analytic solution. Seed spare line as a
            // loose turn of helix with exactly the requested polygonal length.
            var axis = distance < .0001f ? float3.UnitX : end / distance;
            var x = Perpendicular(axis);
            var y = float3.Cross(axis, x);
            float r = MathF.Sqrt(Math.Max(0, length*length-distance*distance)) / (2*N*MathF.Sin(MathF.PI/N));
            for (int i = 0; i <= N; ++i)
            {
                float t = (float)i/N;
                var p = end*t;
                if (r > 0 && i > 0 && i < N)
                    p += (x*(1-MathF.Cos(t*MathF.Tau)) + y*MathF.Sin(t*MathF.Tau))*r;
                previous[i] = Nodes[i] = p;
            }
            seeded = distance < length;
            remainder = 0;
            return;
        }
        remainder += Math.Clamp(dt, 0, .1f);
        int steps = (int)(remainder/H);
        remainder -= steps*H;
        var from = Nodes[N];
        float segment = length/N;
        for (int s = 1; s <= steps; s++)
        {
            Nodes[N] = from + (end-from)*((float)s/steps);
            for (int i = 1; i < N; i++)
            {
                var p = Nodes[i];
                var velocity = (p-previous[i])*.993f;
                // Very slight bending resistance prevents concertina folds.
                Nodes[i] = p + velocity + (Nodes[i-1]+Nodes[i+1]-2*p)*.014f;
                previous[i] = p;
            }
            for (int pass = 0; pass < 8; ++pass)
            for (int j = 0; j < N; j++)
            {
                int i = (pass & 1) == 0 ? j : N-1-j;
                var d = Nodes[i+1]-Nodes[i];
                float l = d.Length();
                if (l < 1e-6f) continue;
                var correction = d*((l-segment)/l * (i == 0 || i == N-1 ? 1 : .5f));
                if (i != 0) Nodes[i] += correction;
                if (i != N-1) Nodes[i+1] -= correction;
            }
        }
    }
}
