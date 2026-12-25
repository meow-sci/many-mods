using System;
using System.Linq;
using MeowSci.Home2.Core;
using static Home2.Tests.Program;

namespace Home2.Tests;

/// <summary>Turning the drum's axis to a target, and taking a wobble out with the weights.</summary>
internal static class AxisChecks
{
    private const double Deg = Math.PI / 180.0;
    private static readonly WeightRod[] Rods = Dims.Counterweights.Rods;

    public static readonly (string Name, Action Run)[] All =
    [
        ("the axis stops on its target after small steps and after one long one", Lands),
        ("half a turn of the axis takes 1830 s, never faster than its rate, speeding up evenly", Paces),
        ("a turn goes the short way, any way when opposite, and none on the target", Ways),
        ("the mean axis is that of the angular momentum, towards end B whichever way the drum turns", Mean),
        ("the weights' offsets make the product asked for and leave the centre of mass", MakesProduct),
        ("a wobble goes out in minutes, in short frames and long ones, both ways round, and the weights end in place", () =>
        {
            foreach (double rpm in new[] { 2.0, -2.0, 0.5, 7.5 })
                foreach (double frame in new[] { 1.0 / 60.0, 0.25, 2.0 }) Damps(rpm, frame);
        }),
        ("with a load on one side too, where the game takes a small wobble for none, to within 2 cm, or 6 cm at 7.5 rpm", () =>
        {
            foreach (double rpm in new[] { 2.0, -2.0, 0.5, 7.5 })
                foreach (double frame in new[] { 1.0 / 60.0, 0.1 })
                    foreach (double start in new[] { 0.01, 0.04, 0.068, 0.2 }) DampsLopsided(rpm, frame, start);
        }),
        ("a small wobble stays with a load on one side and long frames, and the weights rest", () =>
        {
            (double metres, double off, bool damping) = Sway(2.0, 2.0, 600.0, weights: true, startDeg: 0.04, extraAcross: 5e8);
            Near(metres, 0.04 * Deg * Dims.LengthM / 2.0, 0.001);
            True(off == 0.0 && !damping);
        }),
        ("without the weights a wobble stays", () => Near(Sway(2.0, 0.25, 600.0, weights: false).Metres, 0.14 * Deg * Dims.LengthM / 2.0, 0.03)),
    ];

    private static void Lands()
    {
        foreach (double angle in new[] { 1e-8, 1e-4, 0.3, Math.PI })
            foreach (double step in new[] { 1.0 / 60.0, 0.37, 20.0, 1e5 })
            {
                double left = angle, rate = 0.0;
                int steps = 0;
                while (left > 0.0 && ++steps < 200_000)
                {
                    (double turn, rate) = SteerPlan.Advance(left, rate, step);
                    left -= turn;
                }
                Near(left, 0.0, 1e-15);
                Near(rate, 0.0);
                Near(steps * step, 0.0, angle / SteerPlan.MaxRate + 40.0 + step);
            }
        Near(SteerPlan.Advance(0.5, 1e-3, 0.0).Turn, 0.0);
    }

    private static void Paces()
    {
        double left = Math.PI, rate = 0.0, seconds = 0.0;
        const double Step = 0.1;
        Near(SteerPlan.SecondsToGo(left, rate), 1830.0, 0.01);
        while (left > 0.0)
        {
            (double turn, double next) = SteerPlan.Advance(left, rate, Step);
            True(turn <= SteerPlan.MaxRate * Step + 1e-15 && next <= rate + SteerPlan.Accel * Step + 1e-15);
            (left, rate, seconds) = (left - turn, next, seconds + Step);
            if (seconds is > 900.0 and < 900.05) Near(SteerPlan.SecondsToGo(left, rate), 930.0, 1.0);
        }
        Near(seconds, 1830.0, 1.0);
    }

    private static void Ways()
    {
        var x = new Vec3(1, 0, 0);
        (Vec3 about, double angle) = AxisSteer.Between(x, new Vec3(0, 1, 0));
        Near(about, new Vec3(0, 0, 1));
        Near(angle, 90 * Deg);
        Near(AxisSteer.Between(x, x).Angle, 0.0);
        (about, angle) = AxisSteer.Between(x, -x);
        Near(angle, 180 * Deg);
        Near(Vec3.Dot(about, x), 0.0);
        foreach (Vec3 n in new[] { x, new Vec3(0, 1, 0), new Vec3(0, 0, -1), 1 / Math.Sqrt(14) * new Vec3(1, 2, 3) })
        {
            Near(AxisSteer.AnyPerpendicular(n).Length, 1.0);
            Near(Vec3.Dot(AxisSteer.AnyPerpendicular(n), n), 0.0);
        }
    }

    private static void Mean()
    {
        var x = new Vec3(1, 0, 0);
        Near(AxisSteer.MeanAxis(new Vec3(3, 4, 0), x), new Vec3(0.6, 0.8, 0));
        Near(AxisSteer.MeanAxis(new Vec3(-3, -4, 0), x), new Vec3(0.6, 0.8, 0));
        Near(AxisSteer.MeanAxis(Vec3.Zero, x), x);
    }

    private static void MakesProduct()
    {
        (double YX, double ZX) asked = (3e9, -7e9);
        double[] offsets = WobbleDamper.Offsets(Rods, asked), rest = Balance.AtRest(Rods);
        MassSum before = Balance.With(Rods, rest, Dims.Hull()), after = Balance.With(Rods, rest.Zip(offsets, (a, b) => a + b).ToArray(), Dims.Hull());
        Near(after.About.YX - before.About.YX, asked.YX, 1e4);
        Near(after.About.ZX - before.About.ZX, asked.ZX, 1e4);
        Near(after.Centre, before.Centre);
        for (int i = 0; i < Rods.Length; i++)
            if (Rods[i].IsAlongAxis) Near(offsets[i], 0.0);
    }

    private static void Damps(double rpm, double frame)
    {
        (double metres, double off, bool damping) = Sway(rpm, frame, rpm is 0.5 ? 1500.0 : 480.0, weights: true);
        if (metres > 0.002 || off > 0.0 || damping) throw new Exception($"{rpm} rpm, frames of {frame:0.###} s: {metres * 1000:0.0} mm left, weights {off:0.000} m off, damping {damping}");
    }

    /// <summary>
    /// A free drum that starts with a wobble of 0.14 degrees, or another, looked after a frame at a time as the game's side does it. With a load
    /// on one side it turns as the game turns it: steadily when the wobble is small.
    /// </summary>
    private static (double Metres, double Off, bool Damping) Sway(double rpm, double frame, double seconds, bool weights, double startDeg = 0.14, double extraAcross = 0.0)
    {
        double[] rest = Balance.AtRest(Rods), place = (double[])rest.Clone(), offsets = new double[Rods.Length];
        Moments load = new(0, 0, 0, 0, 0, extraAcross), inertia = Balance.With(Rods, place, Dims.Hull()).AboutCentre() + load;
        double along = inertia.XX, across = (inertia.YY + inertia.ZZ) / 2.0, spin = DrumDims.RpmToOmega(rpm), half = Dims.LengthM / 2.0;
        // The axis so far from the momentum.
        var rates = new Vec3(spin, Math.Tan(startDeg * Deg) * spin * along / across, 0);
        var attitude = new Attitude(0, 0, 0, 1);
        var damper = new WobbleDamper();
        for (double t = 0.0; t < seconds; t += frame)
        {
            double[] off = place.Zip(rest, (a, b) => a - b).ToArray();
            bool settled = place.Zip(rest.Zip(offsets, (a, b) => a + b), (a, b) => Math.Abs(a - b)).Max() == 0.0;
            offsets = damper.Advance(Rods, Dims.Counterweights.SlewMps, inertia, rates, half, off, settled, frame, weights);
            if (Balance.Slide(place, rest.Zip(offsets, (a, b) => a + b).ToArray(), Dims.Counterweights.SlewMps * frame))
            {
                Moments after = Balance.With(Rods, place, Dims.Hull()).AboutCentre() + load;
                rates = Balance.Keep(inertia, after, rates);
                inertia = after;
            }
            var wobble = WobbleDamper.Measure(inertia.Apply(rates), rates, along, across);
            if (WobbleDamper.IsLopsided(inertia) && Math.Sqrt(wobble.Y * wobble.Y + wobble.Z * wobble.Z) < WobbleDamper.StillAngle(along, across)) continue;
            (attitude, rates) = RigidTurn.Step(attitude, rates, inertia, Vec3.Zero, frame);
        }
        return (damper.SwayM, place.Zip(rest, (a, b) => Math.Abs(a - b)).Max(), damper.IsActive);
    }

    private static void DampsLopsided(double rpm, double frame, double startDeg)
    {
        // 9 t out on a spoke, and 300 t.
        foreach (double extra in new[] { 5e8, 1.5e10 })
        {
            (double metres, double off, bool damping) = Sway(rpm, frame, rpm is 0.5 ? 2400.0 : 900.0, weights: true, startDeg, extra);
            // Fast, the drum goes further while the weights go back.
            if (metres > (rpm > 7.0 ? 0.06 : WobbleDamper.ArcM) || off > 0.0 || damping)
                throw new Exception($"{rpm} rpm, frames of {frame:0.###} s, from {startDeg} deg, {extra:0e0}: {metres * 1000:0.0} mm left, weights {off:0.000} m off, damping {damping}");
        }
    }
}
