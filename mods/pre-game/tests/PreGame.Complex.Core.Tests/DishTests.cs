using System;

namespace MeowSci.PreGame.Complex.Core.Tests;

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
}
