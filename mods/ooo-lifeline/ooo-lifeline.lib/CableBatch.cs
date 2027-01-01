using System.Runtime.Intrinsics;
using Brutal.Numerics;
using V = System.Runtime.Intrinsics.Vector128<float>;

namespace OutOfOptions.Lifeline;

internal sealed partial class Cable
{
    // Only the sleeve is deferred. Prepare publishes the complete route for
    // BEPU immediately. No coupling between sleeves or reordering of bonds.
    internal sealed class Batch
    {
        private readonly record struct Work(Cable Cable, float3 End, float Length, Contacts Scene);
        private readonly Work[] jobs = new Work[4];
        private int count, steps;
        internal bool Pending => count != 0;

        internal void Add(Cable cable, float3 end, float length, float dt, Contacts scene, float rigidity)
        {
            int n = cable.Prepare(end,length,dt,scene);
            if (n == 0) return;
            if (n != steps && Pending) Flush(rigidity);
            steps = n;
            jobs[count++] = new(cable,end,length,scene);
            if (count == 4) Flush(rigidity);
        }

        internal void Reset()
        {
            Array.Clear(jobs,0,count);
            count = 0;
        }

        internal void Flush(float rigidity)
        {
            if (count == 4 && Vector128.IsHardwareAccelerated)
                Solve(jobs[0],jobs[1],jobs[2],jobs[3],steps,rigidity);
            else
                for (int i = 0; i < count; i++)
                {
                    ref var job = ref jobs[i];
                    job.Cable.Integrate(job.End,job.Length,steps,job.Scene,rigidity);
                }
            Reset();
        }

        // Each lane is one complete cable. Leave the collision passes scalar
        // so that a hit still moves the next segment before its hull test.
        private struct Pack(V x, V y, V z)
        {
            internal V X = x, Y = y, Z = z;
            internal static Pack Load(float3 a,float3 b,float3 c,float3 d) =>
                new(Vector128.Create(a.X,b.X,c.X,d.X),Vector128.Create(a.Y,b.Y,c.Y,d.Y),Vector128.Create(a.Z,b.Z,c.Z,d.Z));
            internal readonly float3 Lane(int i) => new(X.GetElement(i),Y.GetElement(i),Z.GetElement(i));
            public static Pack operator +(Pack a, Pack b) => new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
            public static Pack operator -(Pack a, Pack b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
            public static Pack operator *(Pack a, V scale) => new(a.X*scale,a.Y*scale,a.Z*scale);
        }

        private static void Solve(in Work a, in Work b, in Work c, in Work d, int steps, float rigidity)
        {
            Span<Pack> p = stackalloc Pack[N+1];
            var w = a.Cable; var x = b.Cable; var y = c.Cable; var z = d.Cable;
            var from = Pack.Load(w.Nodes[N],x.Nodes[N],y.Nodes[N],z.Nodes[N]);
            var delta = Pack.Load(a.End,b.End,c.End,d.End)-from;
            var segment = Vector128.Create(a.Length,b.Length,c.Length,d.Length)/N;
            var damping = Vector128.Create(.98f-Damping*rigidity);
            var smoothing = Vector128.Create(Smoothing*rigidity);
            var stiffness = Vector128.Create(rigidity*BendFactor);
            var two = Vector128.Create(2f);
            var half = Vector128.Create(.5f);
            for (int s = 1; s <= steps; ++s)
            {
                for (int i = 0; i < N; ++i)
                    p[i] = Pack.Load(w.Nodes[i],x.Nodes[i],y.Nodes[i],z.Nodes[i]);
                p[N] = from + delta*Vector128.Create((float)s/steps);
                var left = p[0];
                for (int i = 1; i < N; ++i)
                {
                    var before = Pack.Load(w.previous[i],x.previous[i],y.previous[i],z.previous[i]);
                    var current = p[i];
                    p[i] = current+(current-before)*damping+(left+p[i+1]-current*two)*smoothing;
                    left = current;
                    w.previous[i] = w.Nodes[i]; x.previous[i] = x.Nodes[i];
                    y.previous[i] = y.Nodes[i]; z.previous[i] = z.Nodes[i];
                }
                for (int group = 0; group < 2; ++group)
                {
                    if (rigidity > 0)
                        for (int k = 1; k < N; ++k)
                        {
                            int i = group == 0 ? k : N-k;
                            var bend = (p[i-1]+p[i+1]-p[i]*two)*stiffness;
                            p[i] += bend;
                            if (i != 1) p[i-1] -= bend*half;
                            if (i != N-1) p[i+1] -= bend*half;
                        }
                    for (int pass = 0; pass < 4; ++pass)
                        for (int j = 0; j < N; ++j)
                        {
                            int i = (pass&1) == 0 ? j : N-1-j;
                            var diff = p[i+1]-p[i];
                            var length = Vector128.Sqrt(diff.X*diff.X+diff.Y*diff.Y+diff.Z*diff.Z);
                            var factor = (length-segment)/length;
                            if (i != 0 && i != N-1) factor *= half;
                            var skip = Vector128.LessThan(length,Vector128.Create(1e-6f));
                            var correction = diff*Vector128.AndNot(factor,skip);
                            if (i != 0) p[i] += correction;
                            if (i != N-1) p[i+1] -= correction;
                        }
                    for (int i = 1; i <= N; ++i)
                    {
                        w.Nodes[i] = p[i].Lane(0); x.Nodes[i] = p[i].Lane(1);
                        y.Nodes[i] = p[i].Lane(2); z.Nodes[i] = p[i].Lane(3);
                    }
                    int hits = Project(a)+Project(b)+Project(c)+Project(d);
                    if (group == 0 && hits != 0)
                        for (int i = 1; i < N; ++i)
                            p[i] = Pack.Load(w.Nodes[i],x.Nodes[i],y.Nodes[i],z.Nodes[i]);
                }
            }
        }

        private static int Project(in Work job)
        {
            var cable = job.Cable;
            int hits = job.Scene.Project(cable.Nodes,cable.previous);
            cable.ContactCount += hits;
            return hits;
        }
    }
}
