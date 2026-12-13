using Brutal.Numerics;
using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Rendering;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Slicing;

/// <summary>
/// Cuts a small made-up part a few times in the background after startup, so the first real cut does not wait for the
/// mesh worker's code to be compiled. The geometry worker uses only the data it is given; nothing is written to disk,
/// registered, uploaded or kept. A cut never waits for this.
/// </summary>
internal static class SliceWorkerWarmup
{
    private static readonly BackgroundJitWarmup Attempt = new(Prepare,
        summary => { if (DebugTimings.Enabled) Console.WriteLine("[purr2d2] Slice worker warmup: " + summary); });
    internal static void Start() => Attempt.Start();
    internal static void Cancel() => Attempt.Dispose();

    private static string Prepare(CancellationToken cancel)
    {
        const int rounds = 8;
        var input = Sample(); int fragments = 0;
        for (int round = 0; round < rounds; round++)
        {
            var cut = SliceGeometryWork.Calculate(input, cancel, _ => { });
            fragments += cut.Fragments.Length;
            foreach (var fragment in cut.Fragments)
            {
                cancel.ThrowIfCancellationRequested();
                FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), fragment.Xml, fragment.Id, fragment.Uploads.Length);
            }
        }
        Swing(cancel);
        return $"cut a sample part {rounds} times into {fragments} fragments";
    }

    // The same for the first swing: a blade goes through a row of triangles and back.
    private static void Swing(CancellationToken cancel)
    {
        var wall = new double3[600];
        for (int i = 0; i < wall.Length; i++) wall[i] = new(i % 3 * .1 - .1, (i % 3 == 1 ? .3 : 0), i / 3 * .01 - 1);
        var tree = Detection.TriangleTree.For([wall]);
        var path = new Detection.SwingPath();
        var strips = new BladeSweep[26];
        for (int i = 0; i < 400; i++)
        {
            cancel.ThrowIfCancellationRequested();
            double x = Math.Abs(i % 40 - 20) * .1 - 1;
            var pose = new Detection.BladePose(i * .016, new(x, .1, -1), new(x + .3, .2, 1));
            if (path.Observe(pose, pose, true, 1) is not { } step) continue;
            int count = Detection.BladePose.Strips(step.From, step.To);
            for (int s = 0; s < count; s++)
            {
                var a = Detection.BladePose.Between(step.From, step.To, s / (double)count); var b = Detection.BladePose.Between(step.From, step.To, (s + 1.0) / count);
                strips[s] = new(new(a.Base.X, a.Base.Y, a.Base.Z), new(a.Tip.X, a.Tip.Y, a.Tip.Z), new(b.Base.X, b.Base.Y, b.Base.Z), new(b.Tip.X, b.Tip.Y, b.Tip.Z));
            }
            tree.FirstHit(strips.AsSpan(0, count)); path.Before(step, Detection.SwingWay.Before);
        }
    }

    /// <summary>A closed drum, a second closed drum inside it and an open single-sided panel: the three kinds of stock hull mesh.</summary>
    internal static SliceInput Sample()
    {
        var plane = CutPlane.Through(new(.05, .1, 0), new(1, .1, .05), new(0, .1, 1));
        return new([Drum(.5f, 1.2f, 48, 0), Drum(.3f, .8f, 32, 1), Panel()], plane,
            new Dictionary<int, SliceMaterialData> { [0] = new("Purr2D2WarmupHull", false), [1] = new("Purr2D2WarmupGlass", true) }, 100);
    }

    private static SliceSource Panel()
    {
        const int strips = 12;
        var positions = new List<float3>(); var normals = new List<float3>(); var uvs = new List<float2>(); var indices = new List<int>();
        for (int i = 0; i <= strips; i++)
            foreach (float y in (ReadOnlySpan<float>)[-.5f, .5f])
            { positions.Add(new(-.6f + i * .1f, y, .7f)); normals.Add(new(0, 0, 1)); uvs.Add(new(i, y)); }
        for (int i = 0; i < strips; i++) indices.AddRange([i * 2, i * 2 + 2, i * 2 + 3, i * 2, i * 2 + 3, i * 2 + 1]);
        return new([new(positions.ToArray(), normals.ToArray(), uvs.ToArray(), indices.ToArray(), 0)], double4x4.Identity);
    }

    private static SliceSource Drum(float radius, float height, int sides, int material)
    {
        const int rings = 6;
        var positions = new List<float3>(); var normals = new List<float3>(); var uvs = new List<float2>(); var indices = new List<int>();
        for (int ring = 0; ring <= rings; ring++)
            for (int side = 0; side <= sides; side++)
            {
                var (z, x) = MathF.SinCos(side % sides * MathF.Tau / sides);
                positions.Add(new(x * radius, height * ((float)ring / rings - .5f), z * radius));
                normals.Add(new(x, 0, z)); uvs.Add(new((float)side / sides, (float)ring / rings));
            }
        for (int ring = 0; ring < rings; ring++)
            for (int side = 0; side < sides; side++)
            {
                int a = ring * (sides + 1) + side, b = a + sides + 1;
                indices.AddRange([a, b, b + 1, a, b + 1, a + 1]);
            }
        foreach (int ring in (ReadOnlySpan<int>)[0, rings])
        {
            int center = positions.Count; float y = height * ((float)ring / rings - .5f);
            positions.Add(new(0, y, 0)); normals.Add(new(0, ring == 0 ? -1 : 1, 0)); uvs.Add(default);
            for (int side = 0; side < sides; side++)
            {
                int a = ring * (sides + 1) + side;
                indices.AddRange(ring == 0 ? [center, a, a + 1] : [center, a + 1, a]);
            }
        }
        return new([new(positions.ToArray(), normals.ToArray(), uvs.ToArray(), indices.ToArray(), material)], double4x4.Identity);
    }
}
