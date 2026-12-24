using System;

namespace MeowSci.Home2.Core;

/// <summary>
/// Rolling resistance of a ball on the drum's floor. The game has none: a floor plate is flat, its edges lie a little further
/// from the axis than its middle, and a ball would roll from one edge to the other for ever.
/// </summary>
internal static class Rolling
{
    /// <summary>
    /// The rolling friction coefficient: grass has 0.05 to 0.1. It must be over 0.0218, the slope at a plate's edge
    /// (tan 1.25 degrees), for a ball to come to rest anywhere on a plate.
    /// </summary>
    public const double DefaultCoefficient = 0.05;

    /// <summary>
    /// How much of its turning against the floor a ball loses in one solver step, rad/s. The floor's push acts a little ahead
    /// of the ball's middle, which is a torque of coefficient * weight * radius against the turning.
    /// </summary>
    /// <param name="turning">Against the drum, rad/s.</param>
    /// <param name="gravity">Spin gravity at the ball, m/s^2.</param>
    /// <param name="inertiaPerKg">Of the ball about its middle, m^2: 0.4 r^2 when solid.</param>
    public static double TurningLost(double turning, double radius, double gravity, double coefficient, double inertiaPerKg, double seconds)
    {
        double lost = coefficient * gravity * radius / inertiaPerKg * seconds;
        // Friction at the floor makes the whole ball follow its turning: this much stops both and no more.
        double all = turning * (inertiaPerKg + radius * radius) / inertiaPerKg;
        return Math.Min(lost, all);
    }

    /// <summary>What a rolling ball is slowed by, m/s^2.</summary>
    public static double Slowing(double radius, double gravity, double coefficient, double inertiaPerKg)
        => coefficient * gravity * radius * radius / (inertiaPerKg + radius * radius);
}
