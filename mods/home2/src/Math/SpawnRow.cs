using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>Places on the floor round someone who stands there: axis position and angle.</summary>
internal static class SpawnRow
{
    /// <summary>Where the middles of balls lie in a row with the same gap between each two, from the row's middle.</summary>
    public static double[] Offsets(IReadOnlyList<double> radii, double gap)
    {
        var offsets = new double[radii.Count];
        double at = -(2.0 * radii.Sum() + gap * (radii.Count - 1)) / 2.0;
        for (int i = 0; i < radii.Count; i++)
        {
            offsets[i] = at + radii[i];
            at += 2.0 * radii[i] + gap;
        }
        return offsets;
    }

    /// <summary>The place some way ahead of and to the side of someone on the floor.</summary>
    /// <param name="stands">Where they are, in the drum's frame.</param>
    /// <param name="faces">Where they look, in the drum's frame; only its direction along the floor counts.</param>
    public static (double X, double Angle) Beside(Cylindrical stands, Vec3 faces, double ahead, double aside, double floorRadius)
    {
        double round = -Math.Sin(stands.Angle) * faces.Y + Math.Cos(stands.Angle) * faces.Z, along = faces.X;
        double length = Math.Sqrt(round * round + along * along);
        // Looking straight up or down: along the drum.
        (along, round) = length > 1e-3 ? (along / length, round / length) : (1.0, 0.0);
        return (stands.X + ahead * along - aside * round, stands.Angle + (ahead * round + aside * along) / floorRadius);
    }

    /// <summary>Distance from the axis at which a ball touches the flat plate below it.</summary>
    public static double BallRadiusAt(DrumDims dims, double x, double angle, double ball)
        => DrumFrame.GroundRadiusAt(dims, x, angle) * (1.0 - ball / dims.FloorRadiusM);
}
