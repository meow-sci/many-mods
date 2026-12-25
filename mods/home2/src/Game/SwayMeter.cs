using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>Records how the middle of each of a drum's ends moves across its axis, as a ship that waits in front of it and does not turn sees it.</summary>
/// <remarks>Main thread, once a frame at the simulation point. Places are from the centre of mass, which keeps its orbit whatever the drum does about it.</remarks>
internal static class SwayMeter
{
    /// <param name="CircleM">How far the middle gets at most from the middle of its path.</param>
    /// <param name="SpeedMps">Its greatest speed across the axis.</param>
    internal readonly record struct Sway(double CircleM, double SpeedMps, double3 Middle);

    private sealed record Run(Vehicle Drum, double Until)
    {
        public readonly List<(double Time, double3 A, double3 B)> Path = [];
    }

    private static Run? _run;

    public static bool Running => _run is { } run && !run.Drum.IsDisposed && Universe.GetElapsedSeconds() < run.Until;

    public static void Start(Vehicle drum, double seconds) => _run = new Run(drum, Universe.GetElapsedSeconds() + seconds);

    public static void Clear() => _run = null;

    public static void Sample()
    {
        if (!Running || _run is not { } run || !DrumIndex.TryGet(run.Drum, out DrumInfo info)) return;
        ReadOnlyPhysicsStates states = run.Drum.GetPhysicsStates();
        double time = states.Origin.Time.Seconds();
        if (run.Path.Count > 0 && !(time > run.Path[^1].Time)) return;
        states.GetStatesCci(out _, out _, out doubleQuat body2Cci);
        double x = Mod.Dims!.SpokeOuterX;
        run.Path.Add((time, At(-x), At(x)));

        double3 At(double along) => (info.CentreBody + new double3(along, 0, 0).Transform(info.Drum2Body)).Transform(body2Cci);
    }

    /// <summary>Both ends' sway, or null when nothing was recorded.</summary>
    public static (Sway A, Sway B, int Samples, double Seconds)? Result()
    {
        if (_run is not { Path: { Count: > 2 } path }) return null;
        return (Of(static p => p.A), Of(static p => p.B), path.Count, path[^1].Time - path[0].Time);

        Sway Of(Func<(double Time, double3 A, double3 B), double3> pick)
        {
            // The middle of the box round the path, not the mean of the samples: the path need not be a whole number of rounds.
            double3 low = pick(path[0]), high = low;
            foreach (var p in path) (low, high) = (double3.Min(low, pick(p)), double3.Max(high, pick(p)));
            double3 middle = (low + high) * 0.5, axis = middle.NormalizeOrZero();
            double most = 0.0, fastest = 0.0;
            for (int i = 0; i < path.Count; i++)
            {
                most = Math.Max(most, Across(pick(path[i]) - middle));
                if (i > 0) fastest = Math.Max(fastest, Across(pick(path[i]) - pick(path[i - 1])) / (path[i].Time - path[i - 1].Time));
            }
            return new Sway(most, fastest, middle);

            double Across(double3 v) => (v - axis * double3.Dot(v, axis)).Length();
        }
    }
}
