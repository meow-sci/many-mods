using System;

namespace MeowSci.TheDish.Core;

/// <summary>How fast the two axes turn: top speeds and the acceleration both share, radians and seconds.</summary>
public readonly record struct DriveSpeeds(double AzimuthRate, double ZenithRate, double SecondsToSpeed)
{
    /// <summary>Quick enough to watch: half a turn in about 45 s.</summary>
    public static readonly DriveSpeeds Fun = new(4.0 * DishPointing.DegreesToRadians,
        3.0 * DishPointing.DegreesToRadians, 3.0);

    /// <summary>The real telescope: 24 degrees a minute in azimuth, 10 in zenith angle.</summary>
    public static readonly DriveSpeeds RealParkes = new(24.0 / 60.0 * DishPointing.DegreesToRadians,
        10.0 / 60.0 * DishPointing.DegreesToRadians, 5.0);
}

/// <summary>
/// The motors of one dish: turns both axes toward a target with a top speed and a soft start and stop, over any time
/// step. Below a second it integrates in short substeps; a longer step (time warp, a vessel coming back into range) is
/// covered at top speed, so a dish arrives when it would have and never overshoots.
/// </summary>
public struct DishDrive
{
    private const double Substep = 1.0 / 60.0;
    private const double LongStep = 1.0;
    private const double Arrived = 1e-6;

    public double Azimuth;
    public double Zenith;
    private double _azimuthSpeed;
    private double _zenithSpeed;

    public readonly DishAngles Angles => new(Azimuth, Zenith);

    /// <summary>Whether either axis is still turning.</summary>
    public readonly bool IsMoving => _azimuthSpeed != 0.0 || _zenithSpeed != 0.0;

    public void SnapTo(DishAngles target)
    {
        target = DishPointing.Clamp(target);
        Azimuth = target.Azimuth;
        Zenith = target.Zenith;
        _azimuthSpeed = _zenithSpeed = 0.0;
    }

    /// <summary>Turns toward <paramref name="target"/> (clamped to the mount) for <paramref name="seconds"/>.</summary>
    public void Advance(DishAngles target, double seconds, in DriveSpeeds speeds)
    {
        if (!(seconds > 0.0)) return;
        target = DishPointing.Clamp(target);
        double azimuth = DishPointing.ShortestTurn(Azimuth, target.Azimuth);
        double zenith = target.Zenith - Zenith;
        if (seconds >= LongStep)
        {
            azimuth = Cover(azimuth, ref _azimuthSpeed, speeds.AzimuthRate, seconds);
            zenith = Cover(zenith, ref _zenithSpeed, speeds.ZenithRate, seconds);
        }
        else
        {
            int steps = Math.Max(1, (int)Math.Ceiling(seconds / Substep));
            double h = seconds / steps;
            double azimuthAcceleration = speeds.AzimuthRate / speeds.SecondsToSpeed;
            double zenithAcceleration = speeds.ZenithRate / speeds.SecondsToSpeed;
            for (int i = 0; i < steps; i++)
            {
                azimuth = Step(azimuth, ref _azimuthSpeed, speeds.AzimuthRate, azimuthAcceleration, h);
                zenith = Step(zenith, ref _zenithSpeed, speeds.ZenithRate, zenithAcceleration, h);
            }
        }
        Azimuth = DishPointing.WrapTurn(target.Azimuth - azimuth);
        Zenith = Math.Clamp(target.Zenith - zenith, 0.0, DishPointing.MaxZenith);
    }

    /// <summary>One short step: accelerate to the top speed, brake so the axis stops on the target. Returns what is left.</summary>
    private static double Step(double left, ref double speed, double rate, double acceleration, double h)
    {
        double distance = Math.Abs(left);
        if (distance < Arrived && Math.Abs(speed) <= acceleration * h * 1.5)
        {
            speed = 0.0;
            return 0.0;
        }
        double wanted = Math.Sign(left) * Math.Min(rate, Math.Min(Math.Sqrt(2.0 * acceleration * distance), distance / h));
        // Braking may take a little more than the acceleration, so a target that jumps closer is not run past by much.
        bool braking = speed * wanted <= 0.0 || Math.Abs(wanted) < Math.Abs(speed);
        double change = acceleration * h * (braking ? 2.0 : 1.0);
        speed += Math.Clamp(wanted - speed, -change, change);
        double moved = speed * h;
        if (Math.Abs(left - moved) < Arrived && Math.Abs(speed) <= acceleration * h * 2.0)
        {
            speed = 0.0;
            return 0.0;
        }
        return left - moved;
    }

    /// <summary>One long step at top speed. Returns what is left.</summary>
    private static double Cover(double left, ref double speed, double rate, double seconds)
    {
        double reach = rate * seconds;
        if (Math.Abs(left) <= reach)
        {
            speed = 0.0;
            return 0.0;
        }
        speed = Math.Sign(left) * rate;
        return left - Math.Sign(left) * reach;
    }
}
