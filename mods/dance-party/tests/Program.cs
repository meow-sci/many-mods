using MeowSci.DanceParty;
using MeowSci.DancePartyLib;
using static MeowSci.DanceParty.WheelLayout;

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
Check(clock.Phase == .125f && clock.Loops == 3);

Check(Hit(0, 0, 6) == -1 && Hit(0, -120, 6) == 0 && Hit(0, -180, 6) == -1);
for (int count = 1; count <= 12; count++)
for (int i = 0; i < count; i++)
{
    var a = Angle(i, count);
    Check(Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a), count) == i);
    a += MathF.PI / count;
    Check(Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a), count) == -1);
}
Console.WriteLine("Passed loop, wedge, gap and dead-zone checks.");

var settings = new PartySettings();
var music = settings.Root.Buttons[1].Children();
Check(music.Count == 8 && settings.Root.Buttons[0].Kind == ActionKind.Dance);
var last = music.Buttons[7];
last.Kind = ActionKind.Audio;
last.File = "Track.ogg";
Check(settings.Label(last.File) == last.File);
settings.SetLabel(last.File, " Custom label ");
Check(settings.Label(last.File) == "Custom label");
var options = last.Audio;
Check(options.Volume == 100 && options.Speed == 100 && options.InitialDelay == 0 && options.Delay == 0 && !options.RepeatAfter(1));
options.Repeat = RepeatMode.Repeat;
options.Times = 0;
Check(!options.RepeatAfter(1));
options.Times = 10;
Check(options.RepeatAfter(10) && !options.RepeatAfter(11));
options.Repeat = RepeatMode.Loop;
Check(options.RepeatAfter(5000));
options.Volume = -1;
options.Speed = 212;
options.Delay = 9;
options.InitialDelay = 2.25f;
settings.Root.Buttons[0].WithAudio = true;
settings.Root.Buttons[0].File = last.File;
music.Resize(1);
var temp = Directory.CreateTempSubdirectory("dance-party-");
try
{
    string path = Path.Combine(temp.FullName, "settings.json");
    settings.Save(path);
    var loaded = PartySettings.Load(path);
    Check(loaded.Root.Buttons[0] is { Kind: ActionKind.Dance, WithAudio: true, File: "Track.ogg" });
    var folder = loaded.Root.Buttons[1].Children();
    Check(folder.Count == 1);
    folder.Resize(8);
    var retained = folder.Buttons[7];
    Check(retained.Kind == ActionKind.Audio && retained.Title(loaded) == "Custom label");
    Check(retained.Audio is { Speed: 200, Volume: 0, InitialDelay: 2.25f, Delay: 5, Repeat: RepeatMode.Loop });
    loaded.SetLabel(retained.File, "  ");
    Check(retained.Title(loaded) == "Track.ogg");

    var library = new MeowSci.KsaAbstractions.SharedFileLibrary("audio", "Test", [".ogg", ".wav"], temp.FullName);
    string source = Path.Combine(temp.FullName, "Track.ogg");
    File.WriteAllText(source, "test file");
    Check(library.Import(source, out _) == "Track.ogg");
    Check(library.Import(source, out _) == "Track (2).ogg");
    File.WriteAllText(library.FullPath("Drop.WAV"), "test drop");
    File.WriteAllText(library.FullPath("ignore.txt"), "not audio");
    Check(library.Scan().Length == 3 && library.Scan().Contains("Drop.WAV"));
}
finally { temp.Delete(recursive: true); }
Console.WriteLine("Passed nested assignment, resize, labels, repeat limits, settings and audio catalog checks.");
