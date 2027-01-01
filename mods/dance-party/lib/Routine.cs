namespace MeowSci.DancePartyLib;

/// <summary>Only actions packaged and tested with the mod may drive a kitten.</summary>
public sealed record Routine(string Name, bool DropPack, Func<Stream> Open, string AudioFile, float RepeatDelay)
{
    public const string WindmillFloss = "Windmill Floss";
    public const string YouCantCMe = "You can't C me";
    public const string Dab = "Dab";
    public const string Griddy = "Griddy";
    public const string MoonShot = "Moon Shot";
    public const string Moonwalk = "Moonwalk";
    public const string RunningMan = "Running Man";
    public const string RogerRabbit = "Roger Rabbit";
    public const string Neat = "Neat";

    public static readonly Routine[] BuiltIns = [
        Embedded(WindmillFloss, dropPack: true, "Audio/windmill_floss.ogg"),
        Embedded(YouCantCMe, dropPack: true, "Audio/u_cant_c_me.ogg"),
        Embedded(Dab, dropPack: true),
        Embedded(Griddy, dropPack: true, "Audio/get_griddy.ogg"),
        // The shutter recording ends before the 124-frame animation. Leave the remaining time quiet.
        Embedded(Neat, dropPack: true, "Audio/neat.ogg", repeatDelay: 124f / 60 - 76_347f / 48_000),
        Embedded(MoonShot, dropPack: true, "Audio/golf_ball_hit.ogg"),
        Embedded(Moonwalk, dropPack: false),
        Embedded(RunningMan, dropPack: true),
        Embedded(RogerRabbit, dropPack: true)
    ];

    private static Routine Embedded(string name, bool dropPack, string audioFile = "", float repeatDelay = 0) =>
        new(name, dropPack, () => typeof(Routine).Assembly.GetManifestResourceStream(name + ".eva")
            ?? throw new FileNotFoundException($"Missing {name}.eva"), audioFile, repeatDelay);
}
