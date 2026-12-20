using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>Native spawn bounds are in assembly axes: +X up, +Y along the deck's heading, +Z to its left.</summary>
public readonly record struct DeckLaunchPose(double X, double Y, double Z, double Heading)
{
    public static DeckLaunchPose At(RailPath rail, double distance, double deckZ, double bottomFromMass)
    {
        rail.PlatformPrecise(distance, out double x, out double y, out double heading);
        return new(x, y, deckZ - bottomFromMass, heading);
    }

    /// <summary>Checks the mass-centred spawn box against the deck and, when near the VAB, its craft height limit.</summary>
    public static bool Fits(SiteLayout layout, double bottom, double top, double minAlong, double maxAlong,
        double minAcross, double maxAcross, bool shedClearance = true) =>
        double.IsFinite(bottom) && double.IsFinite(top) && bottom <= top && (!shedClearance || top - bottom <= layout.Vab.CraftMaxHeight)
        && -layout.Platform.Length / 2 <= minAlong && minAlong <= maxAlong && maxAlong <= layout.Platform.Length / 2
        && -layout.Platform.Width / 2 <= minAcross && minAcross <= maxAcross && maxAcross <= layout.Platform.Width / 2;
}
