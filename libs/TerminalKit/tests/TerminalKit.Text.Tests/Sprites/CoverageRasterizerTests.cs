using TerminalKit.Text.Sprites;

namespace TerminalKit.Text.Tests.Sprites;

[TestFixture]
public class CoverageRasterizerTests
{
    private static void Rect(CoverageRasterizer r, float x0, float y0, float x1, float y1, bool reverse = false)
    {
        r.MoveTo(x0, y0);
        if (!reverse)
        {
            r.LineTo(x1, y0);
            r.LineTo(x1, y1);
            r.LineTo(x0, y1);
        }
        else
        {
            r.LineTo(x0, y1);
            r.LineTo(x1, y1);
            r.LineTo(x1, y0);
        }

        r.Close();
    }

    private static byte[] Render(CoverageRasterizer r, int w, int h)
    {
        var buf = new byte[w * h];
        r.Render(buf, w);
        return buf;
    }

    [Test]
    public void PixelAlignedRectIsExact()
    {
        var r = new CoverageRasterizer();
        r.Reset(10, 8);
        Rect(r, 2, 1, 7, 6);
        byte[] buf = Render(r, 10, 8);
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                bool inside = x >= 2 && x < 7 && y >= 1 && y < 6;
                Assert.That(buf[y * 10 + x], Is.EqualTo(inside ? 255 : 0), $"pixel ({x},{y})");
            }
        }
    }

    [Test]
    public void RectTouchingAndExceedingTheEdgesIsExact()
    {
        var r = new CoverageRasterizer();
        r.Reset(6, 5);
        Rect(r, -3, -2, 9, 3);
        byte[] buf = Render(r, 6, 5);
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 6; x++)
            {
                Assert.That(buf[y * 6 + x], Is.EqualTo(y < 3 ? 255 : 0), $"pixel ({x},{y})");
            }
        }
    }

    [Test]
    public void HalfPixelEdgeGivesHalfCoverage()
    {
        var r = new CoverageRasterizer();
        r.Reset(8, 4);
        Rect(r, 2.5f, 0, 6, 4);
        byte[] buf = Render(r, 8, 4);
        Assert.That(buf[1 * 8 + 2], Is.InRange(127, 128));
        Assert.That(buf[1 * 8 + 3], Is.EqualTo(255));
        Assert.That(buf[1 * 8 + 1], Is.EqualTo(0));
        Assert.That(buf[1 * 8 + 6], Is.EqualTo(0));

        r.Reset(4, 8);
        Rect(r, 0, 1.5f, 4, 5.5f);
        buf = Render(r, 4, 8);
        Assert.That(buf[1 * 4 + 1], Is.InRange(127, 128));
        Assert.That(buf[5 * 4 + 1], Is.InRange(127, 128));
        Assert.That(buf[3 * 4 + 1], Is.EqualTo(255));
    }

    [Test]
    public void TriangleCoverageSumsToItsArea()
    {
        var r = new CoverageRasterizer();
        r.Reset(20, 20);
        r.MoveTo(1.3f, 2.7f);
        r.LineTo(18.1f, 5.2f);
        r.LineTo(7.9f, 17.6f);
        r.Close();
        byte[] buf = Render(r, 20, 20);
        double sum = 0;
        foreach (byte b in buf) sum += b / 255.0;
        double area = 0.5 * Math.Abs((18.1 - 1.3) * (17.6 - 2.7) - (7.9 - 1.3) * (5.2 - 2.7));
        Assert.That(sum, Is.EqualTo(area).Within(0.2));
    }

    [Test]
    public void CircleCoverageMatchesItsArea()
    {
        var r = new CoverageRasterizer();
        r.Reset(32, 32);
        // Four cubic quarter arcs, radius 12 around (16, 16).
        const float k = 0.5522847f * 12f;
        r.MoveTo(28, 16);
        r.CubicTo(28, 16 + k, 16 + k, 28, 16, 28);
        r.CubicTo(16 - k, 28, 4, 16 + k, 4, 16);
        r.CubicTo(4, 16 - k, 16 - k, 4, 16, 4);
        r.CubicTo(16 + k, 4, 28, 16 - k, 28, 16);
        r.Close();
        byte[] buf = Render(r, 32, 32);
        double sum = 0;
        foreach (byte b in buf) sum += b / 255.0;
        // Flattening inscribes chords, losing about (2/3) * tolerance * perimeter.
        Assert.That(sum, Is.EqualTo(Math.PI * 144).Within(1.5));
    }

    [Test]
    public void OverlappingContoursDoNotCancel()
    {
        var r = new CoverageRasterizer();
        r.Reset(10, 4);
        Rect(r, 0, 0, 6, 4);
        Rect(r, 3, 0, 9, 4);
        byte[] buf = Render(r, 10, 4);
        for (int x = 0; x < 9; x++) Assert.That(buf[2 * 10 + x], Is.EqualTo(255), $"x={x}");
        Assert.That(buf[2 * 10 + 9], Is.EqualTo(0));

        // Same overlap with opposite directions (both are still "inside" by non-zero only where the
        // winding is not zero: the overlap cancels, which is the non-zero rule for opposite windings).
        r.Reset(10, 4);
        Rect(r, 0, 0, 6, 4);
        Rect(r, 3, 0, 9, 4, reverse: true);
        buf = Render(r, 10, 4);
        Assert.That(buf[2 * 10 + 1], Is.EqualTo(255));
        Assert.That(buf[2 * 10 + 4], Is.EqualTo(0));
        Assert.That(buf[2 * 10 + 7], Is.EqualTo(255));
    }

    [Test]
    public void ReversedInnerContourMakesAHole()
    {
        var r = new CoverageRasterizer();
        r.Reset(10, 10);
        Rect(r, 1, 1, 9, 9);
        Rect(r, 3, 3, 7, 7, reverse: true);
        byte[] buf = Render(r, 10, 10);
        Assert.That(buf[5 * 10 + 5], Is.EqualTo(0));
        Assert.That(buf[5 * 10 + 2], Is.EqualTo(255));
        Assert.That(buf[2 * 10 + 5], Is.EqualTo(255));
    }

    [Test]
    public void OriginTranslatesAndMaxBlendKeepsTheLarger()
    {
        var r = new CoverageRasterizer();
        var buf = new byte[6 * 6];
        r.Reset(6, 6, 2, 2);
        Rect(r, 0, 0, 2, 2);
        r.Render(buf, 6, 0.5f);
        Assert.That(buf[2 * 6 + 2], Is.EqualTo(128));
        Assert.That(buf[1 * 6 + 1], Is.EqualTo(0));

        r.Reset(6, 6);
        Rect(r, 0, 0, 3, 3);
        r.Render(buf, 6, 0.25f, CoverageBlend.Max);
        Assert.That(buf[2 * 6 + 2], Is.EqualTo(128));
        Assert.That(buf[0], Is.EqualTo(64));
    }

    [Test]
    public void QuadraticsAreFilled()
    {
        var r = new CoverageRasterizer();
        r.Reset(20, 20);
        r.MoveTo(0, 20);
        r.QuadTo(10, -20, 20, 20);
        r.Close();
        byte[] buf = Render(r, 20, 20);
        double sum = 0;
        foreach (byte b in buf) sum += b / 255.0;
        // Area under a parabola segment: 2/3 of its bounding box (20 x 20).
        Assert.That(sum, Is.EqualTo(20.0 * 20.0 * 2.0 / 3.0).Within(0.5));
    }
}
