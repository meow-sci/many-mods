namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// How far a wheel's tread gives under a radial load, on soil and on rock alike (docs/rovers/physics.md, "Tread give"):
/// its radial spring, then its inner stop's past the stop's travel, then a rim. Half way to the rim the tread starts to
/// stiffen, as exp(u^2) of a travel u, smoothly up to <see cref="RimStiffening"/> times at the rim, and stays that stiff
/// past it. Before that it is bit for bit the plain springs.
/// </summary>
public static class WheelGive
{
    /// <summary>Travel past the inner stop to the rim, in wheel radii, for wheels with a stop.</summary>
    public const float RimPastStop = 0.3f;
    /// <summary>Travel to the rim, in wheel radii, for wheels without a stop (solid and spring wheels).</summary>
    public const float RimSolid = 0.2f;
    /// <summary>How many times stiffer than its last spring the tread is at the rim and past it.</summary>
    public const float RimStiffening = 30f;
    // Share of the way from the stop (or from nothing) to the rim where the stiffening starts.
    private const double OnsetShare = 0.6;

    /// <summary>Tread travel, m, at which the rim is met.</summary>
    public static float Rim(WheelSpec wheel) => (float)RimD(wheel);

    /// <summary>
    /// Radial force, N, of the tread pressed in by <paramref name="travel"/> m, and its derivative, N/m: RadialStiffness
    /// times the travel, past StopTravel the stop's stiffness (at least RadialStiffness), stiffening toward the rim.
    /// </summary>
    public static float Force(WheelSpec wheel, float travel, out float stiffness)
    {
        float k = wheel.RadialStiffness, stop = wheel.StopTravel;
        if (!(travel > 0)) { stiffness = k; return 0; }
        float plain;
        if (stop > 0 && travel > stop)
        {
            stiffness = MathF.Max(wheel.StopStiffness, k);
            plain = k * stop + stiffness * (travel - stop);
        }
        else
        {
            stiffness = k;
            plain = k * travel;
        }
        var curve = Curve(wheel, 1);
        return travel > curve.Onset ? curve.Value(travel, out stiffness) : plain;
    }

    /// <summary>Work, J, stored pressing the tread in by <paramref name="travel"/>: the integral of <see cref="Force"/>.</summary>
    public static float Energy(WheelSpec wheel, float travel)
    {
        if (!(travel > 0)) return 0;
        double k = wheel.RadialStiffness, stop = wheel.StopTravel, stopK = Math.Max(wheel.StopStiffness, wheel.RadialStiffness);
        double PlainEnergy(double x) => stop > 0 && x > stop
            ? 0.5 * k * stop * stop + k * stop * (x - stop) + 0.5 * stopK * (x - stop) * (x - stop)
            : 0.5 * k * x * x;
        var curve = Curve(wheel, 1);
        double onset = curve.Onset, rim = curve.Rim, t = travel;
        if (t <= onset) return (float)PlainEnergy(t);
        // From the onset to the rim: 4-point Gauss over 8 pieces (no closed form); past the rim a straight line.
        double energy = PlainEnergy(onset), end = Math.Min(t, rim), step = (end - onset) / 8;
        ReadOnlySpan<double> nodes = [-0.861136311594053, -0.339981043584856, 0.339981043584856, 0.861136311594053];
        ReadOnlySpan<double> weights = [0.347854845137454, 0.652145154862546, 0.652145154862546, 0.347854845137454];
        for (int p = 0; p < 8; p++)
        {
            double mid = onset + (p + 0.5) * step;
            for (int g = 0; g < 4; g++) energy += 0.5 * step * weights[g] * curve.ValueD(mid + 0.5 * step * nodes[g]);
        }
        if (t > rim)
        {
            double atRim = curve.ValueD(rim), past = t - rim;
            energy += atRim * past + 0.5 * curve.Rate * RimStiffening * past * past;
        }
        return (float)energy;
    }

    internal static double RimD(WheelSpec wheel) =>
        wheel.StopTravel > 0 ? wheel.StopTravel + RimPastStop * wheel.Radius : RimSolid * wheel.Radius;

    /// <summary>The stiffening part of the give, scaled by 1/<paramref name="area"/> (1 for force, b L_ref for pressure).</summary>
    internal static RimCurve Curve(WheelSpec wheel, double area)
    {
        double k = wheel.RadialStiffness, stop = wheel.StopTravel;
        bool hasStop = stop > 0;
        double rate = hasStop ? Math.Max(wheel.StopStiffness, k) : k;
        double start = hasStop ? stop : 0, rim = RimD(wheel);
        double onset = start + OnsetShare * (rim - start);
        double plainAtOnset = hasStop ? k * stop + rate * (onset - stop) : k * onset;
        return new RimCurve(onset, rim, plainAtOnset / area, rate / area);
    }

    /// <summary>
    /// Past the onset the stiffness is rate * exp(u^2), u = (t - onset) / width, up to RimStiffening times at the rim;
    /// the value is the plain value at the onset plus its integral, rate * width * E(u), E(u) = integral of exp(s^2).
    /// </summary>
    internal readonly struct RimCurve
    {
        public readonly double Onset, Rim, AtOnset, Rate, Width, UCap, AtRim;

        public RimCurve(double onset, double rim, double atOnset, double rate)
        {
            Onset = onset;
            Rim = rim;
            AtOnset = atOnset;
            Rate = rate;
            UCap = Math.Sqrt(Math.Log(RimStiffening));
            Width = (rim - onset) / UCap;
            AtRim = atOnset + rate * Width * E(UCap);
        }

        public double ValueD(double t)
        {
            if (t >= Rim) return AtRim + Rate * RimStiffening * (t - Rim);
            double u = (t - Onset) / Width;
            return AtOnset + Rate * Width * E(u);
        }

        public float Value(float t, out float slope)
        {
            if (t >= Rim)
            {
                slope = (float)(Rate * RimStiffening);
                return (float)(AtRim + Rate * RimStiffening * (t - Rim));
            }
            double u = (t - Onset) / Width;
            slope = (float)(Rate * Math.Exp(u * u));
            return (float)(AtOnset + Rate * Width * E(u));
        }

        /// <summary>The travel past the onset at which the value is <paramref name="value"/>.</summary>
        public float Inverse(float value)
        {
            if (value >= AtRim) return (float)(Rim + (value - AtRim) / (Rate * RimStiffening));
            double target = (value - AtOnset) / (Rate * Width);
            if (!(target > 0)) return (float)Onset;
            // E is convex and rising: Newton from the cap's side comes down without overshoot.
            double u = UCap;
            for (int it = 0; it < 30; it++)
            {
                double f = E(u) - target;
                double next = u - f / Math.Exp(u * u);
                if (!(next > 0)) next = 0.5 * u;
                if (Math.Abs(next - u) < 1e-12) { u = next; break; }
                u = next;
            }
            return (float)(Onset + u * Width);
        }

        // Integral of exp(s^2) from 0 to u, u up to about 2.2: its power series, which has only positive terms.
        private static double E(double u)
        {
            if (!(u > 0)) return 0;
            double u2 = u * u, power = u, sum = u;
            for (int n = 1; n < 60; n++)
            {
                power *= u2 / n;
                double term = power / (2 * n + 1);
                sum += term;
                if (term < 1e-16 * sum) break;
            }
            return sum;
        }
    }
}
