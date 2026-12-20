using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class ZoneChoiceTests
{
    public static void Nearest_six_of_eight_in_list_order()
    {
        double[] distances = [5, 80, 1, 70, 3, 90, 2, 4];
        Span<int> chosen = stackalloc int[6];
        int count = ZoneChoice.Nearest(distances, chosen);
        Check.Equal(6, count, "six chosen");
        Check.Equal("0,2,3,4,6,7", string.Join(",", chosen[..count].ToArray()), "the six nearest, in list order");
    }

    public static void Fewer_than_six_are_all_chosen()
    {
        double[] distances = [9, 1, 5];
        Span<int> chosen = stackalloc int[6];
        int count = ZoneChoice.Nearest(distances, chosen);
        Check.Equal(3, count, "all three");
        Check.Equal("0,1,2", string.Join(",", chosen[..count].ToArray()), "in list order");
    }

    public static void Ties_and_unknown_distances_keep_the_list_order()
    {
        double[] distances = [double.NaN, 1, 1, 1, 1, 1, 1, 1];
        Span<int> chosen = stackalloc int[6];
        int count = ZoneChoice.Nearest(distances, chosen);
        Check.Equal("1,2,3,4,5,6", string.Join(",", chosen[..count].ToArray()), "equal distances: the first ones; NaN last");
        Check.That(ZoneChoice.Same(chosen[..count], [1, 2, 3, 4, 5, 6]), "same set");
        Check.That(!ZoneChoice.Same(chosen[..count], [1, 2, 3, 4, 5, 7]), "another set");
        Check.That(!ZoneChoice.Same(chosen[..count], [1, 2, 3, 4, 5]), "a shorter set");
    }

    public static void Choosing_allocates_nothing()
    {
        double[] distances = [5, 80, 1, 70, 3, 90, 2, 4, 7, 6];
        Span<int> chosen = stackalloc int[6];
        ZoneChoice.Nearest(distances, chosen);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            distances[i % distances.Length] = i;
            ZoneChoice.Nearest(distances, chosen);
        }
        Check.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, "bytes allocated by 1000 choices");
    }
}
