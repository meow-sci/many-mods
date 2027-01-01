using System.IO.Compression;
using System.Numerics;
using MeowSci.DancePartyLib;
using MeowSci.ModData;
using MeowSci.RadialMenu;
using static MeowSci.RadialMenu.RadialLayout;

static void Check(bool condition)
{
    if (!condition) throw new Exception("Dance Party check failed.");
}

var clock = new Playback(5);
clock.Advance(4.75f);
clock.Advance(.25f);
Check(clock.Phase == 0 && clock.Loops == 1);
clock.Advance(10.125f);
clock.Advance(float.NaN);
clock.Advance(-1);
Check(clock.Phase == .125f && clock.Loops == 3 && !clock.Finished);

var once = new Playback(5, loop: false);
once.Advance(4.75f);
Check(once.Phase == 4.75f && !once.Finished);
once.Advance(.25f);
Check(once.Finished && once.Phase == 5 && once.Loops == 0);
once.Advance(1);
Check(once.Finished && once.Phase == 5 && once.Loops == 0);
var overshoot = new Playback(5, loop: false);
overshoot.Advance(10.125f);
Check(overshoot.Finished && overshoot.Phase == 5 && overshoot.Loops == 0);

var four = new Playback(2.4f, loop: false, playCount: 4);
four.Advance(7.5f);
Check(!four.Finished && four.Loops == 3 && Math.Abs(four.Phase - .3f) < .00001f);
four.Advance(2.2f);
Check(four.Finished && four.Loops == 3 && four.Phase == 2.4f);
var exact = new Playback(2.4f, loop: false, playCount: 4);
exact.Advance(9.6f);
Check(exact.Finished && exact.Loops == 3 && exact.Phase == 2.4f);

Check(Hit(0, 0, 6) == Hub && Hit(0, 61, 6) == Outside && Hit(0, -120, 6) == 0 && Hit(0, -180, 6) == -1);
for (int count = 1; count <= 12; count++)
for (int i = 0; i < count; i++)
{
    var a = Angle(i, count);
    Check(Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a), count) == i);
    a += MathF.PI / count;
    Check(Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a), count) == -1);
}
Console.WriteLine("Passed loop, single play, wedge, gap and dead-zone checks.");

// Exercise the standalone library with items unrelated to Dance Party or the game.
var menu = new RadialMenu<string>("tools", new("Tools", ["Create", "Edit"]))
{
    Submenu = item => item switch
    {
        "Edit" => new("Edit", ["Shape"]),
        "Shape" => new("Shape", ["Box", "Sphere"]),
        _ => null
    }
};
var other = new RadialMenu<int>("other", new("Other", [42]));
var selected = new List<(int Slot, string Item)>();
RadialResult Activate(int slot, string item)
{
    selected.Add((slot, item));
    return item == "Box" ? RadialResult.KeepOpen : RadialResult.Close;
}
Check(menu.Select(1, Activate) == RadialResult.KeepOpen && menu.Title == "Edit" && menu.Count == 1);
Check(menu.Select(0, Activate) == RadialResult.KeepOpen && menu.Depth == 2 && selected.Count == 0);
Check(menu.Path.SequenceEqual(["Edit", "Shape"]) && other.Depth == 0 && other.Title == "Other");
Check(menu.Select(0, Activate) == RadialResult.KeepOpen && selected.Single() == (0, "Box"));
menu.Message = "Try again";
Check(menu.Select(Hub, Activate) == RadialResult.KeepOpen && menu.Message == null && menu.Depth == 1);
Check(menu.Select(0, Activate, rightClick: true) == RadialResult.KeepOpen && menu.Depth == 0);
Check(menu.Select(Hub, Activate) == RadialResult.RootHub && menu.Title == "Tools");
Check(menu.Select(Outside, Activate) == RadialResult.Close);
Check(menu.Select(1, Activate, rightClick: true) == RadialResult.Close && selected.Count == 1);
Check(menu.Select(0, Activate) == RadialResult.Close && selected.Last() == (0, "Create"));
Console.WriteLine("Passed generic menu navigation, selection, close and independent instance checks.");

foreach (float drag in new[] { 0f, .04f, .19f })
{
    var glide = new GlideSpeed(2.4f);
    float speed = 0;
    for (int i = 0; i < 120; i++)
        speed = Math.Max(0, glide.Update(speed, 1f / 60) - drag);
    Check(Math.Abs(speed * 2.4f - .592f) < .001f);
    for (int i = 0; i < 300; i++)
        Check(glide.Update(0, .02f) < .5f);
    Check(glide.Update(1, .5f) >= 0);
}
Console.WriteLine("Passed Moonwalk pace and blocked movement checks.");

var settings = new PartySettings();
Check(settings.Root.Buttons[0].WheelLabel(settings) == ("Windmill", "Floss"));
Check(settings.Root.Buttons[2].WheelLabel(settings) == ("You can’t", "C me"));
Check(settings.Root.Buttons[3].WheelLabel(settings) == ("Dab", ""));
var custom = settings.Root.Buttons[1];
custom.LabelLine1 = " My ";
custom.LabelLine2 = " Tracks ";
Check(custom.WheelLabel(settings) == ("My", "Tracks") && custom.Title(settings) == "Music");
custom.LabelLine1 = custom.LabelLine2 = "";
Check(custom.WheelLabel(settings) == ("Music", ""));
var defaults = new Dictionary<string, string>
{
    ["Windmill Floss"] = "Audio/windmill_floss.ogg",
    ["You can't C me"] = "Audio/u_cant_c_me.ogg",
    ["Dab"] = "",
    ["Griddy"] = "Audio/get_griddy.ogg",
    ["Neat"] = "Audio/neat.ogg",
    ["Moon Shot"] = "Audio/golf_ball_hit.ogg",
    ["Moonwalk"] = "",
    ["Running Man"] = "",
    ["Roger Rabbit"] = ""
};
Check(settings.Root.Count == defaults.Count + 1 && settings.Root.Buttons[1].Kind == ActionKind.Folder);
var visibleDances = settings.Root.Buttons.Take(settings.Root.Count)
    .Where(b => b.Kind == ActionKind.Dance).Select(b => b.Dance).ToArray();
Check(visibleDances.SequenceEqual(defaults.Keys));
var clips = typeof(Routine).Assembly.GetManifestResourceNames()
    .Where(name => name.EndsWith(".eva", StringComparison.Ordinal));
Check(visibleDances.Select(name => name + ".eva").Order(StringComparer.Ordinal)
    .SequenceEqual(clips.Order(StringComparer.Ordinal)));
Console.WriteLine($"All {visibleDances.Length} packaged dances appear once on the default wheel.");
Check(settings.Root.Buttons[8].WheelLabel(settings) == ("Running", "Man"));
Check(settings.Root.Buttons[9].WheelLabel(settings) == ("Roger", "Rabbit"));
Check(settings.Label("Audio/neat.ogg") == "neat.ogg");
settings.SetLabel("neat.ogg", "My own shutter");
Check(settings.Label("Audio/neat.ogg") == "neat.ogg" && settings.Label("neat.ogg") == "My own shutter");
if (args.Length == 2)
{
    // CI supplies the source archive and the distribution stage from this build.
    using var zip = ZipFile.OpenRead(args[0]);
    string stage = args[1];
    var files = defaults.Values.Where(f => f.Length > 0).ToArray();
    Check(zip.Entries.Count == files.Length);
    Check(Directory.GetFiles(Path.Combine(stage, "Audio")).Length == files.Length);
    foreach (string file in files)
    {
        using var entry = zip.GetEntry(Path.GetFileName(file))!.Open();
        using var data = new MemoryStream();
        entry.CopyTo(data);
        var staged = File.ReadAllBytes(Path.Combine(stage, file));
        Check(staged.AsSpan().StartsWith("OggS"u8) && staged.SequenceEqual(data.ToArray()));
    }
    Console.WriteLine("Passed source archive and staged audio checks.");
}
foreach (var button in settings.Root.Buttons.Where(b => b.Kind == ActionKind.Dance))
{
    Check(button.Loop == (button.Dance != Routine.Moonwalk));
    Check(button.PlayCount == (button.Dance == Routine.Moonwalk ? 4 : 1));
    Check(button.File == defaults[button.Dance] && button.WithAudio == (button.File != ""));
    if (button.WithAudio)
    {
        Check(button.Audio is { Repeat: RepeatMode.Loop, Volume: 100, Speed: 100, InitialDelay: 0 });
        if (button.Dance == Routine.Neat)
            Check(Math.Abs(button.Audio.Delay + 76347f / 48000 - 124f / 60) < .0001f);
        else Check(button.Audio.Delay == 0);
    }
    var routine = Routine.BuiltIns.Single(r => r.Name == button.Dance);
    using var stream = routine.Open();
    using var reader = new BinaryReader(stream);
    Check(reader.ReadBytes(4).AsSpan().SequenceEqual("EVA1"u8));
    int tracks = reader.ReadInt32(), frames = reader.ReadInt32();
    float duration = reader.ReadSingle();
    if (routine.Name == Routine.YouCantCMe)
        Check(routine.DropPack && frames == 434 && Math.Abs(duration - 7.224f) < .00001f);
    if (routine.Name == Routine.Dab)
        Check(routine.DropPack && frames == 61 && duration == 2);
    if (routine.Name == Routine.Griddy)
        Check(routine.DropPack && frames == 229 && duration == 3.8f);
    if (routine.Name == Routine.RunningMan)
        Check(routine.DropPack && frames == 153 && duration == 152f / 60);
    if (routine.Name == Routine.RogerRabbit)
        Check(routine.DropPack && frames == 133 && duration == 2.2f);
    if (routine.Name == Routine.Moonwalk)
        Check(!routine.DropPack && frames == 145 && duration == 2.4f);
    if (routine.Name == Routine.MoonShot)
    {
        Check(routine.DropPack && frames == 337 && duration == 5.6f);
        using var prop = typeof(Routine).Assembly.GetManifestResourceStream("Moon Shot.prop")!;
        using var golf = new BinaryReader(prop);
        Check(golf.ReadBytes(4).AsSpan().SequenceEqual("GLF1"u8));
        Check(golf.ReadInt32() == frames && golf.ReadSingle() == duration);
        int hit = golf.ReadInt32(), release = golf.ReadInt32();
        Check(hit == 220 && release == hit + 6);
        Check(Math.Abs(golf.ReadSingle() - 580) < .1 && Math.Abs(golf.ReadSingle() - 440) < .1 &&
              Math.Abs(golf.ReadSingle()) < .1);
        var keys = new List<float[]>();
        for (int frame = 1; frame <= frames; frame++)
        {
            var key = Enumerable.Range(0, 12).Select(_ => golf.ReadSingle()).ToArray();
            Check(key.All(float.IsFinite) && key[7] >= 0 && key[11] >= 0);
            keys.Add(key);
        }
        Check(prop.Position == prop.Length && keys[0].SequenceEqual(keys[^1]));
        Check(keys[22][7] > 0 && keys[22][11] == 0 && keys[69][9] > 65);
        Check(keys[123][9] < keys[134][9] && keys[134][9] < 6 && keys[123][9] == keys[145][9]);
        Check(keys[145][9] == keys[hit][9] && keys[release][8] - keys[hit][8] > 57);
    }
    if (routine.Name == Routine.Neat)
    {
        Check(routine.DropPack && frames == 125 && duration == 124 / 60f);
        using var prop = typeof(Routine).Assembly.GetManifestResourceStream("Neat.prop")!;
        using var camera = new BinaryReader(prop);
        Check(camera.ReadBytes(4).AsSpan().SequenceEqual("CAM1"u8));
        Check(camera.ReadInt32() == frames && camera.ReadSingle() == duration);
        prop.Seek(24, SeekOrigin.Current); // Flash offset and color
        var keys = new List<float[]>();
        for (int frame = 1; frame <= frames; frame++)
        {
            var key = Enumerable.Range(0, 12).Select(_ => camera.ReadSingle()).ToArray();
            Check(key.All(float.IsFinite) && key[7] >= 0 && key[11] >= 0);
            keys.Add(key);
        }
        Check(prop.Position == prop.Length && keys[0].SequenceEqual(keys[^1]));
        Check(keys[0][7] == 0 && keys[67][7] > 0);
        Check(keys.FindIndex(k => k[11] > 0) == 67 && keys.FindLastIndex(k => k[11] > 0) == 69);
        Check(keys[67][10] < keys[60][10] && keys[67][10] == keys.Min(k => k[10]));
    }
    Check(tracks > 0 && frames > 1 && duration > 0);
    bool checkedWave = false;
    for (int i = 0; i < tracks; i++)
    {
        var bone = reader.ReadBytes(reader.ReadByte());
        stream.Seek(reader.ReadByte(), SeekOrigin.Current); // Parent name
        const int sampleBytes = 10 * sizeof(float);
        var first = reader.ReadBytes(sampleBytes);
        if (routine.Name == Routine.YouCantCMe && bone.AsSpan().SequenceEqual("Wrist_R"u8))
        {
            // Compare local rotations to the relaxed opening pose. The old wave
            // rolled the wrist almost 180 degrees during each face pass.
            static Quaternion Rotation(byte[] sample) => new(BitConverter.ToSingle(sample, 12),
                BitConverter.ToSingle(sample, 16), BitConverter.ToSingle(sample, 20), BitConverter.ToSingle(sample, 24));
            var neutral = Rotation(first);
            for (int frame = 1; frame < frames - 1; frame++)
            {
                var pose = Rotation(reader.ReadBytes(sampleBytes));
                Check(Math.Abs(Quaternion.Dot(neutral, pose)) >= MathF.Cos(MathF.PI / 6)); // 60° limit
            }
            checkedWave = true;
        }
        else stream.Seek((frames - 2) * sampleBytes, SeekOrigin.Current);
        Check(first.Length == sampleBytes && first.SequenceEqual(reader.ReadBytes(sampleBytes)));
    }
    Check(routine.Name != Routine.YouCantCMe || checkedWave);
    Check(stream.Position == stream.Length);
    Console.WriteLine($"Passed {routine.Name} resource and loop seam checks ({duration:g} s).");
}
var reassigned = new Assignment();
reassigned.SelectDance(Routine.Moonwalk);
Check(!reassigned.Loop && reassigned.PlayCount == 4);
reassigned.PlayCount = 2;
reassigned.SelectDance(Routine.Dab);
Check(reassigned.Loop && reassigned.PlayCount == 1);
settings.Root.Buttons[7].PlayCount = 3;
settings.Root.Buttons[7].Loop = true;
var music = settings.Root.Buttons[1].Children();
Check(music.Count == 8 && settings.Root.Buttons[0].Kind == ActionKind.Dance);
var last = music.Buttons[7];
last.Kind = ActionKind.Audio;
last.File = "Track.ogg";
Check(settings.Label(last.File) == last.File);
settings.SetLabel(last.File, " Custom label ");
Check(settings.Label(last.File) == "Custom label");
last.LabelLine1 = "Track";
Check(last.WheelLabel(settings) == ("Track", ""));
last.LabelLine2 = "One";
Check(last.WheelLabel(settings) == ("Track", "One") && settings.Label(last.File) == "Custom label");
var options = last.Audio;
Check(options.Volume == 100 && options.Speed == 100 && options.InitialDelay == 0 && options.Delay == 0 && !options.RepeatAfter(1));
options.Repeat = RepeatMode.Repeat;
options.Times = 0;
Check(!options.RepeatAfter(1));
options.Times = 10;
Check(options.RepeatAfter(10) && !options.RepeatAfter(11));
options.Repeat = RepeatMode.Loop;
Check(options.RepeatAfter(5000));
var playing = options.Snapshot();
options.Delay = 2;
Check(playing.Repeat == RepeatMode.Loop && playing.Delay == 0 && playing.Speed == 100);
options.Volume = -1;
options.Speed = 212;
options.Delay = 9;
options.InitialDelay = 2.25f;
settings.Root.Buttons[0].Loop = false;
settings.Root.Buttons[0].WithAudio = true;
settings.Root.Buttons[0].Audio.Repeat = RepeatMode.Loop;
Check(settings.Root.Buttons[2].Loop);
settings.Root.Buttons[0].File = last.File;
music.Resize(1);
var temp = Directory.CreateTempSubdirectory("dance-party-");
try
{
    string path = Path.Combine(temp.FullName, "settings.json");
    File.WriteAllText(path, """{"Root":{"Count":1,"Buttons":[{"Kind":"Dance","Dance":"Windmill Floss"}]}}""");
    Check(PartySettings.Load(path).Root.Buttons[0] is { Loop: true, WithAudio: false, File: "" });
    settings.Root.Buttons[2].Kind = ActionKind.Audio;
    settings.Root.Buttons[2].File = "My pick.wav";
    settings.Save(path);
    var loaded = PartySettings.Load(path);
    Check(loaded.Root.Buttons[0] is { Kind: ActionKind.Dance, Loop: false,
        WithAudio: true, File: "Track.ogg", Audio.Repeat: RepeatMode.Loop });
    Check(loaded.Root.Buttons[7] is { Dance: Routine.Moonwalk, Loop: true, PlayCount: 3 });
    Check(loaded.Root.Buttons[0].WheelLabel(loaded) == ("Windmill", "Floss"));
    Check(loaded.Root.Buttons[2] is { Kind: ActionKind.Audio, File: "My pick.wav" });
    var folder = loaded.Root.Buttons[1].Children();
    Check(folder.Count == 1);
    folder.Resize(8);
    var retained = folder.Buttons[7];
    Check(retained.Kind == ActionKind.Audio && retained.Title(loaded) == "Custom label");
    Check(retained.Audio is { Speed: 200, Volume: 0, InitialDelay: 2.25f, Delay: 5, Repeat: RepeatMode.Loop });
    Check(retained.WheelLabel(loaded) == ("Track", "One"));
    retained.LabelLine1 = retained.LabelLine2 = " ";
    Check(retained.WheelLabel(loaded) == ("Custom label", ""));
    loaded.SetLabel(retained.File, "  ");
    Check(retained.Title(loaded) == "Track.ogg");

    string root = ModDataDirectory.GetPath(temp.FullName, "dance-party");
    Check(!Directory.Exists(root));
    var data = ModDataDirectory.Open(temp.FullName, "dance-party");
    Check(data.DirectoryPath == Path.Combine(temp.FullName, ".mods", "dance-party"));
    Check(!Directory.Exists(Path.Combine(temp.FullName, "dance-party")));
    var nested = data.CreateDirectory("presets").CreateDirectory("user");
    Check(Directory.Exists(nested.DirectoryPath));
    File.WriteAllText(nested.FilePath("test.json"), "{}");
    Check(nested.ScanFiles().SequenceEqual([nested.FilePath("test.json")]));
    Check(data.ScanFiles().Length == 0);
    foreach (string bad in new[] { "", ".", "..", "../test", @"..\test", "C:other", "/other", "bad." })
    {
        try { data.FilePath(bad); Check(false); }
        catch (ArgumentException) { }
        try { ModDataDirectory.Open(temp.FullName, bad); Check(false); }
        catch (ArgumentException) { }
    }

    settings.Save(data.FilePath("settings.json"));
    var reopened = ModDataDirectory.Open(temp.FullName, "dance-party");
    Check(PartySettings.Load(reopened.FilePath("settings.json")).Root.Buttons[0].WithAudio);
    var library = data.Library("audio", "Test", [".ogg", ".wav"]);
    Check(library.DirectoryPath == Path.Combine(data.DirectoryPath, "audio"));
    Check(library.Scan().Length == 0);
    string source = Path.Combine(temp.FullName, "Track.ogg");
    File.WriteAllText(source, "test file");
    Check(library.Import(source, out _) == "Track.ogg");
    Check(library.Import(source, out _) == "Track (2).ogg");
    File.WriteAllText(library.FullPath("Drop.WAV"), "test drop");
    File.WriteAllText(library.FullPath("ignore.txt"), "not audio");
    Check(library.Scan().Length == 3 && library.Scan().Contains("Drop.WAV"));
}
finally { temp.Delete(recursive: true); }
Console.WriteLine("Passed nested assignment, resize, labels, repeat limits, settings, instance directory and audio catalog checks.");
