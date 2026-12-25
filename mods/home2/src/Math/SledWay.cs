using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>Something that a sled cannot go through: another sled, or whatever stands on the end's face.</summary>
/// <param name="ReachM">From its middle to its side.</param>
/// <param name="IsSled">It lies along its spoke; on the turntable, if only in part, it keeps the table from turning.</param>
internal readonly record struct Blocker(string Name, double RadiusM, double AngleDeg, double ReachM, bool IsSled);

/// <summary>
/// The way of a sled over the end's face: along its spoke, and to any other spoke by the turntable. A sled cannot pass another, and nothing
/// makes room by itself: what is in the way blocks it.
/// </summary>
internal static class SledWay
{
    public const double HalfLengthM = 5.0, HalfWidthM = 3.0;

    /// <summary>Kept clear of what is in the way, m.</summary>
    private const double SpareM = 1.0;

    /// <summary>A sled this near to the axis is on the hub's place, m.</summary>
    public const double AtHubM = 0.5;

    /// <summary>The places it goes to, one run after another: a way to another spoke stops at the hub, where the table turns. None when it is there.</summary>
    public static IReadOnlyList<SledPlace> Runs(SledSystem system, SledPose from, SledPlace goal)
    {
        if (from.RadiusM < AtHubM) return goal.IsHub ? [] : [goal];
        if (goal.IsHub) return [goal];
        if (Math.Abs(SledPath.Turn(system.NearestSpokeDeg(from.AngleDeg), goal.AngleDeg)) > 1.0) return [system.Hub, goal];
        return Math.Abs(from.RadiusM - goal.RadiusM) < 0.01 ? [] : [goal];
    }

    /// <summary>The first thing in the way to a place, or at it; null when the way is free.</summary>
    /// <param name="others">Everything but the sled itself.</param>
    public static Blocker? InWay(SledSystem system, double tableRadiusM, SledPose from, SledPlace goal, IReadOnlyCollection<Blocker> others)
    {
        SledPose at = from;
        foreach (SledPlace next in Runs(system, from, goal))
        {
            bool atHub = at.RadiusM < AtHubM;
            double spoke = atHub ? next.AngleDeg : system.NearestSpokeDeg(at.AngleDeg);
            if (InLane(spoke, at.RadiusM, next.RadiusM, others) is { } found) return found;
            // Another sled partly on the table holds its track.
            if (atHub || next.IsHub)
                foreach (Blocker other in others)
                    if (other.IsSled && other.RadiusM - HalfLengthM < tableRadiusM) return other;
            at = next.IsHub ? new SledPose(0.0, spoke) : next.Pose;
        }
        return null;
    }

    /// <summary>The nearest thing that a sled on a spoke would meet between two distances from the axis. What stands on the sled itself rides along.</summary>
    public static Blocker? InLane(double spokeDeg, double from, double to, IReadOnlyCollection<Blocker> others)
    {
        Blocker? nearest = null;
        double best = double.PositiveInfinity;
        foreach (Blocker other in others)
        {
            double turn = (other.AngleDeg - spokeDeg) * Math.PI / 180.0;
            double along = other.RadiusM * Math.Cos(turn), aside = Math.Abs(other.RadiusM * Math.Sin(turn));
            if (aside >= HalfWidthM + other.ReachM || !other.IsSled && aside < HalfWidthM && Math.Abs(along - from) < HalfLengthM) continue;
            double room = HalfLengthM + other.ReachM + SpareM;
            // Behind it, however near, it is not in the way.
            if (along < Math.Min(from, to) - (to < from ? room : 0.0) || along > Math.Max(from, to) + (to > from ? room : 0.0)) continue;
            double away = Math.Abs(along - from);
            if (away >= best) continue;
            (nearest, best) = (other, away);
        }
        return nearest;
    }

    /// <summary>Every place it can go to as things are.</summary>
    /// <param name="promised">Places that other sleds are on their way to.</param>
    public static IEnumerable<SledPlace> Reachable(SledSystem system, double tableRadiusM, SledPose from, IReadOnlyCollection<Blocker> others, IReadOnlyCollection<string> promised)
        => system.Places.Where(p => !promised.Contains(p.Id) && Runs(system, from, p).Count > 0 && InWay(system, tableRadiusM, from, p, others) == null);
}

/// <summary>The disc in the middle of the end with the piece of track across it. Angles are its track's, in degrees.</summary>
internal static class Turntable
{
    /// <summary>The nearest angle at which the track lines up with a spoke: its two ends are alike.</summary>
    public static double Aligned(double now, double spokeDeg) => now + Math.IEEERemainder(spokeDeg - now, 180.0);
}
