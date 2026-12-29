using System.Numerics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using MeowSci.OneSmallStepLib;

static void Check(bool value, [CallerArgumentExpression(nameof(value))] string? expression = null)
{
    if (!value) throw new Exception(expression);
}

static Print Mark(int i) => new("Luna", new Point(1737400.012345, i, 2), Vector3.UnitY, Vector3.UnitX,
    (sbyte)((i % 10 + 1) * (i % 2 == 0 ? 1 : -1)));

var foot = new Foot();
Check(!foot.Planted(.1f, -.14f, -.05f, .04f, false));
Check(foot.Planted(.1f, -.09f, -.04f, .06f, false));
Check(!foot.Planted(.04f, -.08f, -.03f, .06f, false));
Check(!foot.Planted(-.08f, -.09f, -.04f, .06f, false));
Check(!foot.Planted(.1f, -.105f, -.055f, .06f, false));
Check(foot.Planted(.1f, -.105f, -.055f, .06f, true));
Check(foot.Moved(new(1, 2, 3)) && !foot.Moved(new(1, 2, 3.05)) && foot.Moved(new(1, 2, 3.3)));

var random = new Random(6121);
var hits = new int[11];
int previous = 0;
const int samples = 100000;
for (int i = 0; i < samples; i++)
{
    int tile = Impressions.Pick(random, Impressions.DefaultFullPercent, previous);
    Check(tile != previous && tile is >= 1 and <= 10);
    hits[tile]++;
    previous = tile;
}
int full = hits[1] + hits[2] + hits[8] + hits[10], light = hits[3]+hits[6];
Console.WriteLine($"100k draws: {full} full/deep, {samples-full-light} partial, {light} light");
Check(Math.Abs(full - 70000) < 600 && Math.Abs(light - 10000) < 400);
Check(hits.Skip(1).All(x => x > 0));
for (int i = 0; i < 1000; i++)
{
    Check(Impressions.Pick(random, 100, i%10+1) is 1 or 2 or 8 or 10);
    Check(Impressions.Pick(random, 0, i%10+1) is 3 or 4 or 5 or 6 or 7 or 9);
}

// A new crosswise sole occludes the old centre, while preserving both exposed ends.
var overlap = new Trail();
overlap.Resize(3);
Print a = Mark(0) with { Centre = new(1737400, -.001, 0), Tile = 1 };
Print b = a with { Centre = new(1737400, .001, 0), Forward = Vector3.UnitZ, Tile = -2 };
overlap.Add(a);
overlap.Add(b);
var wear = overlap.WearAt(0);
Check(wear.A != uint.MaxValue && wear.B != 0 && wear.C != 0);
Check(overlap.WearAt(1).B == 0);
overlap.Add(b with { Body = "Mars" });
Check(overlap.WearAt(1).B == 0);
overlap.Resize(4);
Check(overlap.WearAt(0).Equals(wear));
overlap.Clear();
for (int i = 0; i < 30; i++) overlap.Add(Mark(i));
overlap.Add(a);
overlap.Add(b);
Check(overlap.WearAt(2).Equals(wear));
using var crossed = new MemoryStream();
SaveFile.Write(crossed, overlap, 2);
crossed.Position = 0;
var replay = SaveFile.Read(crossed, 2, new Dictionary<string,string> { ["Luna"] = "Luna" });
Check(replay.WearAt(0).Equals(wear));
Check(replay.WearAt(1).Equals(default(Wear)));

var trail = new Trail();
trail.Resize(Trail.Default);
for (int i = 0; i < 10000; i++) trail.Add(Mark(i));
Check(trail.Count == 2048 && trail[0] == Mark(7952));
trail.Resize(7);
Check(trail.Count == 7 && trail[0] == Mark(9993));
trail.Resize(12);
Check(trail.Count == 7 && trail[6] == Mark(9999));
var bodies = new Dictionary<string,string> { ["Luna"] = "Luna" };
using var stream = new MemoryStream();
SaveFile.Write(stream, trail, 5);
stream.Position = 0;
var loaded = SaveFile.Read(stream, 3, bodies);
Check(loaded.Count == 3 && loaded[0] == trail[4] && loaded[2] == trail[6]);
stream.Position = 0;
Check(SaveFile.Read(stream, 5, new Dictionary<string,string>()).Count == 0);
Check(!(Mark(1) with { Tile = 0 }).Valid && !(Mark(1) with { Tile = -11 }).Valid);
Check(!(Mark(1) with { Normal = Vector3.UnitY }).Valid);
Check(!(Mark(1) with { Centre = new(double.NaN, 0, 0) }).Valid);

void Reject(byte[] data)
{
    try { SaveFile.Read(new MemoryStream(data), 3, bodies); }
    catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return; }
    throw new Exception("Bad save accepted");
}
Reject(stream.ToArray()[..20]);
Reject(new byte[5 * 1024 * 1024]);
trail.Add(Mark(1) with { Tile = 42 });
using var invalid = new MemoryStream();
SaveFile.Write(invalid, trail, 12);
Reject(invalid.ToArray());
trail.Resize(0);
trail.Add(Mark(1));
Check(trail.Count == 0);
trail.Resize(int.MaxValue);
Check(trail.Limit == Trail.Max);
for (int i = 0; i < Trail.Max; i++) trail.Add(Mark(i));
using var large = new MemoryStream();
SaveFile.Write(large, trail, Trail.Max);
large.Position = 0;
var all = SaveFile.Read(large, Trail.Max, bodies);
for (int i = 0; i < Trail.Max; i++) Check(all[i] == Mark(i));

string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
try
{
    using (var file = File.Create(path))
    using (var zip = new GZipStream(file, CompressionLevel.Fastest))
        zip.Write("OSS1\x02\0future"u8);
    byte[] newer = File.ReadAllBytes(path);
    var preserved = SaveFile.PreserveNewer(path);
    SaveFile.Save(path,trail,0,preserved);
    Check(File.ReadAllBytes(path).SequenceEqual(newer));
    SaveFile.Save(path,trail,0,null);
    using var empty = File.OpenRead(path);
    Check(SaveFile.Read(empty, 10, bodies).Count == 0);
}
finally { File.Delete(path); }

for (int pass = 0; pass < 2; pass++)
{
    long start = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < samples; i++)
    {
        previous = Impressions.Pick(random, 70, previous);
        var p = Mark(i);
        if (p.Valid) trail.Add(p);
        _ = trail[0].Centre.RelativeTo(default);
    }
    if (pass != 0) Check(GC.GetAllocatedBytesForCurrentThread() == start);
}
Console.WriteLine($"Passed contact, mix, trail, allocation and sidecar checks. {all.Count} marks, {large.Length} compressed bytes.");
