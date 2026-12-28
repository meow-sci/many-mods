namespace MeowSci.DancePartyLib;

/// <summary>Only actions packaged and tested with the mod may drive a kitten.</summary>
public sealed record Routine(string Name, bool HidePack, Func<Stream> Open)
{
    public static readonly Routine[] BuiltIns = [
        new("Windmill Floss", true, () => typeof(Routine).Assembly.GetManifestResourceStream("Windmill Floss.eva")
            ?? throw new FileNotFoundException("Missing Windmill Floss.eva"))
    ];
}
