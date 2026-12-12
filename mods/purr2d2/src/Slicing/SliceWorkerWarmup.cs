using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Rendering;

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
        const int rounds = 4;
        var input = Sample(); int fragments = 0;
        for (int round = 0; round < rounds; round++)
        {
            // A clicked cut (bent section first), a blade contact, and a recut of a generated piece.
            var assisted = SliceGeometryWork.Calculate(input with { Seed = (uint)round + 1 }, cancel, _ => { });
            var contact = SliceGeometryWork.Calculate(input with { Contact = new(new(.5, .1, 0), new(.1, 1, .05)) }, cancel, _ => { });
            fragments += assisted.Fragments.Length + contact.Fragments.Length;
            foreach (var fragment in contact.Fragments)
            {
                cancel.ThrowIfCancellationRequested();
                FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), fragment.Xml, fragment.Id, fragment.Uploads.Length);
            }
        }
        return $"cut a sample part {rounds * 2} times into {fragments} fragments";
    }

    /// <summary>A closed drum, a second closed drum inside it and an open single-sided panel: the three kinds of stock hull mesh.</summary>
    internal static SliceInput Sample()
    {
        var outer = Drum(.5, 1.2, 48, 0); var inner = Drum(.3, .8, 32, 1);
        var panel = new List<SliceFace>();
        for (int i = 0; i < 12; i++)
        {
            var normal = new CutPoint(0, 0, 1); double x = -.6 + i * .1;
            SliceVertex At(double px, double py) => new(new(px, py, .7), normal, px, py);
            panel.Add(new(At(x, -.5), At(x + .1, -.5), At(x + .1, .5), 0)); panel.Add(new(At(x, -.5), At(x + .1, .5), At(x, .5), 0));
        }
        return new([outer, inner, panel.ToArray()], [new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)],
            new Dictionary<int, SliceMaterialData> { [0] = new("Purr2D2WarmupHull", false), [1] = new("Purr2D2WarmupGlass", true) }, 100);
    }

    private static SliceFace[] Drum(double radius, double height, int sides, int material)
    {
        const int rings = 6; var faces = new List<SliceFace>();
        SliceVertex Side(int side, int ring)
        {
            double angle = side % sides * Math.Tau / sides; var normal = new CutPoint(Math.Cos(angle), 0, Math.Sin(angle));
            return new(new(normal.X * radius, height * ((double)ring / rings - .5), normal.Z * radius), normal, (double)side / sides, (double)ring / rings);
        }
        for (int side = 0; side < sides; side++)
        {
            for (int ring = 0; ring < rings; ring++)
            {
                var a = Side(side, ring); var b = Side(side, ring + 1); var c = Side(side + 1, ring + 1); var d = Side(side + 1, ring);
                faces.Add(new(a, b, c, material)); faces.Add(new(a, c, d, material));
            }
            Cap(0, -1, side + 1, side); Cap(rings, 1, side, side + 1);
        }
        return faces.ToArray();
        void Cap(int ring, double direction, int first, int second)
        {
            var normal = new CutPoint(0, direction, 0);
            var center = new SliceVertex(new(0, height * ((double)ring / rings - .5), 0), normal, .5, .5);
            faces.Add(new(center, Side(second, ring) with { Normal = normal }, Side(first, ring) with { Normal = normal }, material));
        }
    }
}
