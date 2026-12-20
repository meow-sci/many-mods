using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

public enum RunState { AtVab, Rolling, Stopped, AtPad }

/// <summary>
/// The platform's motion along the rail (docs/complex/integration.md "Platform"): distance 0 in the VAB,
/// <see cref="Length"/> at the pad, trapezoidal speed and exact stops. A step of any length gives the same end, so
/// time compression works. Main thread; no allocation.
/// </summary>
public sealed class PlatformRun
{
    public PlatformRun(double length, double speed, double acceleration)
    {
        if (!(length > 0)) throw new ArgumentOutOfRangeException(nameof(length), length, "must be above 0");
        if (!(speed > 0)) throw new ArgumentOutOfRangeException(nameof(speed), speed, "must be above 0");
        if (!(acceleration > 0)) throw new ArgumentOutOfRangeException(nameof(acceleration), acceleration, "must be above 0");
        Length = length;
        MaximumSpeed = speed;
        Acceleration = acceleration;
    }

    public double Length { get; }

    public double MaximumSpeed { get; }

    public double Acceleration { get; }

    /// <summary>Rail distance from the VAB, 0 to <see cref="Length"/>.</summary>
    public double Distance { get; private set; }

    /// <summary>Signed speed in metres per second, positive toward the pad.</summary>
    public double Speed { get; private set; }

    /// <summary>Where it is going, or where it stands.</summary>
    public double Target { get; private set; }

    public RunState State =>
        Speed != 0 || Distance != Target ? RunState.Rolling
        : Distance == 0 ? RunState.AtVab
        : Distance == Length ? RunState.AtPad
        : RunState.Stopped;

    /// <summary>Rolls to <paramref name="target"/>, clamped to the rail; braking and turning first if it moves the other way.</summary>
    public void Go(double target)
    {
        if (double.IsNaN(target)) return;
        Target = Math.Clamp(target, 0, Length);
    }

    /// <summary>Brakes to a halt where it can.</summary>
    public void Stop()
    {
        double stop = Distance + Speed * Math.Abs(Speed) / (2 * Acceleration);
        Target = Math.Clamp(stop, 0, Length);
    }

    /// <summary>Stands still at <paramref name="distance"/> at once (loading a save, a launch at a location).</summary>
    public void Place(double distance)
    {
        if (double.IsNaN(distance)) return;
        Distance = Target = Math.Clamp(distance, 0, Length);
        Speed = 0;
    }

    public void Advance(double seconds)
    {
        if (!(seconds > 0)) return;
        double x = Distance, v = Speed;
        Motion.Advance(ref x, ref v, Target, MaximumSpeed, Acceleration, seconds);
        if (x <= 0 || x >= Length)
        {
            double end = x <= 0 ? 0 : Length;
            if (x != end) v = 0;            // never off the rail, whatever the rounding
            x = end;
        }
        Distance = x;
        Speed = v;
    }
}
