using System.Text.Json.Nodes;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>One sound as a part wants it: how loud against the default, and for a motor loop the note it was recorded at.</summary>
internal readonly record struct PartSound(SoundBehavior? Sound, float Volume = 1, float Note = 0)
{
    /// <summary>What the part's XML names, or the default. A loop without a note is taken to be at the default's.</summary>
    internal static PartSound Of(string element, OutOfOptionsSound? named, PartSound standard, Action<string> problem)
    {
        if (named?.Value is not { } sound) return standard;
        float note = named is OutOfOptionsMotorSound motor ? motor.Hz : float.NaN;
        string? wrong = !SoundMix.PartVolume(named.Volume) ? $"Volume {named.Volume} outside 0 to 2"
            : !SoundMix.PartNote(note) ? $"Hz {note} outside 20 to 5000" : null;
        if (wrong == null) return new(sound, named.Volume, float.IsNaN(note) ? standard.Note : note);
        problem($"{element} has {wrong}: the default sound is used");
        return standard;
    }
}

/// <summary>
/// The sounds of a rover part (docs/rovers/making-parts.md, "Sounds"): those its XML names, the defaults for the rest. Main
/// thread. <see cref="Load"/> reads them once; after that a sound costs a look-up by part id and nothing is allocated.
/// </summary>
internal sealed record PartSounds(PartSound Low, PartSound High, PartSound Hit, PartSound Light, PartSound Heavy, PartSound Scrape)
{
    /// <summary>What a part without sounds of its own has: assets/RoverSounds.xml.</summary>
    internal static PartSounds Standard { get; private set; } = new(default, default, default, default, default, default);

    private static Dictionary<string, PartSounds> _own = [];

    internal static void Load(PartSounds standard, Action<string>? log)
    {
        Standard = standard;
        _own = RoverPartXml.OwnSounds(log);
    }

    /// <summary>What an element names, or null when it names nothing.</summary>
    internal static PartSounds? Of(OutOfOptionsPartElement element, Action<string> problem)
    {
        PartSounds s = Standard;
        PartSounds own = element switch
        {
            OutOfOptionsMotor m => s with
            {
                Low = PartSound.Of("LowSound", m.LowSound, s.Low, problem), High = PartSound.Of("HighSound", m.HighSound, s.High, problem)
            },
            OutOfOptionsWheel w => s with { Hit = PartSound.Of("HitSound", w.HitSound, s.Hit, problem) },
            OutOfOptionsChassis c => s with
            {
                Light = PartSound.Of("LightCrunchSound", c.LightCrunchSound, s.Light, problem),
                Heavy = PartSound.Of("HeavyCrunchSound", c.HeavyCrunchSound, s.Heavy, problem),
                Scrape = PartSound.Of("ScrapeSound", c.ScrapeSound, s.Scrape, problem)
            },
            _ => s
        };
        return own == s ? null : own;
    }

    internal static PartSounds For(string? part) => part != null && _own.TryGetValue(part, out PartSounds? own) ? own : Standard;

    /// <summary>The chassis sounds of a craft: those of its first part, in the order it is built, that names any.</summary>
    internal static PartSounds ForChassis(RoverLayout layout)
    {
        foreach (var part in layout.Parts)
            if (_own.TryGetValue(part.PartId, out PartSounds? own)
                && (own.Light != Standard.Light || own.Heavy != Standard.Heavy || own.Scrape != Standard.Scrape)) return own;
        return Standard;
    }

    /// <summary>For the harness: the parts with sounds of their own.</summary>
    internal static JsonObject State()
    {
        var parts = new JsonObject();
        foreach (var (id, own) in _own)
            parts[id] = new JsonObject
            {
                ["low"] = own.Low.Sound?.Id, ["high"] = own.High.Sound?.Id, ["hit"] = own.Hit.Sound?.Id, ["light"] = own.Light.Sound?.Id,
                ["heavy"] = own.Heavy.Sound?.Id, ["scrape"] = own.Scrape.Sound?.Id
            };
        return parts;
    }
}
