using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>What comes down, as far as breaking goes.</summary>
internal enum LandingKind { Ball, Kitten, Craft }

/// <summary>
/// Whether a push off the floor ends badly. The floor stops a body within a step or two: past some speed that is more than the 50 g the game
/// lets a craft take, or the 125 g of a kitten. The mod keeps its own balls whole.
/// </summary>
internal static class LandingRisk
{
    /// <summary>
    /// Where the warning starts, m/s. No craft seen in the game broke below its number. Craft differ: a Scout broke at 7.7,
    /// a ship lost parts at 9.8, probe cores broke from 9 and capsules from 12. Kittens mostly live to 23.1, but 3 of 29 died at about 18 and 2 of 41 at 21.3;
    /// none of those from 14.4. It is luck for a while (docs/physics.md, "Pop up").
    /// </summary>
    public const double CraftMps = 7.0, KittenMps = 14.4;

    /// <summary>What to say before pushing these up, null when all should live. Straight up they land as fast as they left.</summary>
    /// <param name="omega">Of the drum, rad/s.</param>
    public static string? Warning(double omega, double floorRadius, double height, IReadOnlyCollection<LandingKind> who)
    {
        double wall = Math.Abs(omega) * floorRadius;
        if (!(wall > 1.0) || !(height > 0.0) || height > PopUpMath.MostOfRadius * floorRadius) return null;
        double speed = PopUpMath.UpSpeed(wall, floorRadius, height);
        bool craft = speed > CraftMps && who.Contains(LandingKind.Craft), kitten = speed > KittenMps && who.Contains(LandingKind.Kitten);
        if (!craft && !kitten) return null;
        string harm = craft && kitten ? "can break craft and kill a kitten" : craft ? "can break craft" : "can kill a kitten";
        return FormattableString.Invariant($"Comes down at {speed:0} m/s, which {harm}.{(who.Contains(LandingKind.Ball) ? " The balls survive." : "")}");
    }
}
