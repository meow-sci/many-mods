using System.IO.Compression;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

internal static class TireTrackSaveTests
{
    public static (string, Action)[] All =>
    [
        ("Tire-track sidecar preserves loaded geometry and order on two bodies", RoundTrip),
        ("Track wear uses all five variants on a straight path and survives reload", Wear),
        ("Tire-track sidecar rejects truncated and corrupt payloads", Invalid),
        ("Tire-track sidecar identifies an unsupported version", Version),
        ("Tire-track sidecar restores the newest known-body strips up to the limit", Restore),
        ("Tire-track sidecar handles empty and 8192-mark histories", Capacity),
    ];

    private static SavedTrack Mark(string id, double x) =>
        new(id, new TrackStrip(new Vec3d(x, 3_389_500.123456, .005), new Vec3d(0, 0, 1), new Vec3d(0, 1, 0),
            .23f, .587f, .412f, .8f, .21f));

    private static byte[] Write(params SavedTrack[] marks)
    {
        using var stream = new MemoryStream();
        TrackSaveCodec.Write(stream, marks);
        return stream.ToArray();
    }

    private static TrackReadResult Read(byte[] bytes) => TrackSaveCodec.Read(new MemoryStream(bytes, writable: false));

    private static void EqualMark(SavedTrack expected, SavedTrack actual)
    {
        Check.Equal(expected.BodyId, actual.BodyId, "body ID");
        TrackStrip a = expected.Strip, b = actual.Strip;
        Check.Equal(a.Centre, b.Centre, "centre, bit-exact doubles");
        Check.Equal(a.Forward, b.Forward, "forward");
        Check.Equal(a.Normal, b.Normal, "normal");
        Check.Equal(a.Right, b.Right, "reconstructed basis");
        Check.Equal(a.Width, b.Width, "width");
        Check.Equal(a.Length, b.Length, "length");
        Check.Equal(a.Phase, b.Phase, "phase");
        Check.Equal(a.Strength, b.Strength, "strength");
        Check.Equal(a.Slip, b.Slip, "slip");
        Check.Equal(a.Radius, b.Radius, "cached radius");
        Check.Equal(a.WearTile, b.WearTile, "stable wear tile");
        Check.Equal(a.Period, b.Period, "cached period");
        Check.Equal(a.Overlap, b.Overlap, "cached overlap");
        Check.Equal(a.HalfDepth, b.HalfDepth, "cached half depth");
    }

    private static void RoundTrip()
    {
        SavedTrack[] old = [Mark("Luna", 1.1234567890123), Mark("Mars", 2), Mark("Luna", 3)];
        var read = Read(Write(old));
        Check.Equal(TrackReadStatus.Valid, read.Status, "round trip");
        Check.Equal(old.Length, read.Marks.Length, "count");
        for (int i = 0; i < old.Length; i++) EqualMark(old[i], read.Marks[i]);
    }

    private static void Wear()
    {
        var trail = new SavedTrack[512];
        for (int i = 0; i < trail.Length; i++) trail[i] = Mark("Mars", 1_500_000 + i * .5);
        var loaded = Read(Write(trail));
        Check.Equal(TrackReadStatus.Valid, loaded.Status, "wear round trip");
        int[] counts = new int[5];
        for (int i = 0; i < trail.Length; i++)
        {
            int tile = loaded.Marks[i].Strip.WearTile;
            Check.Equal(trail[i].Strip.WearTile, tile, "same tile after load");
            counts[tile]++;
        }
        foreach (int n in counts) Check.True(n > 50 && n < 155, "all tiles in rotation");
    }

    private static byte[] Inflate(byte[] bytes)
    {
        using var raw = new MemoryStream();
        using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        zip.CopyTo(raw);
        return raw.ToArray();
    }

    private static byte[] Zip(byte[] raw)
    {
        using var stream = new MemoryStream();
        using (var zip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
            zip.Write(raw);
        return stream.ToArray();
    }

    private static void Invalid()
    {
        byte[] file = Write(Mark("Luna", 1), Mark("Luna", 2));
        foreach (int drop in new[] { 1, 4, 8, file.Length / 2 })
            Check.Equal(TrackReadStatus.Invalid, Read(file[..^drop]).Status, $"truncated by {drop}");
        byte[] broken = (byte[])file.Clone();
        broken[broken.Length / 2] ^= 0x40;
        Check.Equal(TrackReadStatus.Invalid, Read(broken).Status, "invalid gzip CRC or payload");
        byte[] raw = Inflate(file);
        BitConverter.GetBytes(TrackSaveCodec.MaxTracks + 1).CopyTo(raw, 8);
        Check.Equal(TrackReadStatus.Invalid, Read(Zip(raw)).Status, "count outside bounded format");
        raw = Inflate(file);
        // Twelve-byte header and six-byte Luna table entry, then two entries per byte plane.
        raw[18] = 0xff; raw[20] = 0xff;
        Check.Equal(TrackReadStatus.Invalid, Read(Zip(raw)).Status, "invalid body index");
        raw = Inflate(file);
        byte[] nan = BitConverter.GetBytes(double.NaN);
        for (int i = 0; i < nan.Length; i++) raw[18 + (2 + i) * 2] = nan[i];
        Check.Equal(TrackReadStatus.Invalid, Read(Zip(raw)).Status, "non-finite centre");
        raw = Inflate(file);
        raw[^1] ^= 0x01;
        Check.Equal(TrackReadStatus.Invalid, Read(Zip(raw)).Status, "invalid end marker");
        Check.Equal(TrackReadStatus.Invalid, Read(new byte[TrackSaveCodec.MaxCompressedBytes + 1]).Status, "oversized file");
    }

    private static void Version()
    {
        byte[] raw = Inflate(Write(Mark("Luna", 1)));
        ushort future = TrackSaveCodec.Version + 1;
        BitConverter.GetBytes(future).CopyTo(raw, 4);
        byte[] zipped = Zip(raw);
        Check.Equal<ushort?>(future, TrackSaveCodec.ProbeVersion(new MemoryStream(zipped)), "future version header");
        TrackReadResult read = Read(zipped);
        Check.Equal(TrackReadStatus.UnsupportedVersion, read.Status, "future version ignored");
        Check.Equal(0, read.Marks.Length, "no partial future data");
    }

    private static void Restore()
    {
        SavedTrack[] marks = [Mark("Luna", 0), Mark("gone", 1), Mark("Mars", 2), Mark("Luna", 3), Mark("gone", 4)];
        var bodies = new Dictionary<string, int> { ["Luna"] = 10, ["Mars"] = 20 };
        var restored = new List<(int, double)>();
        int count = TrackSaveCodec.Restore(marks, bodies, 2, (id, strip) => restored.Add((id, strip.Centre.X)));
        Check.Equal(2, count, "restore newest two known");
        Check.Equal((20, 2d), restored[0], "first retained");
        Check.Equal((10, 3d), restored[1], "last retained");
        restored.Clear();
        Check.Equal(0, TrackSaveCodec.Restore(marks, bodies, 0, (id, strip) => restored.Add((id, strip.Centre.X))), "disabled");
        Check.Equal(0, restored.Count, "no callbacks while disabled");
    }

    private static void Capacity()
    {
        var empty = Read(Write());
        Check.Equal(TrackReadStatus.Valid, empty.Status, "fresh empty sidecar");
        Check.Equal(0, empty.Marks.Length, "empty history");
        foreach (int count in new[] { 512, 2048, TrackSaveCodec.MaxTracks })
        {
            var marks = new SavedTrack[count];
            for (int i = 0; i < count; i++)
            {
                double a = i * .012;
                Vec3d forward = new(Math.Cos(a), 0, Math.Sin(a));
                Vec3d centre = new(6_371_000 + 12 * Math.Cos(a), 123.456 + i * .01, 19 * Math.Sin(a));
                marks[i] = new SavedTrack(i < count / 2 ? "Luna" : "Mars",
                    new TrackStrip(centre, forward, new Vec3d(0, 1, 0), .23f, .588f, i % 17 / 17f, .7f, .2f));
            }
            byte[] bytes = Write(marks);
            var read = Read(bytes);
            Check.Equal(TrackReadStatus.Valid, read.Status, "full valid file");
            Check.Equal(count, read.Marks.Length, "full count");
            for (int i = 0; i < count; i++) EqualMark(marks[i], read.Marks[i]);
            Console.WriteLine($"     {count} patterned strips: {bytes.Length} gzip bytes");
        }
    }
}
