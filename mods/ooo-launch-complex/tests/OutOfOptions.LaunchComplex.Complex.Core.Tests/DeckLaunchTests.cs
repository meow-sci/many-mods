using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class DeckLaunchTests
{
    public static void Deck_launch_uses_the_actual_chord_heading_and_mass_clearance()
    {
        var layout = ModFiles.Layout;
        var rail = new RailPath(layout);
        var moving = new MovingPose(rail);
        const double bottomFromMass = -3.125;
        foreach (double distance in new[] { 0, 65, rail.Joints[0], (rail.Joints[0] + rail.Joints[1]) / 2, rail.Joints[1], rail.Length })
        {
            DeckLaunchPose pose = DeckLaunchPose.At(rail, distance, layout.DeckZ, bottomFromMass);
            moving.Local(distance, pose.X, pose.Y, out double along, out double across);
            Check.Near(0, along, 1e-12, "mass centre along");
            Check.Near(0, across, 1e-12, "mass centre across");
            Check.Near(layout.DeckZ, pose.Z + bottomFromMass, 1e-12, "lowest point touches the deck");
            var platform = moving.AtDistance(distance);
            Check.Near(platform.Heading, pose.Heading, 1e-12, "heading along the actual bogie chord");
        }

        Check.That(DeckLaunchPose.Fits(layout, -3, 5, -2, 4, -1, 3), "a small asymmetric craft fits");
        Check.That(!DeckLaunchPose.Fits(layout, -3, 5, -13, 4, -1, 3), "mass offset sends the craft over the deck");
        Check.That(!DeckLaunchPose.Fits(layout, -3, 5, -2, 4, -1, 12), "width must fit");
        Check.That(!DeckLaunchPose.Fits(layout, -3, 120, -2, 4, -1, 3), "height must fit the launch envelope");
        Check.That(DeckLaunchPose.Fits(layout, -3, 120, -2, 4, -1, 3, shedClearance: false), "direct pad launch can clear the Shed height limit");
        Check.That(!DeckLaunchPose.Fits(layout, double.NaN, 5, -2, 4, -1, 3), "invalid geometry is refused");
    }
}
