using System.Diagnostics;
using Brutal.Numerics;
using OutOfOptions.Lifeline;
using Sample = KSA.SplineRenderer.TRSComponents;

internal static partial class Checks
{
    private static void SamplerChecks()
    {
        var random = new Random(1693);
        float Noise() => random.NextSingle()*2-1;
        Span<float3> path = stackalloc float3[25];
        Span<Sample> reference = stackalloc Sample[40], actual = stackalloc Sample[40];
        static bool Same(float x,float y) => BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y);
        int checkedSamples = 0, collapsed = 0;
        for (int k = 0; k < 3000; ++k)
        {
            int points = k%3 == 0 ? 9 : 25;
            int count = points == 9 ? 22 : k%2 == 0 ? 40 : 20;
            float size = (k%5) switch { 0 => 0, 1 => .00001f, 2 => .01f, 3 => .4f, _ => 2 };
            path[0] = new float3(Noise(),Noise(),Noise())*(k%7 == 0 ? 0 : 150);
            for (int i = 1; i < points; ++i)
                path[i] = i%5 == 0 ? path[i-1] : path[i-1]+new float3(Noise(),Noise(),Noise())*size;
            try { KSA.SplineCurve.BuildSamples(path[..points],reference[..count]); }
            catch (DivideByZeroException)
            {
                if (!System.Numerics.Vector.IsHardwareAccelerated || 16 % System.Numerics.Vector<float>.Count != 0)
                {
                    collapsed += count;
                    continue;
                }
                SleeveSampler.Build(path[..points],actual[..count]);
                for (int i = 0; i < count; ++i)
                    if (!float.IsFinite(actual[i].Rotation.X+actual[i].Rotation.Y+actual[i].Rotation.Z+actual[i].Rotation.W)) throw new Exception("invalid orientation");
                collapsed += count;
                continue;
            }
            SleeveSampler.Build(path[..points],actual[..count]);
            for (int i = 0; i < count; ++i)
            {
                var p = reference[i].Position; var q = actual[i].Position;
                var a = reference[i].Rotation; var b = actual[i].Rotation;
                if (!(Same(p.X,q.X) && Same(p.Y,q.Y) && Same(p.Z,q.Z) &&
                    Same(a.X,b.X) && Same(a.Y,b.Y) && Same(a.Z,b.Z) && Same(a.W,b.W)))
                    throw new Exception($"sweep {k}, ring {i}: expected {p}, {a}, got {q}, {b}");
                checkedSamples++;
            }
        }
        Check(checkedSamples + collapsed == 82000 && checkedSamples > 70000,$"{checkedSamples} rings match native positions and rotations bit for bit, {collapsed} on degenerate curves");
        var cable = new Cable();
        cable.Step(new float3(5,1,1),7,1f/30);
        var rings = new Sample[40];
        void Batch(bool stock)
        {
            for (int i = 0; i < 4; ++i)
            {
                if (stock)
                {
                    KSA.SplineCurve.BuildSamples(cable.Nodes,rings);
                    KSA.SplineCurve.BuildSamples(cable.Nodes.AsSpan(0,9),rings.AsSpan(0,22));
                }
                else
                {
                    SleeveSampler.Build(cable.Nodes,rings);
                    SleeveSampler.Build(cable.Nodes.AsSpan(0,9),rings.AsSpan(0,22));
                }
            }
        }
        CompareCost("4 sleeves + 4 spines",Batch);
    }

    private static void CompareCost(string label, Action<bool> batch)
    {
        const int n = 2000;
        var old = new long[n];
        var current = new long[n];
        for (int i = 0; i < 200; i++) { batch(true); batch(false); }
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < n; ++i)
        {
            for (int j = 0; j < 2; ++j)
            {
                bool stock = (i+j)%2 == 0;
                var start = Stopwatch.GetTimestamp();
                batch(stock);
                (stock ? old : current)[i] = Stopwatch.GetTimestamp()-start;
            }
        }
        bytes = GC.GetAllocatedBytesForCurrentThread()-bytes;
        Array.Sort(old);
        Array.Sort(current);
        double us = 1e6/Stopwatch.Frequency;
        Check(bytes == 0,$"{label} median/p95 us {old[n/2]*us:F2}/{old[n*95/100]*us:F2} -> " +
            $"{current[n/2]*us:F2}/{current[n*95/100]*us:F2}, {bytes} B");
    }
}
