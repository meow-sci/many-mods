using System.Runtime.CompilerServices;
using Brutal.Numerics;

namespace OutOfOptions.Lifeline;

// The weightless sleeve has no gameplay mass. Integrate only relative motion,
// in a translating, nonrotating frame at the rail. Never subtract orbital floats.
internal sealed partial class Cable
{
    internal const int N = 24;
    private const float Damping = .02f, Smoothing = .07f, BendFactor = .40f;
    internal readonly Route Route = new();
    internal int ContactCount;
    internal readonly float3[] Nodes = new float3[N+1];
    private readonly float3[] previous = new float3[N+1];
    private bool seeded, straight;
    private float remainder;
    internal const float H = 1f / 90;

    // Harness-only measurement. Excludes pins and removed contact velocity.
    internal float RmsSpeed()
    {
        float sum = 0;
        for (int i = 1; i < N; i++) sum += (Nodes[i]-previous[i]).LengthSquared();
        return MathF.Sqrt(sum/(N-1))/H;
    }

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
            // A new obstacle on the chord doesn't mean a loose sleeve has
            // snapped taut. Preserve its momentum and resolve actual contacts.
            if (Route.Count > 2 && Route.Distance >= length-.025f)
            {
                Route.Lay(Nodes);
                Nodes.CopyTo(previous,0);
                seeded = true;
                straight = false;
                ContactCount = Route.Count-2;
                return 0;
            }
        }
        if (!seeded || (distance >= length && (scene == null || !Route.Blocked)))
        {
            // At full extension use the analytic solution. Seed spare line as a
            // loose turn of helix with exactly the requested polygonal length.
            var axis = distance < .0001f ? float3.UnitX : end / distance;
            var x = Perpendicular(axis);
            var y = float3.Cross(axis, x);
            float r = MathF.Sqrt(Math.Max(0, length*length-distance*distance)) / (2*N*MathF.Sin(MathF.PI/N));
            // On release from tension, break collinearity gently. Let the
            // bond solver open the loop as line pays out.
            if (straight) r = Math.Min(r,.015f);
            straight = distance >= length;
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
                var velocity = (p-previous[i])*(.98f-Damping*rigidity);
                // previous[i-1] was just saved and Nodes[i+1] is still old.
                // Using the updated left neighbour here injects travelling waves.
                Nodes[i] = p + velocity + (previous[i-1]+Nodes[i+1]-2*p)*(Smoothing*rigidity);
                previous[i] = p;
            }
            for (int pass = 0; pass < 8; ++pass)
            {
                if ((pass == 0 || pass == 4) && rigidity > 0)
                {
                    for (int k = 1; k < N; ++k)
                    {
                        int j = pass == 0 ? k : N-k;
                        var bend = (Nodes[j-1]+Nodes[j+1]-2*Nodes[j])*(rigidity*BendFactor);
                        Nodes[j] += bend;
                        if (j != 1) Nodes[j-1] -= bend*.5f;
                        if (j != N-1) Nodes[j+1] -= bend*.5f;
                    }
                }
                // Adjacent bonds share the updated inner point.
                if ((pass & 1) == 0)
                {
                    var point = Nodes[1]-Correction(Nodes[1]-Nodes[0],segment,false);
                    for (int i = 1; i < N-1; ++i)
                    {
                        var next = Nodes[i+1];
                        var move = Correction(next-point,segment,true);
                        Nodes[i] = point+move;
                        point = next-move;
                    }
                    Nodes[N-1] = point+Correction(Nodes[N]-point,segment,false);
                }
                else
                {
                    var point = Nodes[N-1]+Correction(Nodes[N]-Nodes[N-1],segment,false);
                    for (int i = N-1; i > 1; --i)
                    {
                        var next = Nodes[i-1];
                        var move = Correction(point-next,segment,true);
                        Nodes[i] = point-move;
                        point = next+move;
                    }
                    Nodes[1] = point-Correction(point-Nodes[0],segment,false);
                }
                if (scene != null && (pass == 3 || pass == 7))
                    ContactCount += scene.Project(Nodes,previous);
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float3 Correction(float3 d, float segment, bool shared)
    {
        float l = d.Length();
        return l < 1e-6f ? default : d*((l-segment)/l*(shared ? .5f : 1));
    }
}
