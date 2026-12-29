namespace MeowSci.DancePartyLib;

/// <summary>Only actions packaged and tested with the mod may drive a kitten.</summary>
public sealed record Routine(string Name, bool HidePack, Func<Stream> Open)
{
    public const string WindmillFloss = "Windmill Floss";
    public const string YouCantCMe = "You can't C me";
    public const string Dab = "Dab";
    public const string Griddy = "Griddy";
    public const string MoonShot = "Moon Shot";
    public const string Neat = "Neat";

    public static readonly Routine[] BuiltIns = [
        Embedded(WindmillFloss, hidePack: true),
        Embedded(YouCantCMe, hidePack: true),
        Embedded(Dab, hidePack: true),
        Embedded(Griddy, hidePack: true),
        Embedded(Neat, hidePack: true),
        Embedded(MoonShot, hidePack: true)
    ];

    private static Routine Embedded(string name, bool hidePack) =>
        new(name, hidePack, () => typeof(Routine).Assembly.GetManifestResourceStream(name + ".eva")
            ?? throw new FileNotFoundException($"Missing {name}.eva"));
}
