using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class PlatformRunTests
{
    private static PlatformRun NewRun()
    {
        var layout = ModFiles.Layout;
        return new PlatformRun(new RailPath(layout).Length, layout.Platform.Speed, layout.Platform.Acceleration);
    }

    public static void One_long_step_equals_many_short_ones()
    {
        var once = NewRun();
        var often = NewRun();
        once.Go(once.Length);
        often.Go(often.Length);
        once.Advance(400);
        for (int i = 0; i < 24_000; i++) often.Advance(1.0 / 60);
        Check.Near(once.Distance, often.Distance, 1e-3, "distance after 400 s");
        Check.Equal(RunState.AtPad, once.State, "one step");
        Check.Equal(RunState.AtPad, often.State, "many steps");

        // Part way, with a reversal in between: checkpoints compared at uneven long steps.
        var a = NewRun();
        var b = NewRun();
        a.Go(200);
        b.Go(200);
        double time = 0;
        foreach (double step in new[] { 7.77, 13.1, 0.4, 61.3, 22.0 })
        {
            a.Advance(step);
            int n = (int)Math.Round(step * 600);
            for (int i = 0; i < n; i++) b.Advance(step / n);
            time += step;
            Check.Near(a.Distance, b.Distance, 1e-3, $"distance at {time:F2} s");
            Check.Near(a.Speed, b.Speed, 1e-6, $"speed at {time:F2} s");
            if (time > 20 && time < 21.5)
            {
                a.Go(10);
                b.Go(10);
            }
        }
    }

    public static void Arrives_exactly_and_within_three_minutes_or_so()
    {
        var run = NewRun();
        Check.Equal(RunState.AtVab, run.State, "a new run stands in the VAB");
        run.Go(run.Length);
        Check.Equal(RunState.Rolling, run.State, "rolling once sent");
        double t = 0;
        while (run.State == RunState.Rolling && t < 1000)
        {
            run.Advance(0.25);
            t += 0.25;
        }
        Check.Equal(RunState.AtPad, run.State, "at the pad");
        Check.Equal(run.Length, run.Distance, "exactly at the pad");
        Check.Equal(0.0, run.Speed, "standing");
        double expected = run.Length / run.MaximumSpeed + run.MaximumSpeed / run.Acceleration;
        Check.That(t >= expected - 0.25 && t <= expected + 0.25, $"rollout takes {t} s, expected about {expected:F1} s");
        Check.That(t > 150 && t < 210, $"about three minutes: {t} s");
        run.Go(0);
        run.Advance(1e6);
        Check.Equal(RunState.AtVab, run.State, "back in the VAB in one huge step");
        Check.Equal(0.0, run.Distance, "exactly in the VAB");
    }

    public static void Speed_and_acceleration_stay_within_limits()
    {
        var run = NewRun();
        run.Go(run.Length);
        double dt = 1.0 / 60, previous = 0;
        for (int i = 0; i < 60 * 300; i++)
        {
            if (i == 60 * 40) run.Go(30);
            if (i == 60 * 90) run.Stop();
            if (i == 60 * 120) run.Go(run.Length);
            run.Advance(dt);
            Check.That(Math.Abs(run.Speed) <= run.MaximumSpeed + 1e-9, $"speed {run.Speed} at step {i}");
            Check.That(Math.Abs(run.Speed - previous) <= run.Acceleration * dt + 1e-9, $"acceleration at step {i}");
            Check.That(run.Distance >= 0 && run.Distance <= run.Length, $"distance {run.Distance} stays on the rail at step {i}");
            previous = run.Speed;
        }
    }

    public static void Reversal_while_rolling_brakes_then_returns()
    {
        var run = NewRun();
        run.Go(run.Length);
        run.Advance(60);
        Check.Near(run.MaximumSpeed, run.Speed, 1e-9, "full speed after a minute");
        double at = run.Distance;
        run.Go(0);
        Check.Equal(RunState.Rolling, run.State, "still rolling");
        double farthest = at;
        for (int i = 0; i < 60 * 400 && run.State == RunState.Rolling; i++)
        {
            run.Advance(1.0 / 60);
            farthest = Math.Max(farthest, run.Distance);
        }
        double braking = run.MaximumSpeed * run.MaximumSpeed / (2 * run.Acceleration);
        Check.Near(at + braking, farthest, 1e-3, "brakes over its braking distance, then turns");
        Check.Equal(RunState.AtVab, run.State, "back in the VAB");
        Check.Equal(0.0, run.Distance, "exactly");
    }

    public static void Stop_brakes_to_a_halt_and_go_resumes()
    {
        var run = NewRun();
        run.Go(run.Length);
        run.Advance(30);
        double at = run.Distance, speed = run.Speed;
        run.Stop();
        Check.Equal(RunState.Rolling, run.State, "braking is still rolling");
        run.Advance(speed / run.Acceleration + 1);
        Check.Equal(RunState.Stopped, run.State, "stopped on the way");
        Check.Equal(0.0, run.Speed, "standing");
        Check.Near(at + speed * speed / (2 * run.Acceleration), run.Distance, 1e-9, "stops over its braking distance");
        run.Stop();
        Check.Equal(RunState.Stopped, run.State, "stop when stopped changes nothing");
        run.Go(run.Length);
        run.Advance(400);
        Check.Equal(RunState.AtPad, run.State, "goes on to the pad");
    }

    public static void Place_and_targets_out_of_range()
    {
        var run = NewRun();
        run.Place(100);
        Check.Equal(RunState.Stopped, run.State, "placed half way");
        Check.Equal(100.0, run.Distance, "placed distance");
        Check.Equal(100.0, run.Target, "target is where it stands");
        run.Place(run.Length);
        Check.Equal(RunState.AtPad, run.State, "placed at the pad");
        run.Go(-50);
        Check.Equal(0.0, run.Target, "a target before the VAB is the VAB");
        run.Go(run.Length + 50);
        Check.Equal(run.Length, run.Target, "a target beyond the pad is the pad");
        Check.Equal(RunState.AtPad, run.State, "already there");
        run.Place(double.NaN);
        Check.Equal(run.Length, run.Distance, "NaN is ignored");
        run.Advance(-5);
        run.Advance(double.NaN);
        Check.Equal(run.Length, run.Distance, "negative and NaN steps change nothing");
    }
}
