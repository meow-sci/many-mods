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

/// <summary>
/// How riders are taken along. At the drum's floor "down" is away from the axis; on the deck, where the boots hold them, it is into the
/// drum's end. So on the last metres to the hub a rider is turned over from the one floor of the cabin to the other.
/// </summary>
internal static class ElevatorRide
{
    /// <summary>The cabin turns its riders over this much of its way before the top, m.</summary>
    private const double TurnOverM = 12.0;

    /// <summary>0 on the floor square to the radius, 1 on the one level with the deck.</summary>
    public static double Turned(ElevatorSystem system, double cornerM)
    {
        double share = Math.Clamp((system.TopRadiusM + TurnOverM - cornerM) / TurnOverM, 0.0, 1.0);
        return share * share * (3.0 - 2.0 * share);
    }

    /// <summary>Where one that stands at a place on the first floor is when it has been turned this far: as deep on the other as it was on this.</summary>
    public static CabinPoint Shift(CabinPoint standing, double turned)
    {
        double from = Math.Atan2(standing.In, standing.Out), to = Math.PI / 2.0 - from, far = Math.Sqrt(standing.In * standing.In + standing.Out * standing.Out);
        double at = from + turned * (to - from);
        return standing with { Out = far * Math.Cos(at), In = far * Math.Sin(at) };
    }

    /// <summary>The other way round: where it stands on the first floor when it was found at a place, turned this far.</summary>
    public static CabinPoint Unshift(CabinPoint found, double turned)
    {
        double at = Math.Atan2(found.In, found.Out), far = Math.Sqrt(found.In * found.In + found.Out * found.Out);
        // at = from + turned (pi/2 - 2 from); halfway over every place comes to lie on the diagonal.
        double left = 1.0 - 2.0 * turned;
        double from = Math.Abs(left) < 1e-3 ? Math.PI / 4.0 : Math.Clamp((at - turned * Math.PI / 2.0) / left, 0.0, Math.PI / 2.0);
        return found with { Out = far * Math.Cos(from), In = far * Math.Sin(from) };
    }

    /// <summary>Whether a body's middle is in the cabin.</summary>
    public static bool IsInside(ElevatorSystem system, CabinPoint at, int side)
        => at.Out > 0.0 && at.Out < system.DepthM && at.In > 0.0 && at.In < system.HeightM
           && side * at.Along > system.NearM && side * at.Along < system.FarM;
}
