using System;
using System.Collections.Generic;

namespace MeowSci.Home2.Core;

/// <summary>
/// Which searchlight lights which target: the nearest free one on the target's side of the spine, or else the next nearest. A target
/// keeps its head until another is clearly nearer or the spine comes between them, so that nothing hops while it moves.
/// </summary>
/// <remarks>The order in which targets were asked for is their order here: the first ones keep their light when there are too many.</remarks>
internal sealed class SpotlightRota<T>(DrumDims dims) where T : notnull
{
    /// <summary>Heads that can be lit at once.</summary>
    public const int MostLit = 8;

    /// <summary>A head is given a target that stands at least this high over the edge of the spine, degrees...</summary>
    private const double TakeElevationDeg = 10.0;

    /// <summary>...and keeps it down to this.</summary>
    private const double KeepElevationDeg = 5.0;

    /// <summary>How much nearer, in squared distance, another head must be to take over: the target has gone 10 m past the middle
    /// between two stations, whatever its height.</summary>
    private const double TakeOverM2 = 2.0 * SpotlightHeads.SpacingM * 10.0;

    private readonly List<T> _wanted = [];
    private readonly Dictionary<T, int> _lit = [];

    public SpotlightHead[] Heads { get; } = SpotlightHeads.Places(dims);

    /// <summary>Everything that is to be lit, also what has no head now, in the order it was asked for.</summary>
    public IReadOnlyList<T> Wanted => _wanted;

    /// <summary>The index of the head that is on each target.</summary>
    public IReadOnlyDictionary<T, int> Lit => _lit;

    /// <returns>False when it was asked for already.</returns>
    public bool Ask(T target)
    {
        if (_wanted.Contains(target)) return false;
        _wanted.Add(target);
        return true;
    }

    public bool Release(T target)
    {
        _lit.Remove(target);
        return _wanted.Remove(target);
    }

    /// <summary>Hands out the heads for where everything is now. What has left the drum is released.</summary>
    /// <param name="place">In the drum's frame; null when it is not known just now, and the target then stays as it is.</param>
    public void Update(Func<T, Vec3?> place)
    {
        for (int i = 0; i < _wanted.Count; i++)
        {
            T target = _wanted[i];
            if (place(target) is not { } at) continue;
            if (!SpotlightHeads.InDrum(dims, at))
            {
                Release(target);
                i--;
                continue;
            }
            int best = NearestFree(at);
            if (_lit.TryGetValue(target, out int held))
            {
                bool seen = SpotlightHeads.Elevation(Heads[held], at) >= KeepElevationDeg;
                if (seen && (best < 0 || Far(best, at) + TakeOverM2 > Far(held, at))) continue;
                _lit.Remove(target);
            }
            if (best >= 0 && _lit.Count < MostLit) _lit[target] = best;
        }
    }

    private double Far(int head, Vec3 at) => (at - Heads[head].Lamp).LengthSquared;

    private int NearestFree(Vec3 at)
    {
        int best = -1;
        for (int i = 0; i < Heads.Length; i++)
            if (!_lit.ContainsValue(i) && SpotlightHeads.Elevation(Heads[i], at) >= TakeElevationDeg && (best < 0 || Far(i, at) < Far(best, at)))
                best = i;
        return best;
    }
}
