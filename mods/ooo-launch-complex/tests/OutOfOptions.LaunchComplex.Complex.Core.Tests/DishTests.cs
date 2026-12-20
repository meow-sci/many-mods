using System;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core.Tests;

internal static class DishTests
{
    public static void Azimuth_goes_the_short_way()
    {
        var dish = new DishMotion { Azimuth = 350 };
        dish.Aim(10, 0);
        for (int i = 0; i < 60 * 60 && dish.IsMoving; i++)
        {
            dish.Advance(1.0 / 60);
            Check.That(dish.Azimuth >= 350 || dish.Azimuth <= 10 + 1e-9, $"azimuth {dish.Azimuth} is on the short way");
            Check.That(dish.Azimuth >= 0 && dish.Azimuth < 360, $"azimuth {dish.Azimuth} within 0 to 360");
        }
        Check.Near(10, dish.Azimuth, 1e-9, "arrived");
        Check.That(!dish.IsMoving, "standing");

        dish.Aim(190, 0);
        dish.Advance(1);
        Check.That(dish.Azimuth > 10, "180 degrees and a bit: the short way is up");
        dish.Aim(-90, 0);
        dish.Advance(1e4);
        Check.Near(270, dish.Azimuth, 1e-9, "-90 is 270");
    }

    public static void Zenith_stays_within_0_and_60()
    {
        var dish = new DishMotion();
        dish.Aim(0, 80);
        Check.Near(DishMotion.MaximumZenith, dish.TargetZenith, 0, "80 is 60");
        for (int i = 0; i < 60 * 300; i++)
        {
            if (i == 60 * 50) dish.Aim(0, -20);
            if (i == 60 * 100) dish.Aim(0, 60);
            if (i == 60 * 140) dish.Aim(0, 59.5);
            dish.Advance(1.0 / 60);
            Check.That(dish.Zenith >= 0 && dish.Zenith <= 60, $"zenith {dish.Zenith} at step {i}");
        }
        Check.Near(59.5, dish.Zenith, 1e-9, "arrived");
    }

    public static void One_long_step_equals_many_short_ones()
    {
        var once = new DishMotion();
        var often = new DishMotion();
        once.Aim(200, 45);
        often.Aim(200, 45);
        once.Advance(30);
        for (int i = 0; i < 1800; i++) often.Advance(1.0 / 60);
        Check.Near(once.Azimuth, often.Azimuth, 1e-6, "azimuth");
        Check.Near(once.Zenith, often.Zenith, 1e-6, "zenith");
        once.Advance(1000);
        Check.Near(200, once.Azimuth, 0, "exact azimuth");
        Check.Near(45, once.Zenith, 0, "exact zenith");
    }

    public static void Tracking_reports_the_real_target_and_travel_limit()
    {
        Check.That(DishSight.TryFromOffset(100, 0, -20, 0, out var below), "direction below horizon");
        Check.Near(90, below.Azimuth, 1e-9, "east");
        Check.That(below.BelowHorizon && below.OutOfTravel && below.Altitude < 0, "below horizon is not reachable");
        Check.Near(DishMotion.MinimumAltitude, below.ReachableAltitude, 0, "limited achievable angle");
        Check.That(DishSight.TryFromOffset(-100, 0, 20, 0, out var low), "low positive altitude");
        Check.Near(270, low.Azimuth, 1e-9, "west");
        Check.That(!low.BelowHorizon && low.OutOfTravel, "above horizon, outside travel");
        Check.That(!low.Acquired(low.Azimuth, low.ReachableAltitude), "never acquired at the limit");
        Check.That(DishSight.TryFromOffset(0, 100, 100, 0, out var high), "north and above");
        Check.Near(45, high.Altitude, 1e-9, "true altitude");
        Check.That(!high.OutOfTravel, "reachable");
        Check.That(!DishSight.TryFromOffset(0, 0, 0, 0, out _), "undefined direction");
        Check.That(!DishSight.TryFromOffset(double.NaN, 1, 2, 0, out _), "nonfinite direction");
    }

    public static void Tracking_acquires_only_within_the_real_boresight_tolerance()
    {
        var sight = new DishSight(359.9, 60);
        Check.That(sight.Acquired(0.1, 60), "short angular error across north");
        Check.That(!sight.Acquired(0.1, 61), "still slewing in altitude");
        Check.That(DishSight.TryFromOffset(0, 0, 100, 135, out var overhead), "overhead target");
        Check.Near(135, overhead.Azimuth, 0, "avoid an unnecessary azimuth turn");
        Check.That(overhead.Acquired(270, 90), "azimuth does not change the zenith boresight");
        var motion = new DishMotion();
        motion.Aim(sight.Azimuth, 90 - sight.ReachableAltitude);
        Check.That(!sight.Acquired(motion.Azimuth, motion.Altitude), "motion not arrived yet");
        motion.Advance(1000);
        Check.That(sight.Acquired(motion.Azimuth, motion.Altitude), "acquired after motion");
    }
}
