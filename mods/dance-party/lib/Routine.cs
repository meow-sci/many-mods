namespace MeowSci.DancePartyLib;

/// <summary>Only actions packaged and tested with the mod may drive a kitten.</summary>
public sealed record Routine(string Name, bool DropPack, Func<Stream> Open)
{
    public const string WindmillFloss = "Windmill Floss";
    public const string YouCantCMe = "You can't C me";
    public const string Dab = "Dab";
    public const string Griddy = "Griddy";
    public const string MoonShot = "Moon Shot";
    public const string Neat = "Neat";

    public static readonly Routine[] BuiltIns = [
        Embedded(WindmillFloss, dropPack: true),
        Embedded(YouCantCMe, dropPack: true),
        Embedded(Dab, dropPack: true),
        Embedded(Griddy, dropPack: true),
        Embedded(Neat, dropPack: true),
        Embedded(MoonShot, dropPack: true)
    ];

    private static Routine Embedded(string name, bool dropPack) =>
        new(name, dropPack, () => typeof(Routine).Assembly.GetManifestResourceStream(name + ".eva")
            ?? throw new FileNotFoundException($"Missing {name}.eva"));
}
