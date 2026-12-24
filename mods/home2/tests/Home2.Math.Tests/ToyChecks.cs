using System;
using System.IO;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>Checks of the pop-up, the rolling resistance and the places beside a kitten.</summary>
internal static class ToyChecks
{
    private const double R = 223.7;
    private static readonly DrumDims Dims = DrumDims.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-dims.json")));
    private static readonly double Omega = DrumDims.RpmToOmega(2.0);

    public static readonly (string Name, Action Run)[] All =
    [
        ("a push for a height gets there, whatever the sideways speed", Heights),
        ("time and landing of a straight push follow the chord", Landing),
        ("a small hop is the one of ordinary gravity", SmallHop),
        ("the flight seen from the drum obeys centrifugal and Coriolis acceleration", RotatingFrame),
        ("a straight push lands without slip, a sideways one with it", Slips),
        ("a floor further out takes longer to reach", LowerFloor),
        ("a height out of reach or a body that does not go round is refused", Refuses),
        ("a push says what its landing breaks, by the speed and not the height", Risks),
        ("rolling resistance stops a ball where the formula says and never turns it round", Rolls),
        ("rolling resistance holds a ball at the edge of a plate", Holds),
        ("the trembling of a small ball between two plates is rest, its rolling is not", Trembles),
        ("a row has equal gaps and lies about its middle", Rows),
        ("beside a kitten is in front of it, whichever way it looks", Beside),
        ("the spawn list has eight balls and a place beside the kitten", Balls),
    ];

    private static PopUpFlight Pushed(double height, double spinward = 0, double axial = 0)
        => new(Omega, R, PopUpMath.UpSpeed(Omega * R + spinward, R, height), Omega * R + spinward, axial, R);

    private static void Heights()
    {
        foreach (double height in new[] { 0.5, 20.0, 100.0, 200.0 })
            foreach (double spinward in new[] { 0.0, 10.0, -10.0, -60.0 })
            {
                PopUpFlight flight = Pushed(height, spinward, 3);
                Near(flight.Height, height, 1e-9);
                Near(flight.RadiusAt(flight.ApexSeconds), R - height, 1e-9);
                // The top is the top.
                True(flight.RadiusAt(flight.ApexSeconds * 0.99) > R - height && flight.RadiusAt(flight.ApexSeconds * 1.01) > R - height);
            }
    }

    private static void Landing()
    {
        PopUpFlight flight = Pushed(20);
        double u = Omega * R, v = flight.Inward;
        Near(v, u * Math.Sqrt(1 / Math.Pow(1 - 20 / R, 2) - 1), 1e-12);
        Near(flight.Seconds, 2 * R * v / (u * u + v * v), 1e-9);
        Near(flight.Seconds, 2 * flight.ApexSeconds, 1e-9);
        Near(flight.OffsetSpinwardM, R * (2 * Math.Atan(v / u) - Omega * flight.Seconds), 1e-9);
        True(flight.OffsetSpinwardM is > 20 and < 25);
        Near(flight.LandingSpeed, v, 1e-9);
        Near(flight.RadiusAt(flight.Seconds), R, 1e-9);
        Near(Pushed(20, 0, 3).OffsetAxialM, 3 * flight.Seconds, 1e-9);
    }

    private static void SmallHop()
    {
        PopUpFlight flight = Pushed(0.1);
        double g = Omega * Omega * R;
        Near(flight.Inward, Math.Sqrt(2 * g * 0.1), 2e-3);
        Near(flight.Seconds, 2 * Math.Sqrt(2 * 0.1 / g), 1e-3);
        True(flight.OffsetSpinwardM is > 0 and < 0.02);
    }

    /// <summary>The same flight by stepping the turning frame's own equation of motion.</summary>
    private static void RotatingFrame()
    {
        foreach (double spinward in new[] { 0.0, -8.0 })
        {
            PopUpFlight flight = Pushed(100, spinward);
            // y outward at the start, z with the spin.
            double y = R, z = 0, vy = -flight.Inward, vz = spinward;
            const int steps = 400_000;
            double dt = flight.Seconds / steps;
            for (int i = 0; i < steps; i++)
            {
                double ay = Omega * Omega * y + 2 * Omega * vz, az = Omega * Omega * z - 2 * Omega * vy;
                double my = vy + ay * dt / 2, mz = vz + az * dt / 2;
                double midY = y + vy * dt / 2, midZ = z + vz * dt / 2;
                y += my * dt;
                z += mz * dt;
                vy += (Omega * Omega * midY + 2 * Omega * mz) * dt;
                vz += (Omega * Omega * midZ - 2 * Omega * my) * dt;
            }
            Near(Math.Sqrt(y * y + z * z), R, 1e-3);
            Near(Math.Atan2(z, y) * R, flight.OffsetSpinwardM, 1e-3);
        }
    }

    private static void Slips()
    {
        Near(Pushed(50).LandingSlip, 0, 1e-9);
        Near(Pushed(50, 4).LandingSlip, 4, 1e-9);
        Near(Pushed(50, -4).LandingSlip, -4, 1e-9);
    }

    private static void LowerFloor()
    {
        PopUpFlight level = Pushed(20), lower = level with { LandingRadius = R + 0.05 };
        double later = lower.Seconds - level.Seconds;
        Near(later, 0.05 / level.LandingSpeed, 1e-4);
        // A floor that is higher than the whole flight is met at the closest: never NaN.
        True(double.IsFinite((level with { LandingRadius = 100 }).Seconds));
    }

    private static void Risks()
    {
        LandingKind[] all = [LandingKind.Ball, LandingKind.Kitten, LandingKind.Craft];
        // The kitten that lived came down from 20 m, the craft from 2 m.
        True(PopUpMath.UpSpeed(Omega * 224, 224, 9) < LandingRisk.KittenMps && PopUpMath.UpSpeed(Omega * 224, 224, 11) > LandingRisk.KittenMps);
        True(PopUpMath.UpSpeed(Omega * 224, 224, 2) < LandingRisk.CraftMps && PopUpMath.UpSpeed(Omega * 224, 224, 3) > LandingRisk.CraftMps);
        Equal(LandingRisk.Warning(Omega, 224, 200, [LandingKind.Ball]), null);
        Equal(LandingRisk.Warning(Omega, 224, 200, []), null);
        Equal(LandingRisk.Warning(Omega, 224, 1, all), null);
        Equal(LandingRisk.Warning(Omega, 224, 9, [LandingKind.Kitten]), null);
        True(LandingRisk.Warning(Omega, 224, 9, all) is { } some && some.Contains("craft") && !some.Contains("kitten") && some.Contains("balls"));
        True(LandingRisk.Warning(-Omega, 224, 15, all) is { } both && both.Contains("craft") && both.Contains("kitten"));
        // Slower drum, softer landing; a still one, none.
        Equal(LandingRisk.Warning(Omega / 4, 224, 20, all), null);
        Equal(LandingRisk.Warning(0, 224, 20, all), null);
        // Higher than the window lets it go: the push itself is refused.
        Equal(LandingRisk.Warning(Omega, 224, 223, all), null);
    }

    private static void Refuses()
    {
        foreach (Action bad in new Action[]
                 {
                     () => PopUpMath.UpSpeed(47, R, 0), () => PopUpMath.UpSpeed(47, R, -1), () => PopUpMath.UpSpeed(47, R, 210),
                     () => PopUpMath.UpSpeed(47, R, double.NaN), () => PopUpMath.UpSpeed(0, R, 20),
                 })
        {
            try { bad(); }
            catch (ArgumentException) { continue; }
            throw new Exception("was not refused");
        }
    }

    private static void Rolls()
    {
        foreach ((double r, double perKg) in new[] { (0.3, 0.4 * 0.09), (0.1, 0.4 * 0.01), (1.0, 2.0 / 3.0) })
        {
            // The torque acts on the turning; friction at the floor shares what is lost between turning and way.
            const double g = 9.81, c = 0.05, dt = 1.0 / 60.0;
            double speed = 2, way = 0;
            for (int i = 0; i < 100_000 && speed > 0; i++)
            {
                double lost = Rolling.TurningLost(speed / r, r, g, c, perKg, dt);
                double next = speed - lost * r * perKg / (perKg + r * r);
                True(next >= -1e-12);
                way += (speed + next) / 2 * dt;
                speed = next < 1e-9 ? 0 : next;
            }
            Near(way, 4 / (2 * Rolling.Slowing(r, g, c, perKg)), 0.02);
        }
        Near(Rolling.Slowing(0.3, 9.81, 0.05, 0.4 * 0.09), 0.05 * 9.81 * 5 / 7, 1e-9);
    }

    private static void Holds()
    {
        double slope = Math.Tan(Math.PI / Dims.FloorFacets);
        Near(slope, 0.0218, 1e-4);
        True(Rolling.DefaultCoefficient > 1.5 * slope);
    }

    private static void Trembles()
    {
        var from = new Vec3(0, 223.9, 0);
        var drum = new Vec3(Omega, 0, 0);
        double Energy(double slip, double turning, double arm)
            => RestTest.Energy(from, new Vec3(slip, 0, Omega * 223.9), drum, new Vec3(Omega, turning, 0), arm);
        True(Energy(0.001, 0.12, 0.1) < RestSettings.Default.RestEnergy && Energy(0.001, 0.12, 1) > RestSettings.Default.RestEnergy);
        True(Energy(0.1, 1, 0.1) > RestSettings.Default.RestEnergy);
    }

    private static void Rows()
    {
        double[] radii = [0.1, 0.3, 1.0], at = SpawnRow.Offsets(radii, 0.4);
        Near(at[1] - at[0], 0.8);
        Near(at[2] - at[1], 1.7);
        Near(at[0] - 0.1, -(at[2] + 1.0));
        Equal(SpawnRow.Offsets([], 0.4).Length, 0);
    }

    private static void Beside()
    {
        foreach (double angle in new[] { 0.0, 1.0, -2.5 })
        {
            var kitten = new Cylindrical(10, 223.5, angle);
            var spinward = new Vec3(0, -Math.Sin(angle), Math.Cos(angle));
            var up = new Vec3(0, -Math.Cos(angle), -Math.Sin(angle));
            (double x, double a) = SpawnRow.Beside(kitten, new Vec3(1, 0, 0), 2, 0.5, 224);
            Near(x, 12);
            Near((a - angle) * 224, 0.5, 1e-9);
            // Looking with the spin and somewhat down.
            (x, a) = SpawnRow.Beside(kitten, 0.8 * spinward + -0.6 * up, 2, 0.5, 224);
            Near(x, 9.5, 1e-9);
            Near((a - angle) * 224, 2, 1e-9);
            (x, _) = SpawnRow.Beside(kitten, up, 2, 0, 224);
            Near(x, 12);
        }
        Near(SpawnRow.BallRadiusAt(Dims, 0, 0, 0.3), 223.7, 1e-9);
        // At a plate's edge the plate is further out.
        True(SpawnRow.BallRadiusAt(Dims, 0, Math.PI / 144, 0.3) is > 223.74 and < 223.76);
    }

    private static void Balls()
    {
        SpawnList list = SpawnList.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "home2-spawn.json")), Dims);
        Equal(list.Balls.Count, 8);
        Equal(list.Balls.Count(b => b.BallRadius == 0.3), 6);
        True(list.Balls.All(b => b.Kind == SpawnKind.Part));
        Equal(list.BesideKitten?.Id, "beside-kitten");
        Equal(list.BesideKitten?.AheadOfKitten, 2.0);
        Equal(list.Item("probe").BallRadius, null);
    }
}
