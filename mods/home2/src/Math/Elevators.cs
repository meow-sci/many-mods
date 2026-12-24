using System;

namespace MeowSci.Home2.Core;

/// <summary>One of the elevators' cabins: its spoke's angle, and the side of the spoke's middle it runs on.</summary>
/// <param name="Side">+1 or -1, along the growing angle.</param>
internal readonly record struct ElevatorCabin(int Index, int Spoke, int Side, double AngleDeg)
{
    /// <summary>Eight: two at each spoke, in the order of the drum's sub-parts.</summary>
    public static ElevatorCabin[] All(DrumDims dims)
    {
        var all = new ElevatorCabin[2 * dims.SpokeCount];
        for (int i = 0; i < all.Length; i++)
            all[i] = new ElevatorCabin(i, i / 2 + 1, i % 2 == 0 ? -1 : 1, dims.SpokePhaseDeg + i / 2 * 360.0 / dims.SpokeCount);
        return all;
    }

    public string Name => $"{Spoke}{(Side < 0 ? "a" : "b")}";
}

/// <summary>
/// A place in a cabin, from the corner where its two floors meet: <paramref name="Out"/> of the drum's end, <paramref name="In"/> towards the
/// axis and <paramref name="Along"/> the growing angle from the spoke's middle, m.
/// </summary>
internal readonly record struct CabinPoint(double Out, double In, double Along)
{
    public static CabinPoint Of(DrumDims dims, Vec3 inDrum, double angleDeg, double cornerM)
    {
        double a = angleDeg * Math.PI / 180.0;
        return new CabinPoint(-dims.SpokeOuterX - inDrum.X, cornerM - (inDrum.Y * Math.Cos(a) + inDrum.Z * Math.Sin(a)),
            inDrum.Z * Math.Cos(a) - inDrum.Y * Math.Sin(a));
    }

    public Vec3 InDrum(DrumDims dims, double angleDeg, double cornerM)
    {
        double a = angleDeg * Math.PI / 180.0, r = cornerM - In;
        return new Vec3(-dims.SpokeOuterX - Out, r * Math.Cos(a) - Along * Math.Sin(a), r * Math.Sin(a) + Along * Math.Cos(a));
    }
}

/// <summary>The ladders on a cabin's wall to the spoke: who rides along holds on to one.</summary>
internal static class CabinLadders
{
    public const int PerCabin = 3;

    /// <summary>From the cabin's wall to the rungs, m, and from the cabin's floor to the lowest one and between two (assets/Home2.xml).</summary>
    private const double FirstRungM = 0.4, RungM = 0.3;

    /// <summary>A little off the wall's edge at the drum's end, then side by side, m.</summary>
    private const double FirstOutM = 0.5, ApartM = 0.75;

    /// <summary>The foot of a ladder on its wall.</summary>
    public static CabinPoint Foot(ElevatorSystem system, int ladder, int side) => new(FirstOutM + ladder * ApartM, 0.0, side * system.NearM);

    /// <summary>The place on a ladder beside someone whose middle is this high over the floor, counted in rungs.</summary>
    public static double RungAt(double heightM) => Math.Max((heightM - FirstRungM) / RungM, 0.0);

    /// <summary>Whether a body's middle is in the cabin.</summary>
    public static bool IsInside(ElevatorSystem system, CabinPoint at, int side)
        => at.Out > 0.0 && at.Out < system.DepthM && at.In > 0.0 && at.In < system.HeightM
           && side * at.Along > system.NearM && side * at.Along < system.FarM;
}
