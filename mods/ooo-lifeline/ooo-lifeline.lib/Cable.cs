using Brutal.Numerics;

namespace OutOfOptions.Lifeline;

// The weightless sleeve has no gameplay mass. Integrate only relative motion,
// in a translating, nonrotating frame at the rail. Never subtract orbital floats.
internal sealed partial class Cable
{
    internal const int N = 24;
    private const float Damping = .04f, Smoothing = .05f, BendFactor = .23f;
    internal readonly Route Route = new();
    internal int ContactCount;
    private bool routed;
    internal readonly float3[] Nodes = new float3[N+1];
    private readonly float3[] previous = new float3[N+1];
    private bool seeded;
    private float remainder;
    private const float H = 1f / 90;

    internal static float3 Perpendicular(float3 axis) =>
        float3.NormalizeOrZero(float3.Cross(axis, Math.Abs(axis.Z) < .9f ? float3.UnitZ : float3.UnitY));

    internal void Step(float3 end, float length, float dt, Contacts? scene = null, float rigidity = .68f)
    {
        int steps = Prepare(end,length,dt,scene);
        if (steps != 0) Integrate(end,length,steps,scene,rigidity);
    }

    private int Prepare(float3 end, float length, float dt, Contacts? scene)
    {
        float distance = end.Length();
        ContactCount = 0;
        if (scene != null)
        {
            Route.Trace(scene,end);
            if (Route.Count > 2 && (Route.Distance >= length-.025f || !routed))
            {
                Route.Lay(Nodes);
                Nodes.CopyTo(previous,0);
                seeded = routed = true;
                ContactCount = Route.Count-2;
                return 0;
            }
            routed = Route.Count > 2;
        }
        if (!seeded || (distance >= length && !routed && !(Route.Blocked && seeded)))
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
            if (scene != null && (distance < length || Route.Blocked))
                ContactCount += scene.Project(Nodes,previous);
            return 0;
        }
        remainder += Math.Clamp(dt, 0, .1f);
        int steps = (int)(remainder/H);
        remainder -= steps*H;
        return steps;
    }

    private void Integrate(float3 end, float length, int steps, Contacts? scene, float rigidity)
    {
        var from = Nodes[N];
        float segment = length/N;
        for (int s = 1; s <= steps; s++)
        {
            Nodes[N] = from + (end-from)*((float)s/steps);
            for (int i = 1; i < N; i++)
            {
                var p = Nodes[i];
                var velocity = (p-previous[i])*(.993f-Damping*rigidity);
                // Damped curvature relaxation. The second-neighbour constraints below
                // resist sharp folds without changing the tensile spring.
                Nodes[i] = p + velocity + (Nodes[i-1]+Nodes[i+1]-2*p)*(.014f+Smoothing*rigidity);
                previous[i] = p;
            }
            for (int pass = 0; pass < 8; ++pass)
            {
                if ((pass == 0 || pass == 4) && rigidity > 0)
                {
                    for (int j = 1; j < N; ++j)
                    {
                        var bend = (Nodes[j-1]+Nodes[j+1]-2*Nodes[j])*(rigidity*BendFactor);
                        Nodes[j] += bend;
                        if (j != 1) Nodes[j-1] -= bend*.5f;
                        if (j != N-1) Nodes[j+1] -= bend*.5f;
                    }
                }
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
                if (scene != null && (pass == 3 || pass == 7))
                    ContactCount += scene.Project(Nodes,previous);
            }
        }
    }
}
