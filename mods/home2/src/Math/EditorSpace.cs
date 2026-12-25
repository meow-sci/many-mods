using System;

namespace MeowSci.Home2.Core;

/// <summary>The vehicle editor's room for a craft of a certain size (docs/editor.md). Metres; half the edge for the room.</summary>
/// <param name="ReachM">The craft's farthest corner from the editor's origin.</param>
/// <param name="OrbitM">How far the orbit camera may back off.</param>
/// <param name="PanM">How far the camera's middle may be moved along the craft. With <paramref name="OrbitM"/> it must not get through the wall.</param>
/// <param name="LampM">Where the six lamps stand that shine on the craft, <paramref name="LampRangeM"/> how far they reach, short of the walls behind it.</param>
public readonly record struct EditorSpace(double ReachM, double RoomM, double OrbitM, double PanM, double LampM, double LampRangeM, double LampPower)
{
    /// <summary>The game's own room.</summary>
    public static readonly EditorSpace Game = new(0.0, 150.0, 100.0, 50.0, 130.0, 380.0, 10000.0);

    /// <summary>A craft reaching no farther than this from the editor's origin has the game's own room.</summary>
    public const double FitsM = 100.0;

    /// <summary>How far off a craft too large for the game's room is seen at first, times its reach: 40 degrees show all of it.</summary>
    public const double StandOff = 2.8;

    /// <summary>
    /// The game's light pass drops a lamp where the cosine of its light on a surface over the distance squared is below 1e-7, however strong it is: at
    /// most 3 km, less where the light falls aslant. So the lamps do not stand as far off as the walls, and each wall has four of its own.
    /// </summary>
    public const double DarkBelow = 1e-7;

    public bool IsGame => RoomM == Game.RoomM;

    /// <summary>Where the walls' own lamps stand, just clear of the craft with their backs to it, and how strong they are.</summary>
    public double WallLampM => 1.3 * ReachM;

    public double WallLampPower => 0.25 * (RoomM - WallLampM) * (RoomM - WallLampM);

    public static EditorSpace For(double reachM)
    {
        if (!(reachM > FitsM) || !double.IsFinite(reachM)) return Game with { ReachM = double.IsFinite(reachM) ? reachM : 0.0 };
        double lamp = 1.9 * reachM, atCraft = Game.LampPower / (Game.LampM * Game.LampM);
        return new EditorSpace(reachM, 4.0 * reachM, 3.2 * reachM, 0.75 * reachM, lamp, 5.25 * reachM, 2.0 * atCraft * lamp * lamp);
    }
}
