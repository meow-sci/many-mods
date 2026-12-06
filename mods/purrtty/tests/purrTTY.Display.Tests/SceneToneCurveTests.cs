using NUnit.Framework;
using purrTTY.Display.Rendering;

namespace purrTTY.Display.Tests;

/// <summary>
/// Pins the inverse tone curve in-world panels are mapped through: for every KSA tone mapper (and the
/// HDR path) the LUT's scene values must display, after KSA's curve, the display values they stand for,
/// so a panel shows its theme's colours as the 2D window does.
/// </summary>
[TestFixture]
public sealed class SceneToneCurveTests
{
    private static SceneToneSettings Sdr(int tonemapper) => new()
    {
        Tonemapper = tonemapper,
        Exposure = 1.25f,
        Gamma = 2.2f,
        // A straight line through the Hable segments: enough to check the segment selection.
        Hable0 = new HableSegment(0f, 0f, 1f, 1f, 0f, 1f),
        Hable1 = new HableSegment(0f, 0f, 1f, 1f, 0f, 1f),
        Hable2 = new HableSegment(0f, 0f, 1f, 1f, 0f, 1f),
        HableInvW = 1f,
        HableX0 = 0.25f,
        HableX1 = 0.75f,
    };

    private static IEnumerable<TestCaseData> AllCurves()
    {
        for (int i = 0; i <= 10; i++)
        {
            yield return new TestCaseData(Sdr(i)).SetName($"Sdr_Tonemapper{i}");
        }

        yield return new TestCaseData(Sdr(10) with { Hdr = true, ScenePaperWhiteNits = 300f, UiBrightnessNits = 200f, PeakNits = 1000f })
            .SetName("Hdr_Gt7");
    }

    [TestCaseSource(nameof(AllCurves))]
    public void Lut_DisplaysWhatEachEntryStandsFor(SceneToneSettings settings)
    {
        var lut = new float[SceneToneCurve.DefaultLutSize];
        SceneToneCurve.BuildInverseLut(in settings, lut);

        double reachable = SceneToneCurve.Display(in settings, SceneToneCurve.MaxExposedScene / settings.Exposure);
        double floor = SceneToneCurve.Display(in settings, 0);
        int last = lut.Length - 1;
        for (int i = 0; i <= last; i++)
        {
            double wanted = Math.Pow((double)i / last, 2);
            double shown = SceneToneCurve.Display(in settings, lut[i]);
            double expected = Math.Clamp(wanted, floor, reachable);
            Assert.That(shown, Is.EqualTo(expected).Within(2e-3 + 2e-3 * expected), $"entry {i}");
            if (i > 0)
            {
                Assert.That(lut[i], Is.GreaterThanOrEqualTo(lut[i - 1]), $"entry {i} is monotonic");
            }
        }
    }

    [TestCaseSource(nameof(AllCurves))]
    public void Curves_ReachNearWhite(SceneToneSettings settings)
    {
        double reachable = SceneToneCurve.Display(in settings, SceneToneCurve.MaxExposedScene / settings.Exposure);
        Assert.That(reachable, Is.GreaterThan(0.9), "theme white must stay close to white");
    }

    [Test]
    public void Linear_IsTheExactInverse()
    {
        var s = Sdr(9);
        // Display white: exposure * x = 1.
        Assert.That(SceneToneCurve.Display(in s, 1.0 / 1.25), Is.EqualTo(1.0).Within(1e-9));
        // sRGB 0.5 (display-linear ~0.214) encodes to 0.5 when (exposure * x)^(1/2.2) = 0.5.
        double x = Math.Pow(0.5, 2.2) / 1.25;
        double linear = Math.Pow((0.5 + 0.055) / 1.055, 2.4);
        Assert.That(SceneToneCurve.Display(in s, x), Is.EqualTo(linear).Within(1e-6));
    }

    [Test]
    public void Hable_PicksTheSegmentByItsBreakpoints()
    {
        // Segment 1 doubles its input; the others pass it through. 0.5 exposed lies in segment 1.
        var s = Sdr(10) with { Hable1 = new HableSegment(0f, 0f, 2f, 1f, 0f, 1f), Exposure = 1f, Gamma = 1f };
        Assert.That(SceneToneCurve.Display(in s, 0.1), Is.EqualTo(Srgb(0.1)).Within(1e-9));
        Assert.That(SceneToneCurve.Display(in s, 0.4), Is.EqualTo(Srgb(0.8)).Within(1e-9));
        Assert.That(SceneToneCurve.Display(in s, 0.8), Is.EqualTo(Srgb(0.8)).Within(1e-9));
    }

    private static double Srgb(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
}
