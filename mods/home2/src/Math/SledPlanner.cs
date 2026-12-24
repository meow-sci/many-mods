using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>One sled run from a place to another. At most one of the two is on a spoke that the other is not on: such a run begins or ends on the turntable.</summary>
internal readonly record struct SledMove(string Sled, SledPlace From, SledPlace To);

/// <summary>
/// Which sleds have to run, one after another, so that one gets where it is wanted. The end has one track: from the middle of the
/// turntable out along each spoke, and a sled cannot pass another. What is in the way is put where the least running is.
/// </summary>
internal static class SledPlanner
{
    /// <summary>Running a sled that is only in the way counts this much more, so that others stay where they are when there is a choice.</summary>
    private const double OthersCost = 1.5;

    /// <summary>What a run costs besides its metres: locking, releasing and turning the table.</summary>
    private const double RunCostM = 30.0;

    /// <param name="at">Where each sled stands.</param>
    /// <returns>The runs in order, none when it is there already; null when there is no way, as with every place taken.</returns>
    public static IReadOnlyList<SledMove>? Plan(SledSystem system, IReadOnlyDictionary<string, SledPlace> at, string sled, SledPlace goal)
    {
        string[] sleds = [.. at.Keys.Order(StringComparer.Ordinal)];
        SledPlace[] places = system.Places;
        int wanted = Array.IndexOf(sleds, sled), target = Index(goal);
        if (wanted < 0) throw new ArgumentException($"there is no sled '{sled}'");
        int[] start = [.. sleds.Select(s => Index(at[s]))];

        // The cheapest order of runs, by Dijkstra over who stands where: a handful of sleds on nine places.
        var best = new Dictionary<string, (double Cost, string? Before, SledMove Move)> { [Key(start)] = (0.0, null, default) };
        var open = new PriorityQueue<int[], double>();
        open.Enqueue(start, 0.0);
        var done = new HashSet<string>();
        while (open.TryDequeue(out int[]? stand, out double cost))
        {
            string key = Key(stand);
            if (!done.Add(key)) continue;
            if (stand[wanted] == target) return Trail(best, key);
            for (int i = 0; i < stand.Length; i++)
                for (int to = 0; to < places.Length; to++)
                {
                    SledPlace here = places[stand[i]], there = places[to];
                    if (to == stand[i] || !IsClear(places, stand, here, there)) continue;
                    double next = cost + (RunCostM + Math.Abs(here.RadiusM - there.RadiusM)) * (i == wanted ? 1.0 : OthersCost);
                    int[] then = [.. stand];
                    then[i] = to;
                    string thenKey = Key(then);
                    if (best.TryGetValue(thenKey, out var known) && known.Cost <= next) continue;
                    best[thenKey] = (next, key, new SledMove(sleds[i], here, there));
                    open.Enqueue(then, next);
                }
        }
        return null;

        int Index(SledPlace place)
        {
            int index = Array.FindIndex(places, p => p.Id == place.Id);
            return index >= 0 ? index : throw new ArgumentException($"'{place.Id}' is no place for a sled");
        }
    }

    /// <summary>Whether a sled can run between two places in one go, with nobody on its way or at its end.</summary>
    private static bool IsClear(SledPlace[] places, int[] stand, SledPlace from, SledPlace to)
    {
        // From spoke to spoke it is two runs, with a stop on the turntable.
        if (!from.IsHub && !to.IsHub && from.AngleDeg != to.AngleDeg) return false;
        double angle = from.IsHub ? to.AngleDeg : from.AngleDeg, near = Math.Min(from.RadiusM, to.RadiusM), far = Math.Max(from.RadiusM, to.RadiusM);
        foreach (int index in stand)
        {
            SledPlace other = places[index];
            if (other.Id == from.Id) continue;
            if (other.IsHub ? near == 0.0 : other.AngleDeg == angle && other.RadiusM >= near && other.RadiusM <= far) return false;
        }
        return true;
    }

    private static List<SledMove> Trail(Dictionary<string, (double Cost, string? Before, SledMove Move)> best, string key)
    {
        var moves = new List<SledMove>();
        while (best[key] is { Before: { } before } step)
        {
            moves.Add(step.Move);
            key = before;
        }
        moves.Reverse();
        return moves;
    }

    private static string Key(int[] stand) => string.Join(',', stand);
}

/// <summary>The disc in the middle of the end with the piece of track across it. Angles are its track's, in degrees.</summary>
internal static class Turntable
{
    /// <summary>The nearest angle at which the track lines up with a spoke: its two ends are alike.</summary>
    public static double Aligned(double now, double spokeDeg) => now + Math.IEEERemainder(spokeDeg - now, 180.0);
}
