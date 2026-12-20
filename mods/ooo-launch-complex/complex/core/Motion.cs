using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>
/// Trapezoidal motion along one axis toward a target, integrated in closed form phase by phase (speed up, cruise,
/// brake; brake first when moving away), so a step of any length lands where many short steps land and the target is
/// reached exactly. A target that cannot be braked for in time is overshot and approached again, as a train would.
/// </summary>
internal static class Motion
{
    private const double Tolerance = 1e-7;      // metres or degrees: braking distances this close to the gap end exactly on it
    private const int MaximumPhases = 16;

    /// <summary>Moves <paramref name="x"/> and <paramref name="v"/> on by <paramref name="seconds"/>; true when standing on the target.</summary>
    public static bool Advance(ref double x, ref double v, double target, double maximumSpeed, double acceleration, double seconds)
    {
        for (int phase = 0; phase < MaximumPhases; phase++)
        {
            double gap = target - x;
            double distance = Math.Abs(gap);
            if (distance <= Tolerance && Math.Abs(v) <= Tolerance * acceleration)
            {
                x = target;
                v = 0;
                return true;
            }
            if (!(seconds > 0)) return false;

            double direction = gap > 0 ? 1 : gap < 0 ? -1 : -Math.Sign(v);
            double toward = v * direction;              // speed toward the target; negative while moving away
            double push;                                // acceleration toward the target
            double peak = 0;
            double duration;
            Ends end;
            if (toward < 0)
            {
                push = acceleration;
                duration = -toward / acceleration;
                end = Ends.Halt;
            }
            else
            {
                double braking = toward * toward / (2 * acceleration);
                if (braking >= distance - Tolerance)
                {
                    if (braking <= distance + Tolerance && toward > 0 && distance > 0)
                    {
                        // Brake onto the target exactly: the deceleration differs from the nominal one by the tolerance at most.
                        push = -toward * toward / (2 * distance);
                        duration = 2 * distance / toward;
                        end = Ends.Arrive;
                    }
                    else
                    {
                        push = -acceleration;
                        duration = toward / acceleration;
                        end = Ends.Halt;
                    }
                }
                else if (toward < maximumSpeed - Tolerance * acceleration)
                {
                    double meet = Math.Sqrt(toward * toward + acceleration * (distance - braking));   // speed where braking must begin
                    double top = Math.Min(meet, maximumSpeed);
                    push = acceleration;
                    duration = (top - toward) / acceleration;
                    end = top == maximumSpeed ? Ends.Cruise : Ends.Peak;
                    peak = top;
                }
                else
                {
                    v = maximumSpeed * direction;
                    toward = maximumSpeed;
                    push = 0;
                    duration = (distance - maximumSpeed * maximumSpeed / (2 * acceleration)) / maximumSpeed;
                    end = Ends.BrakingPoint;
                }
            }

            double t = Math.Min(seconds, Math.Max(duration, 0));
            x += (v + 0.5 * push * direction * t) * t;
            v += push * direction * t;
            seconds -= t;
            if (t < duration) return false;
            switch (end)
            {
                case Ends.Arrive:
                    x = target;
                    v = 0;
                    break;
                case Ends.Halt:
                    v = 0;
                    break;
                case Ends.Cruise:
                    v = maximumSpeed * direction;
                    break;
                case Ends.Peak:
                    v = peak * direction;
                    break;
            }
        }
        return Math.Abs(target - x) <= Tolerance && v == 0;
    }

    private enum Ends { Arrive, Halt, Cruise, Peak, BrakingPoint }
}
