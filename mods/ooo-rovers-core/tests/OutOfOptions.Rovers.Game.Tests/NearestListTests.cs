namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>Obstacles past the limit: the nearest are kept (docs/rovers/integration.md, "One step" 4).</summary>
internal static class NearestListTests
{
    public static (string, Action)[] All =>
    [
        ("Nearest are kept in order when there are more than places", Nearest_are_kept_in_order),
        ("A dropped or pushed out candidate gives its storage back", Dropped_candidate_gives_storage_back),
        ("NaN ranks last", NaN_ranks_last),
    ];

    private static void Nearest_are_kept_in_order()
    {
        var list = new NearestList(4);
        float[] distances = [5, 1, 9, 3, 7, 0.5f, 2, 8];
        for (int i = 0; i < distances.Length; i++) list.Offer(distances[i], i, out _);
        Check.InRange("kept", list.Count, 4, 4);
        Check.InRange("offered", list.Offered, 8, 8);
        float[] expected = [0.5f, 1, 2, 3];
        for (int i = 0; i < 4; i++) Check.Near($"distance {i}", list.DistanceAt(i), expected[i], 0);
        Check.InRange("nearest item", list.ItemAt(0), 5, 5);
    }

    private static void Dropped_candidate_gives_storage_back()
    {
        var list = new NearestList(2);
        list.Offer(1, 10, out int released);
        Check.InRange("nothing released while there is room", released, -1, -1);
        list.Offer(2, 11, out released);
        list.Offer(3, 12, out released);
        Check.InRange("a further one is dropped", released, 12, 12);
        list.Offer(0, 13, out released);
        Check.InRange("a nearer one pushes the furthest out", released, 11, 11);
        Check.InRange("nearest item", list.ItemAt(0), 13, 13);
    }

    private static void NaN_ranks_last()
    {
        var list = new NearestList(3);
        list.Offer(float.NaN, 1, out _);
        list.Offer(4, 2, out _);
        Check.InRange("finite first", list.ItemAt(0), 2, 2);
    }
}
