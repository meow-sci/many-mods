namespace purrTTY.Display.Rendering;

/// <summary>One segment of KSA's Hable piecewise power tone curve (mirrors <c>HableFilmicToneCurve.HableSegmentUniform</c>).</summary>
public readonly record struct HableSegment(float OffsetX, float OffsetY, float ScaleX, float ScaleY, float LnA, float B)
{
    /// <summary>The segment at <paramref name="x"/>, exactly as KSA's <c>EvalHableSegment</c> (HableTonemapping.glsl).</summary>
    public double Eval(double x)
    {
        double x0 = (x - OffsetX) * ScaleX;
        double y0 = x0 > 0 ? Math.Exp(LnA + B * Math.Log(x0)) : 0;
        return y0 * ScaleY + OffsetY;
    }
}

/// <summary>
/// The post-processing KSA applies to its scene image on the way to the display: the SDR tone mapper
/// (with its exposure, gamma and, for Hable, its curve), or the HDR path (GT7 against the paper white
/// and display peak, measured against the UI brightness). Mirrors KSA's <c>CompositeData</c> push
/// constants and <c>HdrOutput</c>; plain data, so it compares by value.
/// </summary>
public readonly record struct SceneToneSettings
{
    /// <summary>KSA's <c>GameSettings.Tonemapper</c> as its shader index (<c>tonemapSwitch</c>).</summary>
    public int Tonemapper { get; init; }

    public float Exposure { get; init; }

    public float Gamma { get; init; }

    /// <summary>True when KSA presents in HDR (the scene then always goes through GT7).</summary>
    public bool Hdr { get; init; }

    public float ScenePaperWhiteNits { get; init; }

    public float UiBrightnessNits { get; init; }

    public float PeakNits { get; init; }

    public HableSegment Hable0 { get; init; }

    public HableSegment Hable1 { get; init; }

    public HableSegment Hable2 { get; init; }

    public float HableInvW { get; init; }

    public float HableX0 { get; init; }

    public float HableX1 { get; init; }
}

/// <summary>
/// The display value KSA shows for a scene value, along the grey axis, and its inverse as the LUT that
/// TerminalKit maps in-world panel colours through (<c>TerminalGpuResources.SetSceneOutputLut</c>), so a
/// panel shows its theme's colours exactly as the 2D terminal window does instead of being exposed and
/// tone-mapped like lit geometry.
/// <para>
/// The curves are ports of KSA's <c>Content/Core/Shaders/PostProcess/Tonemapping/Tonemapping.glsl</c>
/// and <c>HableTonemapping.glsl</c>, evaluated for grey input. Every tone mapper KSA offers is
/// per-channel or preserves grey exactly, so the inverse is exact for greys; for saturated colours it
/// is exact with the per-channel ones (Hable, the default, among them) and close with AgX, ACES fitted,
/// Reinhard luma and GT7, which mix channels.
/// </para>
/// </summary>
public static class SceneToneCurve
{
    /// <summary>Entries of the inverse LUT TerminalKit is given.</summary>
    public const int DefaultLutSize = 256;

    /// <summary>
    /// The brightest scene value the LUT writes, in exposed units (scene value times exposure). Tone
    /// curves that only approach white asymptotically (Reinhard) would otherwise ask for unbounded
    /// values; this one reaches within a few percent of white on all of them.
    /// </summary>
    public const double MaxExposedScene = 64.0;

    /// <summary>
    /// The display-linear value (1 = UI white: SDR display white, or the UI brightness in HDR) KSA shows
    /// for the grey scene value <paramref name="x"/>.
    /// </summary>
    public static double Display(in SceneToneSettings s, double x)
    {
        double e = s.Exposure;
        if (s.Hdr)
        {
            double paper = s.ScenePaperWhiteNits;
            double c = Math.Max(x * e, 0) * (paper / Gt7ReferenceLuminance);
            double peak = Math.Max(s.PeakNits, paper) / Gt7ReferenceLuminance;
            return Math.Min(Gt7Curve(c, peak), peak) * (Gt7ReferenceLuminance / Math.Max(s.UiBrightnessNits, 1e-3));
        }

        return SrgbToLinear(Math.Clamp(SdrEncoded(in s, x), 0, 1));
    }

    /// <summary>
    /// Fills <paramref name="lut"/> with the inverse of <see cref="Display"/>: entry <c>i</c> of <c>n</c> is
    /// the scene value whose display value is <c>(i / (n - 1))^2</c>, the layout TerminalKit's shader
    /// reads. Display values beyond what the curve reaches by <see cref="MaxExposedScene"/> get its value
    /// there. Monotonic by construction.
    /// </summary>
    public static void BuildInverseLut(in SceneToneSettings s, Span<float> lut)
    {
        if (lut.Length < 2)
        {
            throw new ArgumentException("the LUT needs at least 2 entries", nameof(lut));
        }

        double xMax = MaxExposedScene / Math.Max(s.Exposure, 1e-3);
        double dMax = Display(in s, xMax);
        double dMin = Display(in s, 0);
        int last = lut.Length - 1;
        float previous = 0f;
        for (int i = 0; i <= last; i++)
        {
            double u = (double)i / last;
            double target = Math.Min(u * u, dMax);
            double x = 0;
            if (target > dMin)
            {
                // The smallest x that displays at least the target (bisection: every curve is monotonic).
                double lo = 0;
                double hi = xMax;
                for (int k = 0; k < 64; k++)
                {
                    double mid = 0.5 * (lo + hi);
                    if (Display(in s, mid) >= target)
                    {
                        hi = mid;
                    }
                    else
                    {
                        lo = mid;
                    }
                }

                x = hi;
            }

            previous = Math.Max(previous, (float)x);
            lut[i] = previous;
        }
    }

    // ---- KSA's SDR tone mappers (tonemapSwitch), grey input, gamma-encoded output ----

    private static double SdrEncoded(in SceneToneSettings s, double x)
    {
        double e = s.Exposure;
        double g = Math.Max(s.Gamma, 1e-3);
        double c = x * e;
        switch (s.Tonemapper)
        {
            case 0: // Uncharted 2
                return Encode(Uncharted2(c) / Uncharted2(11.2), g);
            case 1: // AgX
                return Encode(AgxGrey(c), g);
            case 2: // ACES fitted
                return Encode(AcesFittedGrey(c), g);
            case 3: // ACES (Narkowicz)
                return Encode(c * (2.51 * c + 0.03) / (c * (2.43 * c + 0.59) + 0.14), g);
            case 4: // Filmic (gamma built in)
            {
                double f = Math.Max(0, c - 0.004);
                return Math.Clamp(f * (6.2 * f + 0.5) / (f * (6.2 * f + 1.7) + 0.06), 0, 1);
            }
            case 5: // RomBinDaHouse
                return Encode(Math.Exp(-1.0 / (2.72 * c + 0.15)), g);
            case 6: // Reinhard simple (KSA's form: color *= exposure / (1 + color / exposure))
                return Encode(x * e / (1 + x / Math.Max(e, 1e-6)), g);
            case 7: // Reinhard luma: on grey the luma is the value
                return Encode(c / (1 + c), g);
            case 8: // GT7 SDR
            {
                const double peak = Gt7SdrPaperWhite / Gt7ReferenceLuminance;
                double v = Math.Max(c, 0) * peak;
                return Encode(Math.Min(Gt7Curve(v, peak), peak) / peak, g);
            }
            case 9: // Linear
                return Encode(c, g);
            case 10: // Hable
            {
                double h = c * s.HableInvW;
                double y = h < s.HableX0 ? s.Hable0.Eval(h) : h < s.HableX1 ? s.Hable1.Eval(h) : s.Hable2.Eval(h);
                return Encode(y, g);
            }
            default:
                return Encode(x, g);
        }
    }

    private static double Encode(double v, double gamma) => Math.Pow(Math.Clamp(v, 0, 1), 1.0 / gamma);

    private static double Uncharted2(double c)
    {
        const double A = 0.15, B = 0.50, C = 0.10, D = 0.20, E = 0.02, F = 0.30;
        return (c * (A * c + C * B) + D * E) / (c * (A * c + B) + D * F) - E / F;
    }

    // GLSL mat3 constructors list columns; these are KSA's matrices in that order.
    private static readonly double[] AgxMat =
    {
        0.842479062253094, 0.0423282422610123, 0.0423756549057051,
        0.0784335999999992, 0.878468636469772, 0.0784336,
        0.0792237451477643, 0.0791661274605434, 0.879142973793104,
    };

    private static readonly double[] AgxMatInv =
    {
        1.19687900512017, -0.0528968517574562, -0.0529716355144438,
        -0.0980208811401368, 1.15190312990417, -0.0980434501171241,
        -0.0990297440797205, -0.0989611768448433, 1.15107367264116,
    };

    private static readonly double[] AcesInputMat =
    {
        0.59719, 0.07600, 0.02840,
        0.35458, 0.90834, 0.13383,
        0.04823, 0.01566, 0.83777,
    };

    private static readonly double[] AcesOutputMat =
    {
        1.60475, -0.10208, -0.00327,
        -0.53108, 1.10813, -0.07276,
        -0.07367, -0.00605, 1.07602,
    };

    /// <summary>Column-major 3x3 times a vector.</summary>
    private static (double, double, double) Mul(double[] m, (double X, double Y, double Z) v) => (
        m[0] * v.X + m[3] * v.Y + m[6] * v.Z,
        m[1] * v.X + m[4] * v.Y + m[7] * v.Z,
        m[2] * v.X + m[5] * v.Y + m[8] * v.Z);

    private static double AgxGrey(double c)
    {
        const double minEv = -12.47393, maxEv = 4.026069;
        static double Channel(double v)
        {
            v = Math.Clamp(Math.Log2(Math.Max(v, 1e-30)), minEv, maxEv);
            v = (v - minEv) / (maxEv - minEv);
            double v2 = v * v;
            double v4 = v2 * v2;
            return 15.5 * v4 * v2 - 40.14 * v4 * v + 31.96 * v4 - 6.868 * v2 * v + 0.4298 * v2 + 0.1191 * v - 0.00232;
        }

        var inset = Mul(AgxMat, (c, c, c));
        var sig = (Channel(inset.Item1), Channel(inset.Item2), Channel(inset.Item3));
        var outset = Mul(AgxMatInv, sig);
        // agxEotf linearises with 2.2; KSA then clamps and re-encodes with the gamma setting. Grey in,
        // (almost exactly) grey out: take the channel mean.
        double r = Math.Pow(Math.Max(outset.Item1, 0), 2.2);
        double gg = Math.Pow(Math.Max(outset.Item2, 0), 2.2);
        double b = Math.Pow(Math.Max(outset.Item3, 0), 2.2);
        return (r + gg + b) / 3.0;
    }

    private static double AcesFittedGrey(double c)
    {
        static double Rrt(double v) => (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.4329510) + 0.238081);
        var a = Mul(AcesInputMat, (c, c, c));
        var o = Mul(AcesOutputMat, (Rrt(a.Item1), Rrt(a.Item2), Rrt(a.Item3)));
        return (Math.Clamp(o.Item1, 0, 1) + Math.Clamp(o.Item2, 0, 1) + Math.Clamp(o.Item3, 0, 1)) / 3.0;
    }

    // ---- GT7 (Polyphony Digital's "GT Tone Mapping" curve V2, as KSA's Tonemapping.glsl) ----

    private const double Gt7ReferenceLuminance = 100.0;
    private const double Gt7SdrPaperWhite = 250.0;

    private static double Gt7Curve(double x, double peak)
    {
        const double alpha = 0.25, midPoint = 0.538, linearSection = 0.444, toeStrength = 1.280;
        if (x < 0)
        {
            return 0;
        }

        if (x < linearSection * peak)
        {
            double t = Math.Clamp(x / midPoint, 0, 1);
            double weightLinear = t * t * (3 - 2 * t);
            double toeMapped = midPoint * Math.Pow(x / midPoint, toeStrength);
            return (1 - weightLinear) * toeMapped + weightLinear * x;
        }

        double k = (linearSection - 1) / (alpha - 1);
        double kA = peak * linearSection + peak * k;
        double kB = -peak * k * Math.Exp(linearSection / k);
        double kC = -1 / (k * peak);
        return kA + kB * Math.Exp(x * kC);
    }

    private static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
}
