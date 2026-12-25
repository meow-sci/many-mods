using System;
using System.Collections.Generic;
using System.Linq;

namespace MeowSci.Home2.Core;

/// <summary>
/// Takes the wobble out of a drum with the weights on its spokes. Those of end A move out where those of end B move in, which leaves the
/// centre of mass alone and tilts the axis the drum would like to turn about. Kept a quarter turn from the wobble, that tilt eats it up.
/// </summary>
/// <remarks>
/// The drum is longer than it is wide, so anything loose or bending inside would make a wobble grow: only something that is driven can take it
/// out. Nothing here depends on which way the drum turns.
/// <para>
/// With a load on one side there is a floor to that. The game then takes any wobble under <see cref="StillAngle"/>, 0.42 m at the ends, for none:
/// the drum turns steadily about an axis beside its own, and a small tilt changes nothing. So a tilt just above that is set up instead, to one side,
/// such that the axis goes round it on an arc that leads through the drum's own, and is taken away as it gets there.
/// </para>
/// </remarks>
internal sealed class WobbleDamper
{
    /// <summary>More than this ends no sooner and keeps the weights running.</summary>
    public const double Gain = 0.7;

    /// <summary>How much of the weights' speed it uses, so that they keep up with the wobble as it goes round.</summary>
    public const double SlewShare = 0.8;

    /// <summary>It starts and stops at these, metres at the drum's ends; with a load on one side at the last, which one arc can hit.</summary>
    public const double OnM = 0.002, OffM = 0.0005, ArcM = 0.02;

    /// <summary>In longer frames the weights cannot follow, and it waits.</summary>
    public const double MaxFrameSeconds = 4.0;

    /// <summary>The game's rules (<c>VehiclePropertiesEx.SolvePrincipalAxes</c>, <c>PhysicsBubble.SolveEulerPoinsotAsymmetric</c>).</summary>
    private const double SameMoments = 1e-6, SteadyShare = 1e-6;

    /// <summary>An arc's tilt against the angle where the game stops; up to what wobble it goes by an arc, against the same.</summary>
    private const double ArcTilt = 1.04, ArcBelow = 1.6;

    private bool _isOnArc, _isEnding;
    private (double Y, double Z) _tilt;

    /// <summary>How far the ends' middles go beside the axis the drum turns about on average, metres.</summary>
    public double SwayM { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>What to add to the weights' targets, metres.</summary>
    /// <param name="inertia">Of the whole craft in the drum's axes, as <paramref name="rates"/>.</param>
    /// <param name="off">How far each weight is from its target now.</param>
    /// <param name="isSettled">Whether the weights are where they were last sent.</param>
    public double[] Advance(IReadOnlyList<WeightRod> rods, double slewMps, in Moments inertia, Vec3 rates, double halfLengthM, IReadOnlyList<double> off, bool isSettled, double seconds, bool isOn)
    {
        double along = inertia.XX, across = (inertia.YY + inertia.ZZ) / 2.0, way = rates.X < 0.0 ? -1.0 : 1.0;
        var wobble = Measure(inertia.Apply(rates), rates, along, across);
        (double Y, double Z) tilted = TiltOf(rods, off, along, across);
        // Where the axis is beside the one it would turn about steadily with the weights on their targets.
        double y = way * wobble.Y + tilted.Y, z = way * wobble.Z + tilted.Z, angle = Math.Sqrt(y * y + z * z);
        SwayM = angle * halfLengthM;
        double still = StillAngle(along, across), round = Math.Abs(rates.X) * Math.Abs(1.0 - along / across);
        bool isLopsided = IsLopsided(inertia);
        if (_isEnding && (isSettled || !isLopsided)) _isEnding = false;
        if (!isOn || !(seconds is > 0.0 and <= MaxFrameSeconds) || !(round > 0.0) || !(angle > 0.0)) return Rest(rods, ends: _isOnArc);
        if (_isEnding) return new double[rods.Count];

        if (_isOnArc || (isLopsided && angle < ArcBelow * still))
        {
            double size = Math.Max(ArcTilt * still, 0.75 * angle), speed = round * size, tiltPerSecond = slewMps / Largest(Offsets(rods, ProductOf((size, 0.0), along, across))) * size;
            // Until the tilt is too small to move anything it still does, and what is decided here is done a frame later.
            double ahead = speed * ((size - still) / tiltPerSecond + seconds);
            if (!_isOnArc && (!isSettled && !IsActive || SwayM < ArcM)) return Rest(rods, ends: false);
            if (speed * seconds * halfLengthM > ArcM || angle <= ahead) return Rest(rods, ends: true);
            // Close by, the direction to it is no longer worth following.
            if (!_isOnArc || angle > 0.25 * still)
            {
                double side = way * Math.Sqrt(Math.Max(size * size - angle * angle / 4.0, 0.0)) / angle;
                _tilt = (y / 2.0 - side * z, z / 2.0 + side * y);
            }
            (_isOnArc, IsActive) = (true, true);
            return Offsets(rods, ProductOf(_tilt, along, across));
        }
        IsActive = SwayM > (IsActive ? OffM : OnM);
        return IsActive ? Offsets(rods, Command(wobble, along, across, MaxProduct(rods, slewMps, rates.X, along, across))) : new double[rods.Count];
    }

    private double[] Rest(IReadOnlyList<WeightRod> rods, bool ends)
    {
        _isEnding |= ends;
        _isOnArc = IsActive = false;
        return new double[rods.Count];
    }

    /// <summary>The angle between axis and angular momentum under which the game takes a drum with a load on one side to turn steadily, rad.</summary>
    public static double StillAngle(double along, double across) => Math.Sqrt(SteadyShare * across / along);

    /// <summary>Whether the two moments across the drum's axis differ enough for the game to treat them as different.</summary>
    public static bool IsLopsided(in Moments inertia)
    {
        double half = (inertia.YY - inertia.ZZ) / 2.0, apart = 2.0 * Math.Sqrt(half * half + inertia.ZY * inertia.ZY);
        return apart > SameMoments * ((inertia.YY + inertia.ZZ + apart) / 2.0);
    }

    /// <summary>The products of inertia that tilt the axis the drum would like to turn about by so much, and the other way round.</summary>
    private static (double YX, double ZX) ProductOf((double Y, double Z) tilt, double along, double across) => ((along - across) * tilt.Y, (along - across) * tilt.Z);

    private static (double Y, double Z) TiltOf(IReadOnlyList<WeightRod> rods, IReadOnlyList<double> off, double along, double across)
    {
        double yx = 0.0, zx = 0.0;
        for (int i = 0; i < rods.Count; i++)
        {
            if (rods[i].IsAlongAxis) continue;
            double moment = -rods[i].MassKg * rods[i].X * off[i], a = rods[i].AngleDeg * Math.PI / 180.0;
            (yx, zx) = (yx + moment * Math.Cos(a), zx + moment * Math.Sin(a));
        }
        return (yx / (along - across), zx / (along - across));
    }

    private static double Largest(double[] offsets) => offsets.Max(Math.Abs);

    /// <summary>The angle between the axis the drum would like to turn about and its angular momentum, in the drum's Y and Z, rad.</summary>
    /// <param name="along">The inertia about the drum's axis, and <paramref name="across"/> the mean of the two others.</param>
    public static (double Y, double Z) Measure(Vec3 momentum, Vec3 rates, double along, double across)
    {
        double l = momentum.Length, w = rates.Length;
        if (!(l > 0.0) || !(w > 0.0)) return (0.0, 0.0);
        double scale = across / (across - along);
        return (scale * (momentum.Y / l - rates.Y / w), scale * (momentum.Z / l - rates.Z / w));
    }

    /// <summary>The products of inertia to add, kg m^2.</summary>
    public static (double YX, double ZX) Command((double Y, double Z) wobble, double along, double across, double most)
    {
        double yx = Gain * (across - along) * wobble.Z, zx = -Gain * (across - along) * wobble.Y, size = Math.Sqrt(yx * yx + zx * zx);
        double share = size > most ? most / size : 1.0;
        return (share * yx, share * zx);
    }

    /// <summary>The largest product the weights can still turn round as fast as the wobble goes round in the drum's axes.</summary>
    /// <param name="spin">Rad/s, either way.</param>
    public static double MaxProduct(IReadOnlyList<WeightRod> rods, double slewMps, double spin, double along, double across)
    {
        double round = Math.Abs(spin * (along / across - 1.0)), most = rods.Where(r => !r.IsAlongAxis).Max(r => r.MassKg * Math.Abs(r.X));
        return round > 0.0 ? SlewShare * slewMps / round * Reach(rods) / (2.0 * most) : 0.0;
    }

    /// <summary>How far each weight has to be from its place for that, metres. Weights along the wall stay.</summary>
    public static double[] Offsets(IReadOnlyList<WeightRod> rods, (double YX, double ZX) product)
    {
        double reach = Reach(rods);
        return rods.Select(r => r.IsAlongAxis ? 0.0
            // A product of inertia is minus the sum of m x y.
            : -2.0 * r.MassKg * r.X * (product.YX * Math.Cos(r.AngleDeg * Math.PI / 180.0) + product.ZX * Math.Sin(r.AngleDeg * Math.PI / 180.0)) / reach).ToArray();
    }

    private static double Reach(IReadOnlyList<WeightRod> rods) => rods.Where(r => !r.IsAlongAxis).Sum(r => r.MassKg * r.X * r.MassKg * r.X);
}
