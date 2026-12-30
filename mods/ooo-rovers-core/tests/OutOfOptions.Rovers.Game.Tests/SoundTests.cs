using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>What rovers sound like as numbers (docs/rovers/sounds.md): the note and loudness of motors, which contacts make a
/// sound and how often, and that the code, the sound XML and the files name the same sounds.</summary>
internal static class SoundTests
{
    public static readonly (string, Action)[] All =
    [
        ("Sound: a motor's note rises with speed, from its own ratings", Note_follows_speed),
        ("Sound: a resting motor is silent, load makes it louder, nothing jumps", Motor_gain),
        ("Sound: standing, driving off and free fall make no hit; a drop does, once", Drop_sounds_once),
        ("Sound: a chassis at rest on the ground is silent, a crash is heavy", Chassis_blows),
        ("Sound: a long contact at one level does not repeat like a machine gun", Gate_does_not_repeat),
        ("Sound: a push from the turn it gives lands on the right corner", Place_of_push),
        ("Sound: thin air muffles, distance ends every sound", Air_and_distance),
        ("Sound: listening to a step allocates nothing", No_allocation),
        ("Sound: a part's own loop plays the same note, its numbers are checked", Part_sounds),
        ("Sound: the strongest motor of a side and the hardest hit wheel name the sound", Part_names),
        ("Sound: code, XML and files name the same sounds", Assets_match),
    ];

    private static readonly MotorSpec Buggy = new("m", 160, 3000, 45, .8f, 400, .012f), Small = new("s", 10, 40, 12, .7f, 20, .35f);
    private const float Dt = 1 / 60f;

    private static void Note_follows_speed()
    {
        float last = -1;
        for (float spin = 0; spin <= 45; spin += .5f)
        {
            float hz = SoundMix.Hz(Buggy, spin);
            Check.Above("note", hz, last);
            Check.Near("backward note", SoundMix.Hz(Buggy, -spin), hz, 1e-3);
            last = hz;
        }
        Check.Near("Moon Buggy top note", last, 310, .01);
        Check.Near("Moon Buggy cruise", SoundMix.Hz(Buggy, 22.5f), 155, .01);
        Check.InRange("small motor's top note", SoundMix.Hz(Small, 12), 440, 450);
        Check.Near("loaded stall hum", SoundMix.LowPitch(0) * SoundMix.LowLoopHz, 36, .01);
        Check.Near("high loop at rated speed", SoundMix.HighPitch(last) * SoundMix.HighLoopHz, 310, .01);
        Check.Near("overdrive playback ceiling", SoundMix.HighPitch(1000) * SoundMix.HighLoopHz, 576, .01);
        Check.Near("low loop alone", SoundMix.Blend(100).Low, 1, 1e-5);
        Check.Near("equal shares at cruise", SoundMix.Blend(150).Low, SoundMix.Blend(150).High, 1e-5);
        Check.Near("high loop alone", SoundMix.Blend(200).High, 1, 1e-5);
        Check.Below("overdriven note", SoundMix.Hz(Buggy, 1000), 1.71 * SoundMix.TopHz);
        // Both loops give the same note where they share it, at any motor size.
        for (float hz = 100; hz <= 200; hz += 10)
        {
            Check.Near("low loop's note", SoundMix.LowPitch(hz) * SoundMix.LowLoopHz, hz, .01);
            Check.Near("high loop's note", SoundMix.HighPitch(hz) * SoundMix.HighLoopHz, hz, .01);
            var (low, high) = SoundMix.Blend(hz);
            Check.Near("power", low * low + high * high, 1, 1e-4);
        }
    }

    private static void Motor_gain()
    {
        Check.Equal(0f, SoundMix.Motor(0, 0), "gain at rest");
        Check.InRange("stalled under torque", SoundMix.Motor(0, 1), .1, .4);
        float before = 0;
        for (float hz = 0; hz <= 900; hz++)
        {
            float free = SoundMix.Motor(hz, 0), full = SoundMix.Motor(hz, 1);
            Check.True(full > free, $"load is louder at {hz} Hz");
            Check.InRange("gain", full, 0, 1.0001);
            Check.Below("change over 1 Hz", Math.Abs(free - before), .03);
            before = free;
        }
    }

    // A quarter of a craft on a spring wheel, dropped from a height: loads as a listener gets them.
    private static (int Sounds, float Hardest) Drop(float height, float gravity, float seconds, bool resting = false)
    {
        var listener = new ContactListener(1);
        var gate = new HitGate();
        const float share = 170;
        float stiffness = share * gravity / .06f, damping = 2 * .45f * MathF.Sqrt(stiffness * share);
        float y = resting ? -.06f : height, v = 0, hardest = 0;
        int sounds = 0;
        for (int i = 0; i < seconds / Dt; i++)
        {
            float load = 0;
            for (int k = 0; k < 8; k++)
            {
                load = y < 0 ? MathF.Max(0, -stiffness * y - damping * v) : 0;
                v += (load / share - gravity) * Dt / 8;
                y += v * Dt / 8;
            }
            float hit = listener.Wheel(0, load, share, Dt);
            listener.WheelsDone();
            float level = SoundMix.WheelLevel(hit, gravity);
            hardest = MathF.Max(hardest, level);
            if (gate.Next(level, default, Dt, out _, out _)) sounds++;
        }
        return (sounds, hardest);
    }

    private static void Drop_sounds_once()
    {
        foreach (float g in new[] { 9.81f, 3.71f, 1.62f })
        {
            Check.Equal(0, Drop(0, g, 5, resting: true).Sounds, $"sounds standing at {g} m/s2");
            Check.Equal(0, Drop(2000, g, 3).Sounds, $"sounds in free fall at {g} m/s2");
            var (low, soft) = Drop(.4f, g, 4);
            var (high, hard) = Drop(2, g, 6);
            Check.InRange($"sounds of a 0.4 m drop at {g}", low, 1, 3);
            Check.InRange($"sounds of a 2 m drop at {g}", high, 1, 4);
            Check.Above($"2 m drop against 0.4 m at {g}", hard, soft);
        }
    }

    private static void Chassis_blows()
    {
        foreach (float g in new[] { 9.81f, 1.62f })
        {
            var listener = new ContactListener(4);
            var gate = new HitGate();
            for (int i = 0; i < 300; i++)
                Check.True(!gate.Next(SoundMix.ChassisLevel(listener.Chassis(Vector3.UnitX * g * Dt, g, Dt)), default, Dt, out _, out _),
                    $"silent lying still at {g}");
        }
        float Hit(float speed)
        {
            // The game's contact stops a craft over three steps.
            var listener = new ContactListener(4);
            var gate = new HitGate();
            float loudest = 0;
            int sounds = 0;
            for (int i = 0; i < 60; i++)
                if (gate.Next(SoundMix.ChassisLevel(listener.Chassis(Vector3.UnitX * (i is >= 10 and < 13 ? speed / 3 : 0), 1.62f, Dt)), default, Dt, out float hit, out _))
                { sounds++; loudest = hit; }
            Check.Equal(1, sounds, $"sounds of a {speed} m/s hit");
            return loudest;
        }
        Check.Below("0.6 m/s knock", Hit(.6f), SoundMix.HeavyLevel);
        Check.Above("4 m/s crash", Hit(4), SoundMix.HeavyLevel);
        Check.InRange("drag lying still", ContactListener.Drag(default, Vector3.UnitX * .1f, 9.81f, Dt), 0, 1e-6);
        Check.InRange("drag at 3 m/s", ContactListener.Drag(Vector3.UnitZ * 3, Vector3.UnitX * 9.81f * Dt, 9.81f, Dt), 2.9, 3.1);
    }

    private static void Gate_does_not_repeat()
    {
        var gate = new HitGate();
        int sounds = 0;
        for (int i = 0; i < 300; i++) if (gate.Next(.5f, default, Dt, out _, out _)) sounds++;
        Check.Equal(1, sounds, "sounds of a steady level over 5 s");
        for (int i = 0; i < 60; i++) gate.Next(0, default, Dt, out _, out _);
        sounds = 0;
        for (int i = 0; i < 5; i++) if (gate.Next(i == 0 ? .5f : 0, default, Dt, out _, out _)) sounds++;
        Check.Equal(1, sounds, "sounds of the same blow a second later");
    }

    private static void Place_of_push()
    {
        // Up is X, left Y, forward Z. A push up at the front left turns the craft as r x J.
        Vector3 push = Vector3.UnitX, corner = new(0, 1, 1.5f);
        Vector3 place = ContactListener.PlaceOf(push, Vector3.Cross(corner, push), 2.5f);
        Check.Above("left", place.Y, .3);
        Check.Above("front", place.Z, .3);
        Check.Below("below", place.X, 0);
        Check.Below("within reach", place.Length(), 2.7);
        Check.Equal(default(Vector3), ContactListener.PlaceOf(default, default, 2), "no push");
    }

    private static void Air_and_distance()
    {
        Check.Near("Earth", SoundMix.Air(1, .25f), 1, 1e-6);
        Check.InRange("Mars", SoundMix.Air(.006, .25f), .15, .3);
        Check.InRange("Luna", SoundMix.Air(0, .25f), .05, .08);
        Check.Equal(0d, SoundMix.Air(0, 0), "Luna with nothing let through");
        Check.Equal(0f, SoundMix.Distance(100, 100), "gain at the range");
        Check.Above("gain at 5 m", SoundMix.Distance(5, SoundMix.MotorRange), .9);
    }

    private static void No_allocation()
    {
        var listener = new ContactListener(6);
        var tap = new SoundTap();
        var gate = new HitGate();
        void Run()
        {
            for (int s = 0; s < 1000; s++)
            {
                tap.Craft(100, 1.62f);
                for (int i = 0; i < 6; i++) tap.Wheel(listener.Wheel(i, 100 + s % 7 * 50, 100, Dt), Vector3.One, "wheel");
                listener.WheelsDone();
                tap.Chassis(listener.Chassis(Vector3.One * (s % 5), 1.62f, Dt), ContactListener.PlaceOf(Vector3.One, Vector3.UnitX, 2));
                SoundTap taken = tap.Take();
                gate.Next(SoundMix.ChassisLevel(taken.ChassisHit), taken.ChassisAt, Dt, out _, out _);
            }
        }
        Run();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Run();
        Check.InRange("bytes in 1000 steps", GC.GetAllocatedBytesForCurrentThread() - before, 0, 0);
    }

    private static void Part_sounds()
    {
        for (float hz = 40; hz <= 900; hz += 20)
        {
            Check.Near("low loop recorded at 90 Hz", SoundMix.LowPitch(hz, 90) * 90, SoundMix.LowPitch(hz) * SoundMix.LowLoopHz, .01);
            Check.Near("high loop recorded at 700 Hz", SoundMix.HighPitch(hz, 700) * 700, SoundMix.HighPitch(hz) * SoundMix.HighLoopHz, .01);
        }
        Check.True(SoundMix.PartVolume(0) && SoundMix.PartVolume(2), "volumes in range");
        Check.True(!SoundMix.PartVolume(-1) && !SoundMix.PartVolume(3) && !SoundMix.PartVolume(float.NaN), "volumes out of range");
        Check.True(SoundMix.PartNote(float.NaN) && SoundMix.PartNote(20), "note not given or in range");
        Check.True(!SoundMix.PartNote(0) && !SoundMix.PartNote(float.PositiveInfinity), "notes out of range");
    }

    private static void Part_names()
    {
        var side = new MotorSide();
        side.Add(100, .5f, Vector3.Zero, "small", 10);
        side.Add(200, .5f, Vector3.Zero, "big", 40);
        side.Add(300, .5f, Vector3.Zero, "other", 40);
        side.Close();
        Check.Equal("big", side.Part, "strongest motor, the first of equals");
        Check.Near("note of the side", side.Hz, 200, 1e-3);
        var tap = new SoundTap();
        tap.Wheel(3, default, "a");
        tap.Wheel(9, default, "b");
        tap.Wheel(5, default, "c");
        Check.Equal("b", tap.Take().WheelPart, "hardest hit wheel");
        Check.Equal(null, tap.WheelPart, "taken");
        // One frame's blow is heard a frame later, when nothing touches any more: still that wheel's sound.
        var gate = new HitGate();
        Check.True(!gate.Next(.8f, default, Dt, out _, out _, "b"), "waits for the peak");
        Check.True(gate.Next(0, default, Dt, out _, out _), "heard after it");
        Check.Equal("b", gate.Part, "the wheel of the blow");
    }

    private static void Assets_match()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "mods/ooo-rovers-core/OutOfOptions.csproj"))) dir = dir.Parent;
        string mod = Path.Combine(dir!.FullName, "mods/ooo-rovers-core"), assets = Path.Combine(mod, "assets");
        XElement root = XDocument.Load(Path.Combine(assets, "RoverSounds.xml")).Root!;
        var sounds = root.Elements("Sound").Select(e => e.Attribute("Id")!.Value).Order().ToArray();
        string code = File.ReadAllText(Path.Combine(mod, "rovers/game/Sound/RoverSound.cs"));
        var named = Regex.Matches(code, "\"(OutOfOptionsRover\\w+)\"").Select(m => m.Groups[1].Value).Order().ToArray();
        Check.Equal(string.Join(",", sounds), string.Join(",", named), "sound ids");
        Check.Equal(6, sounds.Length, "sounds");
        var files = root.Elements("SoundFile").ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attribute("Path")!.Value);
        foreach (string path in files.Values) Check.True(File.Exists(Path.Combine(assets, path)), path + " is missing");
        Check.Equal(files.Count, Directory.GetFiles(Path.Combine(assets, "Audio"), "*.ogg").Length, "files without a sound");
        foreach (XElement sound in root.Elements("Sound"))
        {
            Check.Equal("Ignore", sound.Attribute("SimSpeed")?.Value, sound.Attribute("Id")!.Value + " SimSpeed");
            foreach (XElement file in sound.Descendants("SoundFile")) Check.True(files.ContainsKey(file.Attribute("Ref")!.Value), "unknown file " + file.Attribute("Ref")!.Value);
        }
    }
}
