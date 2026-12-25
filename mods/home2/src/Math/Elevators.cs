using System;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>One of the elevators' cabins. What it is asked and answers is in the drum's frame; its angle and its <see cref="CabinPoint"/>s are in that of its end.</summary>
/// <param name="Slot">Among all of a drum's, end A's first, and <paramref name="Index"/> at its end, both from 0.</param>
/// <param name="AngleDeg">Of its spoke.</param>
/// <param name="Side">Of the spoke's middle that it runs on: +1 or -1, along the growing angle.</param>
internal readonly record struct ElevatorCabin(int Slot, int Index, int Spoke, int Side, double AngleDeg, DrumEnd End)
{
    /// <summary>Both ends', by <see cref="Slot"/>: two at each spoke, in the order of the drum's sub-parts.</summary>
    public static ElevatorCabin[] All(DrumDims dims)
    {
        int perEnd = 2 * dims.SpokeCount;
        return [.. DrumEnd.Both(dims).SelectMany((end, e) => Enumerable.Range(0, perEnd)
            .Select(i => new ElevatorCabin(e * perEnd + i, i, i / 2 + 1, i % 2 == 0 ? -1 : 1, dims.SpokePhaseDeg + i / 2 * 360.0 / dims.SpokeCount, end)))];
    }

    public int Number => Index + 1;

    /// <summary>As on its walls and in the window, "3B".</summary>
    public string Name => $"{Number}{End.Letter}";

    /// <summary>Whether a place is where a cabin goes by, from the floor to the hub.</summary>
    public static bool IsInShaft(DrumDims dims, Vec3 at)
    {
        ElevatorSystem lift = dims.Elevators;
        double depth = Math.Abs(at.X) - lift.CabinX;
        if (depth < 0.0 || depth > lift.DepthM) return false;
        Cylindrical place = DrumFrame.ToCylindrical(at);
        double off = Math.Abs(place.Radius * Math.Sin(Math.IEEERemainder(place.Angle - dims.SpokePhaseDeg * Math.PI / 180.0, 2.0 * Math.PI / dims.SpokeCount)));
        return off > lift.NearM && off < lift.FarM && place.Radius > lift.TopRadiusM - lift.HeightM;
    }

    /// <summary>A cabin's own axes in the drum's frame: across the end, up to the axis, and from the spoke to the open side.</summary>
    /// <remarks>Its boxes are alike at both ends of the first, so one shape does for both sides of a spoke.</remarks>
    public (Vec3 Across, Vec3 Up, Vec3 Away) Axes
    {
        get
        {
            double a = AngleDeg * Math.PI / 180.0;
            Vec3 up = new(0, -Math.Cos(a), -Math.Sin(a)), away = new(0, -Side * Math.Sin(a), Side * Math.Cos(a));
            return (End.Turn(Vec3.Cross(up, away)), End.Turn(up), End.Turn(away));
        }
    }

    /// <summary>The middle of a cabin's room, in the drum's frame.</summary>
    public Vec3 Middle(DrumDims dims, double cornerM)
        => End.Turn(new CabinPoint(dims.Elevators.DepthM / 2.0, dims.Elevators.HeightM / 2.0, Side * dims.Elevators.MiddleM).InEnd(dims, AngleDeg, cornerM));

    /// <summary>A place in the drum's frame as the cabin has it.</summary>
    public CabinPoint PointOf(DrumDims dims, Vec3 inDrum, double cornerM) => CabinPoint.Of(dims, End.Turn(inDrum), AngleDeg, cornerM);

    /// <summary>How far a place is from the outside of a cabin, m; 0 in it.</summary>
    public double Away(DrumDims dims, Vec3 inDrum, double cornerM)
    {
        ElevatorSystem lift = dims.Elevators;
        CabinPoint at = PointOf(dims, inDrum, cornerM);
        double x = Past(at.Out, 0.0, lift.DepthM), y = Past(at.In, 0.0, lift.HeightM), z = Past(Side * at.Along, lift.NearM, lift.FarM);
        return Math.Sqrt(x * x + y * y + z * z);

        static double Past(double value, double low, double high) => Math.Max(Math.Max(low - value, value - high), 0.0);
    }
}

/// <summary>One of the plates a cabin is made of, in <see cref="ElevatorCabin.Axes"/> from its middle: what the model shows is what things meet.</summary>
/// <param name="LeanRad">Turned by this about the first axis: its far end is lower.</param>
internal readonly record struct CabinPlate(Vec3 Centre, Vec3 Size, double LeanRad = 0.0)
{
    /// <summary>Floor, roof, the two walls across the axis, the one at the spoke, and the sill in front of the open side, which is away from the spoke.</summary>
    public static CabinPlate[] All(ElevatorSystem lift)
    {
        double deep = lift.DepthM, high = lift.HeightM, wide = lift.WidthM, wall = lift.WallM;
        double fall = wall - lift.SillEndM, lean = Math.Atan2(fall, lift.SillM), half = lift.SillThickM / 2.0;
        return
        [
            new(new Vec3(0, (wall - high) / 2.0, 0), new Vec3(deep, wall, wide)),
            new(new Vec3(0, (high - wall) / 2.0, 0), new Vec3(deep, wall, wide)),
            new(new Vec3((wall - deep) / 2.0, 0, 0), new Vec3(wall, high, wide)),
            new(new Vec3((deep - wall) / 2.0, 0, 0), new Vec3(wall, high, wide)),
            new(new Vec3(0, 0, (wall - wide) / 2.0), new Vec3(deep, high, wall)),
            new(new Vec3(0, wall - (high + fall) / 2.0 - half * Math.Cos(lean), (wide + lift.SillM) / 2.0 - half * Math.Sin(lean)),
                new Vec3(deep, lift.SillThickM, Math.Sqrt(fall * fall + lift.SillM * lift.SillM)), lean),
        ];
    }
}

/// <summary>
/// A place in a cabin, from the edge where the outsides of its floor and its inner wall meet: <paramref name="Out"/> towards the end, <paramref name="In"/> towards the
/// axis and <paramref name="Along"/> the growing angle from the spoke's middle, m. In the frame of its end.
/// </summary>
internal readonly record struct CabinPoint(double Out, double In, double Along)
{
    public static CabinPoint Of(DrumDims dims, Vec3 inEnd, double angleDeg, double cornerM)
    {
        double a = angleDeg * Math.PI / 180.0;
        return new CabinPoint(-dims.Elevators.CabinX - inEnd.X, cornerM - (inEnd.Y * Math.Cos(a) + inEnd.Z * Math.Sin(a)),
            inEnd.Z * Math.Cos(a) - inEnd.Y * Math.Sin(a));
    }

    public Vec3 InEnd(DrumDims dims, double angleDeg, double cornerM)
    {
        double a = angleDeg * Math.PI / 180.0, r = cornerM - In;
        return new Vec3(-dims.Elevators.CabinX - Out, r * Math.Cos(a) - Along * Math.Sin(a), r * Math.Sin(a) + Along * Math.Cos(a));
    }
}

/// <summary>Where an elevator goes.</summary>
internal enum ElevatorStop { Drum, Hub }

/// <summary>The ladders on a cabin's wall to the spoke, for whoever wants to hold on.</summary>
internal static class CabinLadders
{
    public const int PerCabin = 3;

    /// <summary>A little off the inner wall, then side by side, m.</summary>
    private const double FirstOutM = 0.5, ApartM = 0.75;

    /// <summary>The foot of a ladder on its wall.</summary>
    public static CabinPoint Foot(ElevatorSystem system, int ladder, int side) => new(FirstOutM + ladder * ApartM, 0.0, side * (system.NearM + system.WallM));

    /// <summary>Whether a body's middle is in the cabin.</summary>
    public static bool IsInside(ElevatorSystem system, CabinPoint at, int side)
        => at.Out > 0.0 && at.Out < system.DepthM && at.In > 0.0 && at.In < system.HeightM
           && side * at.Along > system.NearM && side * at.Along < system.FarM;
}
