using System.Numerics;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using MeowSci.OneSmallStepLib;
using MeowSci.SurfaceMarks;

var SaveFile = new MarkArchive(MarkOwner.Eva, Style.Mask);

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

// Real jumps can pass through Mmu. No marks from spawning, free flight, bounces or tumbling.
var jump = new Jump();
bool Ground(double time, bool upright = true) => jump.Touchdown(time,false,false,true,true,upright);
bool Fly(double time) => jump.Touchdown(time,false,true,false,false,false);
Check(!Ground(0) && !Fly(0) && !Ground(0));
Check(!Fly(1) && Ground(1) && !Ground(1) && !Fly(1) && !Ground(1));
Check(!Fly(2) && !Ground(2, false) && !Ground(2));
Check(!Fly(3) && !jump.Touchdown(3,false,false,false,true,false) && !Ground(3));
Check(!jump.Touchdown(4,true,false,true,true,true) && !Fly(4) && Ground(4));

jump = default;
Check(!jump.Touchdown(5,false,true,false,false,true,5) && Ground(5));
jump = default;
Check(!jump.Touchdown(5,false,true,false,false,true,6) && !Ground(5));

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
int full = hits[1] + hits[2] + hits[8] + hits[10], partial = hits[4]+hits[9];
Console.WriteLine($"100k draws: {full} full, {samples-full-partial} distressed, {partial} partial");
Check(Math.Abs(full - 70000) < 600 && Math.Abs(partial - 10000) < 400);
Check(hits.Skip(1).All(x => x > 0));
for (int i = 0; i < 1000; i++)
{
    Check(Impressions.Pick(random, 100, i%10+1) is 1 or 2 or 8 or 10);
    Check(Impressions.Pick(random, 0, i%10+1) is 3 or 4 or 5 or 6 or 7 or 9);
}

// A new crosswise sole occludes the old centre, while preserving both exposed ends.
var overlap = new Trail(Style.Mask);
overlap.Resize(3);
Print a = Mark(0) with { Centre = new(1737400, -.001, 0), Tile = 1 };
Print b = a with { Centre = new(1737400, .001, 0), Forward = Vector3.UnitZ, Tile = -2 };
overlap.Add(a);
overlap.Changes.Clear();
overlap.Add(b);
Check(overlap.Changes.Any && overlap.Changes.Words[0] == 3);
var otherFrame = new DirtySlots(3);
otherFrame.Merge(overlap.Changes);
overlap.Changes.Clear();
Check(otherFrame.Words[0] == 3 && !overlap.Changes.Any);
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

// A varied synthetic Luna walk for a reproducible sidecar size measurement.
// Unlike the straight-line stress test, all positions, normals and headings vary.
var route = new Trail(Style.Mask);
route.Resize(Trail.Default);
var routeRandom = new Random(163);
int lastTile = 0;
for (int i = 0; i < Trail.Default; i++)
{
    double t = i*.48;
    double east = t+.02*routeRandom.NextDouble();
    double north = 9*Math.Sin(t*.038)+.1*(i%2==0 ? 1 : -1);
    double height = 1737400+2*Math.Sin(t*.065)+.02*routeRandom.NextDouble();
    float slope = (float)(.13*Math.Cos(t*.065)+.04*routeRandom.NextDouble());
    var normal = Vector3.Normalize(new Vector3(1,-slope,(float)(.14*routeRandom.NextDouble()-.07)));
    var forward = new Vector3(0,1,(float)(.342*Math.Cos(t*.038)+.07*routeRandom.NextDouble()));
    forward = Vector3.Normalize(forward-normal*Vector3.Dot(forward,normal));
    lastTile = Impressions.Pick(routeRandom,70,lastTile);
    route.Add(new Print("Luna",new Point(.8*height-.6*east,.6*height+.8*east,north),
        Vector3.Transform(forward,Quaternion.CreateFromAxisAngle(Vector3.UnitZ,.6435011f)),
        Vector3.Transform(normal,Quaternion.CreateFromAxisAngle(Vector3.UnitZ,.6435011f)),
        (sbyte)(i%2==0 ? lastTile : -lastTile)));
}
using var routeSave = new MemoryStream();
SaveFile.Write(routeSave,route,Trail.Default);
routeSave.Position = 0;
using (var zip = new GZipStream(routeSave,CompressionMode.Decompress,true))
using (var raw = new MemoryStream())
{
    zip.CopyTo(raw);
    Check(raw.Length == 14 + 54*Trail.Default);
    Console.WriteLine($"Varied Luna route: {route.Count} prints, {raw.Length} raw bytes, {routeSave.Length} gzip bytes.");
}
routeSave.Position = 0;
Check(SaveFile.Read(routeSave,Trail.Default,new Dictionary<string,string> { ["Luna"]="Luna" }).Count == route.Count);

var trail = new Trail(Style.Mask);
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
Check(!(Mark(1) with { Tile = 0 }).Valid && !(Mark(1) with { Tile = -12 }).Valid);
Check(!(Mark(1) with { Normal = Vector3.UnitY }).Valid);
Check(!(Mark(1) with { Centre = new(double.NaN, 0, 0) }).Valid);

void Reject(byte[] data)
{
    try { SaveFile.Read(new MemoryStream(data), 3, bodies); }
    catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return; }
    throw new Exception("Bad save accepted");
}
// A sustained tumble consumes one pre-contact sample. Separate the local
// normal and sliding components, even when the terrain isn't horizontal.
var impact = new Impact();
Check(!impact.Consume(out _));
impact.Air(new Vector3(-2,0,0));
impact.Air(new Vector3(-1,0,0));
Check(impact.Consume(out var incoming) && incoming.X == -1 && !impact.Consume(out _));
var soft = Impact.Shape(a,incoming,-1,0,0,out float normalSpeed,out float lateral);
Check(soft.Tile == 12 && soft.Valid && normalSpeed == 1 && lateral == 0);
var hard = Impact.Shape(a,new Vector3(-6,0,0),-1,0,1,out _,out _);
Check(hard.Tile == 13 && hard.Force > soft.Force && hard.Size.X > soft.Size.X);
var face = Impact.Shape(a,new Vector3(-3,0,0),0,1,0,out _,out _);
Check(face.Tile == 14 && face.Size.Y < hard.Size.Y && face.Centre.Y > a.Centre.Y);
var skid = Impact.Shape(a,new Vector3(-3,0,8),0,1,1,out normalSpeed,out lateral);
Check(skid.Tile == 17 && skid.Valid && normalSpeed == 3 && lateral == 8);
Check(skid.Forward == Vector3.UnitZ && skid.Centre.Z > a.Centre.Z && skid.Size.Y > face.Size.Y && skid.AtlasTile == 17);
var shorter = Impact.Shape(a,new Vector3(-3,-2,0),0,-1,0,out _,out _);
Check(shorter.Tile == 16 && shorter.Forward == -Vector3.UnitY && shorter.Size.Y < skid.Size.Y);
var incline = a with { Normal = Vector3.Normalize(new Vector3(1,0,1)) };
var oblique = Impact.Shape(incline, -incline.Normal*5+Vector3.UnitY,0,-1,1,out normalSpeed,out lateral);
Check(oblique.Valid && oblique.Tile == 13 && MathF.Abs(normalSpeed-5) < .001f && MathF.Abs(lateral-1) < .001f);
var mirrored = Impact.Shape(a,new Vector3(-4,0,0),0,1,3,out _,out _);
Check(mirrored.Tile == 15 && mirrored.AtlasTile == -15 && mirrored.Valid);
var side = Impact.Shape(a,new Vector3(-4,0,0),0,0,2,out _,out _);
Check(side.Tile == 12 && side.AtlasTile == -12 && side.Valid);
// Crossing the same paw on opposite sides of mirrored impacts should wear
// the corresponding boot identically. The inverse order must agree too.
var plain = mirrored with { Slip = 0 };
var opposite = a with { Tile = -1 };
var pawOffset = new Vector3(0,.12f,.20f);
var oppositeOffset = pawOffset with { Z = -pawOffset.Z };
Wear first = default, second = default;
first.Press(a,plain,pawOffset,Style.Mask);
second.Press(opposite,mirrored,oppositeOffset,Style.Mask);
Check(first.Equals(second) && !first.Equals(default(Wear)));
first = second = default;
first.Press(plain,a,-pawOffset,Style.Mask);
second.Press(mirrored,opposite,-oppositeOffset,Style.Mask);
Check(first.Equals(second) && !first.Equals(default(Wear)));
var disturbance = new Trail(Style.Mask);
disturbance.Resize(1);
disturbance.Add(hard);
Check(disturbance.Count == 1);
disturbance.Resize(4);
disturbance.Add(a);
disturbance.Add(mirrored);
disturbance.Add(skid);
Check(disturbance.WearAt(1).B != 0);
using var mixed = new MemoryStream();
SaveFile.Write(mixed,disturbance,4);
mixed.Position = 0;
var replayed = SaveFile.Read(mixed,4,bodies);
for (int i = 0; i < 4; i++)
    Check(replayed[i] == disturbance[i] && replayed.WearAt(i).Equals(disturbance.WearAt(i)));
Check(!(skid with {Force=0}).Valid && !(skid with {Tile=66}).Valid);
// Exhaust the uniform roll for each contact type. Mirroring is independent
// of wear, and the slide byte must retain its whole range even above 127.
var variants = new Trail(Style.Mask);
variants.Resize(36);
int[] frequencies = new int[30];
for (int roll = 0; roll < 12; roll++)
{
    var bodyMark = Impact.Shape(a,new Vector3(-6,0,0),-1,0,roll,out _,out _);
    var faceMark = Impact.Shape(a,new Vector3(-3,0,0),0,1,roll,out _,out _);
    var slideMark = Impact.Shape(a,new Vector3(-3,0,8),0,1,roll,out _,out _);
    Check(bodyMark.Size == hard.Size && bodyMark.Layout is 12 or 13);
    Check(faceMark.Size == face.Size && faceMark.Layout is 14 or 15);
    Check(slideMark.Size == skid.Size && slideMark.Layout is 16 or 17);
    Check(slideMark.Slip == skid.Slip && slideMark.AtlasTile > 0);
    Check((faceMark.AtlasTile < 0) == ((roll & 2) != 0));
    foreach (var mark in new[] {bodyMark,faceMark,slideMark})
    {
        Check(mark.Valid);
        frequencies[mark.Tile]++;
        variants.Add(mark);
    }
}
for (int id = 12; id <= 29; id++)
{
    Check(frequencies[id] == 2);
    var mask = SoleMasks.Rows.Slice((id-1)*12,12);
    for (int other = id-6; other >= 12; other -= 6)
        Check(!mask.SequenceEqual(SoleMasks.Rows.Slice((other-1)*12,12)));
}
using var wornSave = new MemoryStream();
SaveFile.Write(wornSave,variants,36);
wornSave.Position = 0;
var wornReload = SaveFile.Read(wornSave,36,bodies);
Check(wornReload.Count == 36);
for (int i=0; i<36; i++)
    Check(wornReload[i] == variants[i] && wornReload.WearAt(i).Equals(variants.WearAt(i)));
static int FormatVersion(MemoryStream file)
{
    file.Position = 0;
    using var gzip = new GZipStream(file, CompressionMode.Decompress, leaveOpen:true);
    using var reader = new BinaryReader(gzip);
    reader.ReadUInt32();
    return reader.ReadUInt16();
}
Check(FormatVersion(stream)==2 && FormatVersion(mixed)==3 && FormatVersion(wornSave)==4);
Reject(mixed.ToArray()[..20]);
Reject(stream.ToArray()[..20]);
Reject(new byte[5 * 1024 * 1024]);
var foreign = new Trail(Style.Mask);
foreign.Resize(1);
foreign.Add(Mark(1) with { Tile=42, Force=200, Slip=135 });
try
{
    SaveFile.Write(Stream.Null,foreign,1);
    throw new Exception("Vehicle mark entered an EVA archive");
}
catch (InvalidDataException) { }
trail.Add(Mark(1) with { Tile = -42 });
using var invalid = new MemoryStream();
SaveFile.Write(invalid, trail, 12);
Reject(invalid.ToArray());
trail.Resize(0);
trail.Add(Mark(1));
Check(trail.Count == 0);
trail.Resize(int.MaxValue);
Check(trail.Limit == Trail.Max && Trail.Max == 8196);
for (int i = 0; i < Trail.Max; i++) trail.Add(Mark(i));
using var large = new MemoryStream();
SaveFile.Write(large, trail, Trail.Max);
large.Position = 0;
var all = SaveFile.Read(large, Trail.Max, bodies);
for (int i = 0; i < Trail.Max; i++) Check(all[i] == Mark(i));

// Groups must be valid through wraps, mixed bodies, overprints and pair eviction.
void VerifyGroups(Trail t)
{
    int seen = 0;
    while (seen < t.Count)
    {
        int slot = (t.First+seen)%t.Limit;
        ref readonly Chunk group = ref t.Group(slot);
        Check(group.Length is >= 1 and <= 64 && group.Length+slot <= t.Limit);
        for (int i = 0; i < group.Length; i++,seen++)
        {
            Check(t[seen] == t.Physical(slot+i) && t[seen].Body == t.Physical(slot).Body);
            Check(t[seen].Centre.RelativeTo(group.Anchor).Length() <= group.Radius+.0001);
            if (t[seen].Tile == Print.Landing) Check(seen>0 && t[seen-1].Tile == -Print.Landing);
            if (t[seen].Tile == -Print.Landing) Check(seen+1<t.Count && t[seen+1].Tile == Print.Landing);
        }
    }
    Check(seen == t.Count);
}
VerifyGroups(all);
var pairs = new Trail(Style.Mask);
var left = Mark(1) with { Tile = -Print.Landing };
var right = Mark(2) with { Tile = Print.Landing };
foreach (int size in new []{1,2,3,7,64,65,130})
{
    pairs.Resize(size);
    for (int i = 0; i < 400; i++)
    {
        if (i%7==0) { pairs.Add(left); pairs.Add(right); }
        else pairs.Add(Mark(i) with {Body = i%31==0 ? "Mars" : "Luna"});
        VerifyGroups(pairs);
    }
}
pairs.Clear();
pairs.Add(left);
pairs.Add(right);
pairs.Add(Mark(4));
Check(pairs.Retained(2)==1 && pairs.Retained(3)==3);
using var pairSave = new MemoryStream();
SaveFile.Write(pairSave, pairs, 3);
pairSave.Position = 0;
var pairReload = SaveFile.Read(pairSave, 3, bodies);
Check(pairReload[0] == left && pairReload[1] == right);
pairSave.Position = 0;
Check(SaveFile.Read(pairSave, 2, bodies).Count == 1);
pairs.Resize(2);
Check(pairs.Count == 1 && pairs[0] == Mark(4));
pairs.Clear();
pairs.Add(left);
using var broken = new MemoryStream();
SaveFile.Write(broken,pairs,2);
Reject(broken.ToArray());

// The version-one walking records have the same binary layout.
large.Position = 0;
using var legacy = new MemoryStream();
using (var raw = new MemoryStream())
{
    using (var zip = new GZipStream(large,CompressionMode.Decompress,true)) zip.CopyTo(raw);
    var data = raw.ToArray();
    data[4] = 1;
    using var writer = new GZipStream(legacy,CompressionLevel.Fastest,true);
    writer.Write(data);
}
legacy.Position = 0;
Check(SaveFile.Read(legacy,Trail.Max,bodies).Count == Trail.Max);

string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
try
{
    using (var file = File.Create(path))
    using (var zip = new GZipStream(file, CompressionLevel.Fastest))
        zip.Write("OSS1\x05\0future"u8);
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
        if ((i & 15) == 0)
        {
            impact.Air(new Vector3(-3,0,i%9));
            Check(impact.Consume(out var v));
            p = Impact.Shape(p, v, 0, 1, (i >> 4) % (4 * Print.WearPatterns), out _, out _);
        }
        if (p.Valid) trail.Add(p);
        _ = trail[0].Centre.RelativeTo(default);
    }
    if (pass != 0) Check(GC.GetAllocatedBytesForCurrentThread() == start);
}
Console.WriteLine($"Passed contact, tumble, mix, trail, allocation and sidecar checks. {all.Count} marks, {large.Length} compressed bytes.");
