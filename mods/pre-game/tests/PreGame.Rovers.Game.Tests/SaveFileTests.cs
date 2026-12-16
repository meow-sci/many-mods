namespace MeowSci.PreGame.Rovers.Game.Tests;

/// <summary>pre-game.json beside a save (integration.md, "Saving").</summary>
internal static class SaveFileTests
{
    public static readonly (string, Action)[] All =
    [
        ("Save file: round trip, schema 1 read, newer schema not used, damaged file gives defaults and one problem", Round_trip),
    ];

    private static void Round_trip()
    {
        RoverSaved a = new("Rover A", false, 1.5f, 0.75f, -0.5f, 123.25), b = new("Rover B", true, 0, -1, 0, 0);
        string text = RoverSaveFile.Write([a, b]);
        var read = RoverSaveFile.Read(text, out bool newer, out string? problem);
        Check.True(!newer && problem == null && read.Count == 2, "read back two");
        Check.True(read["Rover A"] == a && read["Rover B"] == b, "the same values");
        read = RoverSaveFile.Read(text.Replace("\"schema\": 1", "\"schema\": 2"), out newer, out problem);
        Check.True(newer && read.Count == 0 && problem == null, "a newer schema is not used");
        foreach (string bad in new[] { "{", "", "[]", "{\"schema\": 1}", "{\"schema\": \"x\"}" })
        {
            read = RoverSaveFile.Read(bad, out newer, out problem);
            Check.True(!newer && read.Count == 0 && problem != null, $"damaged '{bad}' gives defaults and a problem");
        }
        read = RoverSaveFile.Read("{\"schema\":1,\"rovers\":{\"vehicles\":[{\"vehicle\":\"X\",\"rideHeight\":9}]}}", out _, out _);
        Check.True(read["X"].RideHeight == 1 && read["X"].Power, "out of range brought in, defaults for the rest");
    }
}
