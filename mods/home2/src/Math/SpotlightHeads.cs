using System;
using System.Collections.Generic;

namespace MeowSci.Home2.Core;

/// <summary>One searchlight on the spine, in the drum's frame.</summary>
/// <param name="Lamp">Where its light comes from.</param>
/// <param name="Outward">Away from the axis: it can only light what is on that side of the spine.</param>
internal readonly record struct SpotlightHead(int Station, Vec3 Lamp, Vec3 Outward);

/// <summary>Where the searchlights are and what each can reach.</summary>
internal static class SpotlightHeads
{
    /// <summary>How far past an end something still counts as in the drum, m.</summary>
    private const double LeaveMarginM = 20.0;

    /// <summary>
    /// Every head: stations evenly about mid length, two heads each on opposite sides, every other station turned by 90 degrees.
    /// The only place that knows where they are.
    /// </summary>
    public static SpotlightHead[] Places(DrumDims dims)
    {
        SpotlightRow row = dims.Spotlights;
        var heads = new List<SpotlightHead>();
        int stations = (int)Math.Round((row.LastM - row.FirstM) / row.SpacingM) + 1;
        for (int station = 0; station < stations; station++)
        {
            double turn = (station & 1) == 0 ? 0.0 : Math.PI / 2.0;
            for (int side = 0; side < 2; side++)
            {
                double angle = turn + side * Math.PI;
                var outward = new Vec3(0, Math.Cos(angle), Math.Sin(angle));
                heads.Add(new SpotlightHead(station, new Vec3(row.FirstM + station * row.SpacingM, 0, 0) + row.LampRadiusM * outward, outward));
            }
        }
        return heads.ToArray();
    }

    /// <summary>The angle at which a head sees something over the edge of the spine, degrees: 90 is straight out, under 0 is behind it.</summary>
    public static double Elevation(in SpotlightHead head, Vec3 target)
    {
        Vec3 to = target - head.Lamp;
        return to.Length > 0.0 ? Math.Asin(Math.Clamp(Vec3.Dot(to, head.Outward) / to.Length, -1.0, 1.0)) * 180.0 / Math.PI : -90.0;
    }

    /// <summary>Whether a place is in the drum, or only just out of one of its ends.</summary>
    public static bool InDrum(DrumDims dims, Vec3 place)
        => Math.Abs(place.X) <= dims.LengthM / 2.0 + LeaveMarginM && DrumFrame.ToCylindrical(place).Radius <= dims.FloorRadiusM + dims.ShellThicknessM;
}

/// <summary>A lit head's beam in the drum's frame.</summary>
/// <param name="Distance">From the lamp to the middle of its target.</param>
/// <param name="Radius">Of the lit circle at that distance.</param>
/// <param name="Reach">From the lamp to where the beam meets the floor behind the target, or leaves the drum.</param>
internal readonly record struct SpotlightAim(Vec3 Lamp, Vec3 Direction, double Distance, double Radius, double Reach)
{
    /// <summary>The lit circle round anything small, m: 7 m of light on the floor.</summary>
    public const double LeastRadiusM = 3.5;

    /// <summary>And round the largest craft.</summary>
    public const double MostRadiusM = 15.0;

    /// <summary>The circle over the radius of what is in it.</summary>
    private const double Room = 1.4;

    /// <summary>Half the angle of the cone.</summary>
    public double HalfAngle => Math.Atan2(Radius, Distance);

    /// <returns>Null when the target is at the lamp itself.</returns>
    public static SpotlightAim? At(DrumDims dims, in SpotlightHead head, Vec3 target, double targetRadius)
    {
        Vec3 to = target - head.Lamp;
        double distance = to.Length;
        if (!(distance > 1.0)) return null;
        Vec3 direction = 1.0 / distance * to;
        // Closer than its own size a craft would need a floodlight.
        double radius = Math.Min(Math.Clamp(Room * targetRadius, LeastRadiusM, MostRadiusM), 0.5 * distance);
        return new SpotlightAim(head.Lamp, direction, distance, radius, ReachOf(dims, head.Lamp, direction));
    }

    /// <summary>A beam that follows nothing: its circle is so large, straight below the lamp, and grows with the way to the floor.</summary>
    public static SpotlightAim Along(DrumDims dims, in SpotlightHead head, Vec3 direction, double radiusM)
    {
        double reach = ReachOf(dims, head.Lamp, direction);
        return new SpotlightAim(head.Lamp, direction, reach, radiusM * reach / (dims.FloorRadiusM - dims.Spotlights.LampRadiusM), reach);
    }

    private static double ReachOf(DrumDims dims, Vec3 lamp, Vec3 direction)
    {
        // |lamp + s * direction| = floor radius, across the axis.
        double a = direction.Y * direction.Y + direction.Z * direction.Z, b = lamp.Y * direction.Y + lamp.Z * direction.Z;
        double c = lamp.Y * lamp.Y + lamp.Z * lamp.Z - dims.FloorRadiusM * dims.FloorRadiusM;
        double most = dims.LengthM;
        return a > 1e-9 ? Math.Min((-b + Math.Sqrt(b * b - a * c)) / a, most) : most;
    }
}
