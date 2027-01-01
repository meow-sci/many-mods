using System.Runtime.CompilerServices;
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
        private readonly record struct Work(Cable Cable, float3 End, float Length, Contacts Scene, int Steps);
        private readonly Work[] jobs = new Work[4];
        private int count;
        internal bool Pending => count != 0;

        internal void Add(Cable cable, float3 end, float length, float dt, Contacts scene, float rigidity)
        {
            int n = cable.Prepare(end,length,dt,scene);
            if (n == 0) return;
            jobs[count++] = new(cable,end,length,scene,n);
            if (count == 4) Flush(rigidity);
        }

        internal void Reset()
        {
            Array.Clear(jobs,0,count);
            count = 0;
        }

        internal void Flush(float rigidity)
        {
            // Lines clipped at different times can alternate 1 and 2 ticks.
            // Group equal counts without changing any individual time step.
            int first = 0;
            while (first < count)
            {
                ref readonly var a = ref jobs[first];
                int stop = first+1;
                for (int i = stop; i < count; ++i)
                {
                    if (jobs[i].Steps != a.Steps) continue;
                    if (i != stop) (jobs[i],jobs[stop]) = (jobs[stop],jobs[i]);
                    ++stop;
                }
                int lanes = stop-first;
                if (lanes >= 2 && Vector128.IsHardwareAccelerated)
                {
                    // Unused lanes duplicate lane zero. They store identical
                    // values, but only real sleeves may resolve contacts.
                    Solve(a,jobs[first+1],jobs[lanes >= 3 ? first+2 : first],
                        jobs[lanes == 4 ? first+3 : first],a.Steps,rigidity,lanes);
                }
                else for (int i = first; i < stop; i++)
                {
                    ref readonly var job = ref jobs[i];
                    job.Cable.Integrate(job.End,job.Length,job.Steps,job.Scene,rigidity);
                }
                first = stop;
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

        private static void Solve(in Work a, in Work b, in Work c, in Work d, int steps, float rigidity, int lanes)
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
                    // Carry the corrected point straight into the next bond.
                    // Only write a point back when both neighbours are solved.
                    for (int pair = 0; pair < 2; ++pair)
                    {
                        var point = p[1]-Correction(p[1]-p[0],segment,false);
                        for (int i = 1; i < N-1; ++i)
                        {
                            var next = p[i+1];
                            var correction = Correction(next-point,segment,true);
                            p[i] = point+correction;
                            point = next-correction;
                        }
                        // Last forward bond, then first backward bond at the same pin.
                        point += Correction(p[N]-point,segment,false);
                        point += Correction(p[N]-point,segment,false);
                        for (int i = N-1; i > 1; --i)
                        {
                            var next = p[i-1];
                            var correction = Correction(point-next,segment,true);
                            p[i] = point-correction;
                            point = next+correction;
                        }
                        p[1] = point-Correction(point-p[0],segment,false);
                    }
                    for (int i = 1; i <= N; ++i)
                    {
                        w.Nodes[i] = p[i].Lane(0); x.Nodes[i] = p[i].Lane(1);
                        y.Nodes[i] = p[i].Lane(2); z.Nodes[i] = p[i].Lane(3);
                    }
                    int hits = Project(a)+Project(b);
                    if (lanes >= 3) hits += Project(c);
                    if (lanes == 4) hits += Project(d);
                    if (group == 0 && hits != 0)
                        for (int i = 1; i < N; ++i)
                            p[i] = Pack.Load(w.Nodes[i],x.Nodes[i],y.Nodes[i],z.Nodes[i]);
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Pack Correction(Pack diff, V segment, bool shared)
        {
            var length = Vector128.Sqrt(diff.X*diff.X+diff.Y*diff.Y+diff.Z*diff.Z);
            var factor = (length-segment)/length;
            if (shared) factor *= Vector128.Create(.5f);
            var skip = Vector128.LessThan(length,Vector128.Create(1e-6f));
            return diff*Vector128.AndNot(factor,skip);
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
