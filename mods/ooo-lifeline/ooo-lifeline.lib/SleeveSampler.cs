using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using Sample = KSA.SplineRenderer.TRSComponents;
using V = System.Numerics.Vector<float>;

namespace OutOfOptions.Lifeline;

// Unpinned cable and D spine only. Vectorize independent dense samples,
// never the prefix sum or transported frame. Keep division and addition
// order identical to the game. HostChecks compares all seven components.
internal static class SleeveSampler
{
    private const float Epsilon = 1.1920929e-7f;
    private const int Density = 16;
    private static ReadOnlySpan<float> Fractions =>
        [0, .0625f, .125f, .1875f, .25f, .3125f, .375f, .4375f,
         .5f, .5625f, .625f, .6875f, .75f, .8125f, .875f, .9375f];

    internal static void Build(ReadOnlySpan<float3> path, Span<Sample> output)
    {
        if (!Vector.IsHardwareAccelerated || Density % V.Count != 0 ||
            path.Length is < 3 or > Cable.N+1 || output.Length is < 2 or > 40)
        {
            SplineCurve.BuildSamples(path,output);
            return;
        }
        int last = (path.Length-1)*Density;
        Span<float> x = stackalloc float[last+1], y = stackalloc float[last+1], z = stackalloc float[last+1];
        Span<float> arc = stackalloc float[last+1];
        float3 a = path[0], b = a, c = path[1];
        float left = Knot(a,b), middle = Knot(b,c);
        for (int i = 0; i < path.Length-1; ++i)
        {
            var d = path[Math.Min(i+2,path.Length-1)];
            float right = Knot(c,d);
            V t1 = new(left), t2 = new(left+middle), t3 = new(left+middle+right);
            for (int j = 0; j < Density; j += V.Count)
            {
                int offset = i*Density+j;
                var t = t1 + new V(Fractions[j..])*(t2-t1);
                Evaluate(a.X,b.X,c.X,d.X,t1,t2,t3,t).CopyTo(x[offset..]);
                Evaluate(a.Y,b.Y,c.Y,d.Y,t1,t2,t3,t).CopyTo(y[offset..]);
                Evaluate(a.Z,b.Z,c.Z,d.Z,t1,t2,t3,t).CopyTo(z[offset..]);
            }
            a = b; b = c; c = d;
            left = middle; middle = right;
        }
        x[last] = b.X; y[last] = b.Y; z[last] = b.Z;
        for (int i = 0; i < last; i += V.Count)
        {
            var dx = new V(x[(i+1)..])-new V(x[i..]);
            var dy = new V(y[(i+1)..])-new V(y[i..]);
            var dz = new V(z[(i+1)..])-new V(z[i..]);
            Vector.SquareRoot(dx*dx+dy*dy+dz*dz).CopyTo(arc[(i+1)..]);
        }
        arc[0] = 0;
        for (int i = 1; i <= last; i++) arc[i] += arc[i-1];

        Span<float3> tangent = stackalloc float3[output.Length];
        float3 direction = float3.UnitZ;
        int cursor = 0, first = -1;
        for (int i = 0; i < output.Length; i++)
        {
            float target = arc[last]*i/(output.Length-1);
            if (arc[last] > Epsilon)
                while (cursor < last-1 && arc[cursor+1] < target) cursor++;
            var p = new float3(x[cursor],y[cursor],z[cursor]);
            var q = new float3(x[cursor+1],y[cursor+1],z[cursor+1]);
            float gap = arc[cursor+1]-arc[cursor];
            output[i] = new Sample { Position = arc[last] <= Epsilon ? p :
                float3.Lerp(p,q,gap > Epsilon ? (target-arc[cursor])/gap : 0) };
            var next = float3.NormalizeOrZero(q-p);
            if (arc[last] > Epsilon && !next.IsNearlyZero())
            {
                if (first < 0) first = i;
                direction = next;
            }
            tangent[i] = direction;
        }
        if (first > 0) tangent[..first].Fill(tangent[first]);
        Orient(output,tangent);
    }

    private static float Knot(float3 p, float3 q) => MathF.Sqrt(MathF.Max((q-p).Length(),1e-5f));

    // Barry-Goldman pyramid on a centripetal knot sequence (0,u,v,w).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static V Evaluate(float a, float b, float c, float d, V u, V v, V w, V t)
    {
        V back = v-t, ahead = t-u;
        V ab = (a*(u-t)+b*t)/u;
        V bc = (b*back+c*ahead)/(v-u);
        V cd = (c*(w-t)+d*(t-v))/(w-v);
        V abc = (ab*back+bc*t)/v;
        V bcd = (bc*(w-t)+cd*ahead)/(w-u);
        return (abc*back+bcd*ahead)/(v-u);
    }

    private static void Orient(Span<Sample> samples, ReadOnlySpan<float3> tangent)
    {
        var reference = tangent[0].GetAnyOrthogonalDirection();
        for (int i = 0; i < samples.Length; i++)
        {
            var z = tangent[i];
            if (i > 0)
            {
                // Double reflection rotation-minimizing frame. A collapsed
                // chord leaves the reference unchanged.
                var chord = samples[i].Position-samples[i-1].Position;
                float square = float3.Dot(chord,chord);
                if (square > Epsilon)
                {
                    float scale = 2/square;
                    reference -= chord*(scale*float3.Dot(chord,reference));
                    var before = tangent[i-1];
                    var turn = z-(before-chord*(scale*float3.Dot(chord,before)));
                    square = float3.Dot(turn,turn);
                    if (square > Epsilon) reference -= turn*((2/square)*float3.Dot(turn,reference));
                }
            }
            var x = float3.NormalizeOrZero(reference-z*float3.Dot(reference,z));
            if (x.IsNearlyZero()) x = z.GetAnyOrthogonalDirection();
            var y = float3.Cross(z,x);
            if (y.LengthSquared() == 0)
            {
                x = z.GetAnyOrthogonalDirection();
                y = float3.Cross(z,x);
            }
            samples[i].Rotation = Orientation(x,y.Normalized(),z);
        }
    }

    private static floatQuat Orientation(float3 x, float3 y, float3 z)
    {
        float trace = x.X+y.Y+z.Z;
        floatQuat q;
        if (trace > 0)
        {
            float s = 2*MathF.Sqrt(1+trace);
            q = new((y.Z-z.Y)/s,(z.X-x.Z)/s,(x.Y-y.X)/s,s*.25f);
        }
        else if (x.X > y.Y && x.X > z.Z)
        {
            float s = 2*MathF.Sqrt(1+x.X-y.Y-z.Z);
            q = new(s*.25f,(y.X+x.Y)/s,(z.X+x.Z)/s,(y.Z-z.Y)/s);
        }
        else if (y.Y > z.Z)
        {
            float s = 2*MathF.Sqrt(1+y.Y-x.X-z.Z);
            q = new((y.X+x.Y)/s,s*.25f,(z.Y+y.Z)/s,(z.X-x.Z)/s);
        }
        else
        {
            float s = 2*MathF.Sqrt(1+z.Z-x.X-y.Y);
            q = new((z.X+x.Z)/s,(z.Y+y.Z)/s,s*.25f,(x.Y-y.X)/s);
        }
        return q.NormalizedOrIdentity();
    }
}
