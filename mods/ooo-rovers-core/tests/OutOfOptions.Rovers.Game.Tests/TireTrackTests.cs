using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

internal static class TireTrackTests
{
    public static (string, Action)[] All =>
    [
        ("Tire tracks retain the newest segments and fade the oldest", Ring),
        ("Tire tracks use metre-scale travel and continuous tread phase", Travel),
        ("Six creeping wheels extend stable strips without spending the history budget", Creep),
        ("A reversal, spin pit or eviction cannot rewrite a different strip", Tips),
        ("Tire tracks break at gaps, ledges, contact loss and non-finite input", Breaks),
        ("Wheel motion separates spin, braking, lateral scrub and resting jitter", Motion),
        ("Wheelspin makes one pit at a loaded site and resets after moving", Dig),
        ("Low gravity lifts faint tire marks without flattening load differences", Gravity),
        ("Tire tracks cull in double precision at planetary coordinates", Cull),
        ("Tire tracks wrap an 8192-entry ring without allocating", LargeRing),
        ("Tire-track render transforms preserve local precision at 160 m", RenderPrecision),
    ];

    private static void Ring()
    {
        var ring = new TrackRing<int>(32);
        for (int n = 1; n <= 40; n++) ring.Add(n);
        Check.Equal(32, ring.Count, "at cap");
        Check.Equal(9, ring.At(0), "oldest");
        Check.Equal(40, ring.At(31), "newest");
        Check.Near("oldest fade", ring.Opacity(0), .25, 0);
        Check.Near("newest opaque", ring.Opacity(31), 1, 0);
        ring.Limit = 4;
        Check.Equal(37, ring.At(0), "shrink from oldest");
        ring.Add(41);
        Check.Equal(38, ring.At(0), "new cap wraps");
        ring.Limit = 0;
        ring.Add(42);
        Check.Equal(0, ring.Count, "disabled");
        ring.Limit = 8;
        ring.Add(43);
        Check.Equal(43, ring.At(0), "re-enable starts empty");
        ring.Clear();
        Check.Equal(0, ring.Count, "clear");
    }

    private static readonly Vec3d North = new(0, 0, 1), Up = new(0, 1, 0);
    private static bool Sample(ref TrackChain chain, Vec3d point, out TrackStrip strip) =>
        chain.Sample(point, Up, .2f, .8f, new TrackMotion(.04f, 0, 0), 1.2, out strip);

    private static void Travel()
    {
        var chain = new TrackChain();
        Vec3d start = new(0, 6_000_000, 0);
        Check.True(!Sample(ref chain, start, out _), "first contact does not draw");
        Check.True(!Sample(ref chain, start + North * .01, out _), "ignore initial jitter");
        for (int i = 1; i < 5; i++) Check.True(Sample(ref chain, start + North * (.1 * i), out _), "early tread");
        Check.True(Sample(ref chain, start + North * .5, out var one), "first strip");
        Check.Near("actual length", one.Length, .5, 1e-6);
        Check.Near("actual width", one.Width, .2, 1e-6);
        Check.Equal(start + North * .25, one.Centre, "planetary point precision");
        Check.True(Sample(ref chain, start + North + new Vec3d(.1, 0, 0), out var two), "next strip turns");
        Check.Near("continuous period", two.Phase, (one.Length / one.Period) % 1, 1e-5);
        Check.True(two.Forward.X > 0, "turn");
        Check.Near("tangent", Vector3.Dot(two.Forward, two.Normal), 0, 1e-6);
        for (int i = 0; i < 10; i++) Check.True(!Sample(ref chain, start + North + new Vec3d(.1, 0, 0), out _), "no stationary marks");
    }

    private static void Creep()
    {
        var ring = new TrackRing<TrackStrip>(12);
        var wheels = new TrackChain[6];
        var tiles = new int[6];
        for (int step = 0; step <= 49; step++)
        {
            for (int i = 0; i < wheels.Length; i++)
            {
                ref var chain = ref wheels[i];
                var start = new Vec3d(i, 6_000_000, 3);
                bool changed = Sample(ref chain, start + North * (.01 * step), out var strip);
                Check.True(changed == (step >= 4), "visible from four centimetres");
                if (!changed) continue;
                Check.True(chain.Write(ring, strip, strip), "tip retained");
                if (step == 4) tiles[i] = strip.WearTile;
                Check.Equal(tiles[i], (int)strip.WearTile, "wear stays put");
                Check.Near("stationary start", ring.At(i).Centre.Z - strip.Length * .5, 3, 1e-6);
                Check.Near("leading edge", ring.At(i).Centre.Z + strip.Length * .5, 3 + .01 * step, 1e-6);
                Check.Near("phase fixed until complete", strip.Phase, 0, 0);
            }
        }
        Check.Equal(6, ring.Count, "one entry per wheel");
        Check.True(!Sample(ref wheels[0], new Vec3d(0, 6_000_000, 3.49), out _), "parked");
        Check.True(Sample(ref wheels[0], new Vec3d(0, 6_000_000, 3.55), out var next), "next strip");
        Check.True(wheels[0].Write(ring, next, next), "next retained");
        Check.Equal(7, ring.Count, "one more entry");
        Check.Near("phase at join", next.Phase, (.49f / next.Period) % 1, 1e-5);
    }

    private static void Tips()
    {
        var ring = new TrackRing<TrackStrip>(3);
        var chain = new TrackChain();
        bool At(double z, float dig = 0) =>
            chain.Sample(North * z, Up, .2f, .8f, new TrackMotion(0, 0, dig), 1.2, out var mark, North)
            && chain.Write(ring, mark, mark);
        At(0);
        Check.True(At(.2) && !At(.2) && !At(.199), "park retains last tip");
        Check.True(At(.2, .2f) && At(.3), "dig and resume");
        Check.Equal(2, ring.Count, "pit separate");
        Check.True(ring.At(1).Kind == TrackKind.Pit, "pit untouched");
        Check.True(At(.21), "reverse");
        Check.Near("outbound mark survives", ring.At(0).Length, .30, 1e-6);
        Check.True(ring.At(2).Forward.Z < 0, "fresh return mark");
        ring.Add(default);
        ring.Add(default);
        Check.True(At(.15), "wrapped tip retained");
        ring.Limit = 1;
        Check.True(!At(.1) && ring.At(0).Width == 0, "evicted ticket ignored");
        ring.Clear();
        ring.Add(default);
        Check.True(!At(.05) && ring.At(0).Width == 0, "cleared ticket ignored");
        chain.Break();
        Check.True(!At(.1) && At(.2) && ring.At(0).Width > 0, "fresh contact");
    }

    private static void Breaks()
    {
        var chain = new TrackChain();
        Sample(ref chain, default, out _);
        Check.True(!Sample(ref chain, North * 5, out _), "teleport");
        Check.True(Sample(ref chain, North * 5.5, out _), "resumed ground");
        chain.Break();
        Check.True(!Sample(ref chain, North * 6, out _), "after no contact");
        Check.True(!Sample(ref chain, North * 6.5 + Up, out _), "ledge");
        Check.True(!Sample(ref chain, North * 6.5 + Up, out _), "starts at ledge");
        Check.True(!Sample(ref chain, new Vec3d(double.NaN, 0, 0), out _), "bad point");
        Check.True(!Sample(ref chain, North * 7, out _), "bad sample broke chain");
        Check.True(!chain.Sample(North * 7.5, new Vec3d(1, 0, 0), .2f, 1, default, 1.2, out _), "wall contact normal");
    }

    private static void Motion()
    {
        var rest = TrackMotion.FromContact(1, .01f, 0, .01f, .1f);
        Check.Equal(default(TrackMotion), rest, "resting jitter");
        var spin = TrackMotion.FromContact(.75f, 4, 1, .3f, .1f);
        Check.Equal(spin, TrackMotion.FromContact(.75f, -4, -1, -.3f, .1f), "mirrored axle");
        Check.True(spin.Side > 0 && spin.DigMetres == 0, "moving slide");
        var brake = TrackMotion.FromContact(-1, 0, 3, 0, .1f);
        Check.True(brake.Slip == -1 && brake.DigMetres == 0, "locked tire");
        var chain = new TrackChain();
        bool At(double distance, TrackMotion motion, out TrackStrip mark) =>
            chain.Sample(North * distance, Up, .2f, .8f, motion, 1.2, out mark);
        At(0, default, out _);
        At(.20, spin, out _);
        Check.True(At(.25, default, out var strip), "localized high slip");
        Check.Near("spin weighted by path", strip.Slip, .60, 1e-5);
        Check.Near("side weighted by path", strip.Side, .24, 1e-5);
        Check.True(At(.50, brake, out strip), "lockup follows");
        Check.Near("brake retains sign", strip.Slip, -1, 0);
        Check.Near("no lateral carry", strip.Side, 0, 0);
        At(.6, spin, out _);
        chain.Break();
        At(.7, default, out _);
        Check.True(At(1.2, default, out strip) && strip.Slip == 0, "break clears accumulated spin");
    }

    private static void Dig()
    {
        var chain = new TrackChain();
        var spin = TrackMotion.FromContact(1, 1, 0, 0, .1f);
        bool At(double z, TrackMotion motion, out TrackStrip strip) =>
            chain.Sample(North * z, Up, .2f, .8f, motion, 1.2, out strip, North);
        At(0, default, out _);
        Check.True(!At(0, spin, out _), "brief spin");
        Check.True(At(0, spin, out var pit) && pit.Kind == TrackKind.Pit, "stationary spin");
        for (int i = 0; i < 200; i++)
            Check.True(!At(0, i % 5 == 0 ? default : spin, out _), "one pit even after throttle pulses");
        Check.True(At(.5, default, out var strip) && strip.Phase == 0, "digging does not advance phase");
        At(.5, spin, out _);
        Check.True(At(.5, spin, out pit) && pit.Kind == TrackKind.Pit, "new site");
    }

    private static void Cull()
    {
        Vec3d start = new(0, 6_000_000, 0);
        var strip = new TrackStrip(start, North, Up, .2f, 1, 0, .8f, 0);
        Check.True(strip.WithinRange(start - start, 160), "camera within strip");
        Check.True(strip.WithinRange(-North * 160, 160), "range edge");
        Check.True(!strip.WithinRange(-North * 161, 160), "outside range");
        Check.True(strip.Radius > .5, "includes the segment ends");
    }

    private static void Gravity()
    {
        static TrackStrip Mark(float strength) => new(default, North, Up, .20f, .50f, 0, strength, 0);
        float luna = TrackStrip.LowGravityLift(1.62), mars = TrackStrip.LowGravityLift(3.71);
        var light = Mark(.46f);
        Check.Near("Luna coverage", light.Coverage(luna), .787, .002);
        Check.True(light.Coverage(luna) > light.Coverage(mars) && light.Coverage(mars) > light.Coverage(0),
            "more compensation as gravity falls");
        Check.True(Mark(.8f).Coverage(luna) > light.Coverage(luna), "heavy wheel remains stronger");
        Check.Near("full load stays bounded", Mark(1).Coverage(luna), .88, 1e-6);
        Check.Near("small body cap", TrackStrip.LowGravityLift(.01), .66, 1e-6);
        foreach (double g in new[] { 9.81, double.NaN, double.PositiveInfinity, 0, -1 })
            Check.Near("no lift at high or invalid gravity", TrackStrip.LowGravityLift(g), 0, 0);
    }

    private static void LargeRing()
    {
        const int cap = 8192;
        var ring = new TrackRing<TrackStrip>(cap);
        var chain = new TrackChain();
        Vec3d start = new(0, 6_000_000, 0);
        Sample(ref chain, start, out _);
        // Each completed strip starts as an in-place growing tip. Warm both writes.
        for (int i = 1; i <= 2; i++)
            if (Sample(ref chain, start + North * (.3 * i), out var warm)) chain.Write(ring, warm, warm);
        long begin = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 3; i <= cap * 4; i++)
            if (Sample(ref chain, start + North * (.3 * i), out var strip)) chain.Write(ring, strip, strip);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - begin;
        Check.Equal(0L, bytes, "allocation-free warmed samples and ring");
        Check.Equal(cap, ring.Count, "large cap after two wraps");
        Check.Near("oldest retained", ring.At(0).Centre.Z, (cap + .5) * .6, 1e-6);
        Check.Near("newest retained", ring.At(cap - 1).Centre.Z, (cap * 2 - .5) * .6, 1e-6);
    }

    private static void RenderPrecision()
    {
        var random = new Random(42);
        double maxError = 0;
        for (int i = 0; i < 2_000; i++)
        {
            var q = Quaternion.Normalize(new Quaternion(random.NextSingle(), random.NextSingle(),
                random.NextSingle(), random.NextSingle()));
            var matrix = Matrix4x4.CreateFromQuaternion(q);
            Vec3d offset = new Vec3d(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5)
                .Normalized() * 160;
            Vec3d expected = offset.Rotate(q);
            Vector3 packed = Vector3.TransformNormal(offset.ToFloat(), matrix);
            double error = (expected - new Vec3d(packed.X, packed.Y, packed.Z)).Length();
            maxError = Math.Max(maxError, error);
        }
        Check.Below("worst local position error, metres", maxError, .0001);
    }
}
