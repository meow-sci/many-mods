using TerminalKit.Text.Sprites;

namespace TerminalKit.Text.Tests.Sprites;

[TestFixture]
public class SpriteFontTests
{
    private static readonly (int W, int H)[] s_sizes = [(8, 16), (9, 19), (10, 21), (17, 37)];

    private static SpriteMetrics Snapped(int w, int h) => SpriteMetrics.ForCell(w, h, h * 0.8f, pixelSnap: true);

    [Test]
    public void CoversGhosttysRanges()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SpriteFont.Covers('A'), Is.False);
            Assert.That(SpriteFont.Covers(0x2500), Is.True);
            Assert.That(SpriteFont.Covers(0x257F), Is.True);
            Assert.That(SpriteFont.Covers(0x259F), Is.True);
            Assert.That(SpriteFont.Covers(0x25A0), Is.False);
            Assert.That(SpriteFont.Covers(0x25E2), Is.True);
            Assert.That(SpriteFont.Covers(0x25FF), Is.True);
            Assert.That(SpriteFont.Covers(0x2800), Is.True);
            Assert.That(SpriteFont.Covers(0x28FF), Is.True);
            Assert.That(SpriteFont.Covers(0xE0B0), Is.True);
            Assert.That(SpriteFont.Covers(0xE0C0), Is.False);
            Assert.That(SpriteFont.Covers(0xE0D2), Is.True);
            Assert.That(SpriteFont.Covers(0xE0D4), Is.True);
            Assert.That(SpriteFont.Covers(0xF5D0), Is.True);
            Assert.That(SpriteFont.Covers(0xF60D), Is.True);
            Assert.That(SpriteFont.Covers(0x1FB93), Is.False, "unassigned");
            Assert.That(SpriteFont.Covers(0x1FBB0), Is.False);
            Assert.That(SpriteFont.Covers(0x1FBEF), Is.True);
            Assert.That(SpriteFont.Covers(0x1FBF0), Is.False);
            Assert.That(SpriteFont.Covers(0x1CD00), Is.True);
            Assert.That(SpriteFont.Covers(0x1CDE5), Is.True);
            Assert.That(SpriteFont.Covers(0x1CEAF), Is.True);
            Assert.That(SpriteFont.Covers(0x1CC20), Is.False);
        });
        Assert.That(SpriteTestUtil.Covered, Has.Length.EqualTo(1084));
    }

    [Test]
    public void DrawReturnsFalseForUncoveredCodepoints()
    {
        var rec = new PathRecorder();
        var sink = rec.AsSink();
        Assert.That(SpriteFont.Draw('A', Snapped(10, 20), ref sink), Is.False);
        Assert.That(rec.VerbCount, Is.Zero);
        Assert.That(SpriteFont.LayerCount('A'), Is.Zero);
    }

    [Test]
    public void EveryGlyphDrawsClosedContoursInsideTheCell()
    {
        var r = new CoverageRasterizer();
        foreach ((int w, int h) in new[] { (8, 16), (9, 19), (17, 37) })
        {
            foreach (bool snap in new[] { true, false })
            {
                SpriteMetrics m = SpriteMetrics.ForCell(w, h, h * 0.8f, snap);
                int padX = w / 4 + 2, padY = h / 4 + 2;
                int bw = w + 2 * padX, bh = h + 2 * padY;
                var buf = new byte[bw * bh];
                foreach (int cp in SpriteTestUtil.Covered)
                {
                    string what = $"U+{cp:X4} at {w}x{h} snap={snap}";
                    PathRecorder rec = SpriteTestUtil.Record(cp, m);
                    ReadOnlySpan<PathVerb> verbs = rec.Verbs;
                    int moves = 0, closes = 0;
                    bool open = false;
                    foreach (PathVerb v in verbs)
                    {
                        if (v == PathVerb.MoveTo)
                        {
                            Assert.That(open, Is.False, $"{what}: contour not closed before the next MoveTo");
                            open = true;
                            moves++;
                        }
                        else if (v == PathVerb.Close)
                        {
                            Assert.That(open, Is.True, what);
                            open = false;
                            closes++;
                        }
                        else
                        {
                            Assert.That(open, Is.True, $"{what}: segment outside a contour");
                        }
                    }

                    Assert.That(open, Is.False, $"{what}: last contour not closed");
                    Assert.That(closes, Is.EqualTo(moves), what);
                    if (cp != 0x2800) Assert.That(closes, Is.GreaterThan(0), $"{what}: no contour");

                    // Ink bounds, measured on a padded raster.
                    SpriteFont.Rasterize(cp, m, r, buf, bw, bh, bw, padX, padY);
                    InkBounds(buf, bw, bh, out int x0, out int y0, out int x1, out int y1);
                    if (x1 < 0) continue;
                    if (SpriteTestUtil.Overhangs(cp))
                    {
                        float ox = SpriteFont.MaxOverhang * w, oy = SpriteFont.MaxOverhang * h;
                        Assert.That(x0 - padX, Is.GreaterThanOrEqualTo(-ox), what);
                        Assert.That(y0 - padY, Is.GreaterThanOrEqualTo(-oy), what);
                        Assert.That(x1 - padX, Is.LessThan(w + ox), what);
                        Assert.That(y1 - padY, Is.LessThan(h + oy), what);
                    }
                    else
                    {
                        Assert.That(x0, Is.GreaterThanOrEqualTo(padX), what);
                        Assert.That(y0, Is.GreaterThanOrEqualTo(padY), what);
                        Assert.That(x1, Is.LessThan(padX + w), what);
                        Assert.That(y1, Is.LessThan(padY + h), what);
                    }
                }
            }
        }
    }

    /// <summary>Bounds of pixels with more than a trace of coverage (float noise at clipped edges is ignored).</summary>
    private static void InkBounds(byte[] buf, int w, int h, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = y0 = int.MaxValue;
        x1 = y1 = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (buf[y * w + x] <= 1) continue;
                x0 = Math.Min(x0, x);
                y0 = Math.Min(y0, y);
                x1 = Math.Max(x1, x);
                y1 = Math.Max(y1, y);
            }
        }
    }

    [Test]
    public void BoxDrawingLinesJoinAcrossCells([ValueSource(nameof(SizeIndices))] int sizeIndex)
    {
        (int w, int h) = s_sizes[sizeIndex];
        SpriteMetrics m = Snapped(w, h);
        int t = (int)m.LightThickness;
        byte[] horizontal = SpriteTestUtil.RasterCell(0x2500, m);
        byte[] vertical = SpriteTestUtil.RasterCell(0x2502, m);
        byte[] cross = SpriteTestUtil.RasterCell(0x253C, m);

        // Crisp: whole pixels only.
        foreach (byte b in horizontal) Assert.That(b is 0 or 255, Is.True);
        foreach (byte b in vertical) Assert.That(b is 0 or 255, Is.True);
        foreach (byte b in cross) Assert.That(b is 0 or 255, Is.True);

        // ─ touches both edges on the same rows, exactly t pixels tall.
        var rows = SpriteTestUtil.FullRowsInColumn(horizontal, w, h, 0);
        Assert.That(rows.First, Is.GreaterThanOrEqualTo(0));
        Assert.That(rows.Last - rows.First + 1, Is.EqualTo(t));
        Assert.That(SpriteTestUtil.FullRowsInColumn(horizontal, w, h, w - 1), Is.EqualTo(rows));

        // │ touches top and bottom on the same columns, exactly t pixels wide.
        var cols = SpriteTestUtil.FullColumnsInRow(vertical, w, 0);
        Assert.That(cols.First, Is.GreaterThanOrEqualTo(0));
        Assert.That(cols.Last - cols.First + 1, Is.EqualTo(t));
        Assert.That(SpriteTestUtil.FullColumnsInRow(vertical, w, h - 1), Is.EqualTo(cols));

        // ┼'s arms sit on the same rows and columns.
        Assert.That(SpriteTestUtil.FullRowsInColumn(cross, w, h, 0), Is.EqualTo(rows));
        Assert.That(SpriteTestUtil.FullRowsInColumn(cross, w, h, w - 1), Is.EqualTo(rows));
        Assert.That(SpriteTestUtil.FullColumnsInRow(cross, w, 0), Is.EqualTo(cols));
        Assert.That(SpriteTestUtil.FullColumnsInRow(cross, w, h - 1), Is.EqualTo(cols));

        // The rounded corner ╭ meets │ below and ─ to the right on the same pixels.
        byte[] arc = SpriteTestUtil.RasterCell(0x256D, m);
        var arcCols = FullOrPartialColumnsInRow(arc, w, h - 1);
        Assert.That(arcCols, Is.EqualTo(cols));
        var arcRows = FullOrPartialRowsInColumn(arc, w, h, w - 1);
        Assert.That(arcRows, Is.EqualTo(rows));
    }

    public static IEnumerable<int> SizeIndices() => Enumerable.Range(0, s_sizes.Length);

    private static (int, int) FullOrPartialColumnsInRow(byte[] buf, int w, int y)
    {
        int first = -1, last = -1;
        for (int x = 0; x < w; x++)
        {
            if (buf[y * w + x] < 250) continue;
            if (first < 0) first = x;
            last = x;
        }

        return (first, last);
    }

    private static (int, int) FullOrPartialRowsInColumn(byte[] buf, int w, int h, int x)
    {
        int first = -1, last = -1;
        for (int y = 0; y < h; y++)
        {
            if (buf[y * w + x] < 250) continue;
            if (first < 0) first = y;
            last = y;
        }

        return (first, last);
    }

    [Test]
    public void HeavyAndDoubleLinesAlsoTouchBothEdges([ValueSource(nameof(SizeIndices))] int sizeIndex)
    {
        (int w, int h) = s_sizes[sizeIndex];
        SpriteMetrics m = Snapped(w, h);
        foreach (int cp in new[] { 0x2501, 0x2550 })
        {
            byte[] buf = SpriteTestUtil.RasterCell(cp, m);
            for (int y = 0; y < h; y++)
            {
                Assert.That(buf[y * w], Is.EqualTo(buf[y * w + w - 1]), $"U+{cp:X4} row {y}");
            }
        }

        foreach (int cp in new[] { 0x2503, 0x2551 })
        {
            byte[] buf = SpriteTestUtil.RasterCell(cp, m);
            for (int x = 0; x < w; x++)
            {
                Assert.That(buf[x], Is.EqualTo(buf[(h - 1) * w + x]), $"U+{cp:X4} column {x}");
            }
        }
    }

    [Test]
    public void BrailleDotsFollowGhosttysLayout()
    {
        SpriteMetrics m = Snapped(10, 20);
        byte[] all = SpriteTestUtil.RasterCell(0x28FF, m);
        int[] xs = [1, 6];
        int[] ys = [1, 6, 11, 16];
        for (int y = 0; y < 20; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                bool inDot = xs.Any(dx => x >= dx && x < dx + 2) && ys.Any(dy => y >= dy && y < dy + 2);
                Assert.That(all[y * 10 + x], Is.EqualTo(inDot ? 255 : 0), $"({x},{y})");
            }
        }

        // ⠁ is dot 1 only, ⢀ is dot 8 only.
        byte[] dot1 = SpriteTestUtil.RasterCell(0x2801, m);
        Assert.That(dot1.Count(b => b == 255), Is.EqualTo(4));
        Assert.That(dot1[1 * 10 + 1], Is.EqualTo(255));
        byte[] dot8 = SpriteTestUtil.RasterCell(0x2880, m);
        Assert.That(dot8.Count(b => b == 255), Is.EqualTo(4));
        Assert.That(dot8[16 * 10 + 6], Is.EqualTo(255));

        PathRecorder blank = SpriteTestUtil.Record(0x2800, m);
        Assert.That(blank.VerbCount, Is.Zero);
    }

    [Test]
    public void QuadrantsAndEighthBlocksHaveExactExtents()
    {
        SpriteMetrics m = Snapped(9, 19);
        AssertFilledRect(0x2598, m, 0, 0, 5, 10); // ▘ (Ghostty's min/max rounding: halves overlap by one on odd sizes)
        AssertFilledRect(0x2597, m, 4, 9, 9, 19); // ▗
        AssertFilledRect(0x2580, m, 0, 0, 9, 10); // ▀ round(9.5) = 10
        AssertFilledRect(0x2584, m, 0, 9, 9, 19); // ▄
        AssertFilledRect(0x2581, m, 0, 17, 9, 19); // ▁ round(2.375) = 2
        AssertFilledRect(0x2587, m, 0, 2, 9, 19); // ▇ round(16.625) = 17
        AssertFilledRect(0x258F, m, 0, 0, 1, 19); // ▏ round(1.125) = 1
        AssertFilledRect(0x2589, m, 0, 0, 8, 19); // ▉ round(7.875) = 8
        AssertFilledRect(0x2590, m, 4, 0, 9, 19); // ▐ w - round(4.5)
        AssertFilledRect(0x2594, m, 0, 0, 9, 2); // ▔
        AssertFilledRect(0x2595, m, 8, 0, 9, 19); // ▕
        AssertFilledRect(0x2588, m, 0, 0, 9, 19); // █

        byte[] checker = SpriteTestUtil.RasterCell(0x259A, m); // ▚ = ▘ + ▗
        Assert.That(checker[0], Is.EqualTo(255));
        Assert.That(checker[18 * 9 + 8], Is.EqualTo(255));
        Assert.That(checker[8], Is.EqualTo(0));
        Assert.That(checker[18 * 9], Is.EqualTo(0));
    }

    private static void AssertFilledRect(int cp, in SpriteMetrics m, int x0, int y0, int x1, int y1)
    {
        int w = (int)m.CellWidth, h = (int)m.CellHeight;
        byte[] buf = SpriteTestUtil.RasterCell(cp, m);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool inside = x >= x0 && x < x1 && y >= y0 && y < y1;
                Assert.That(buf[y * w + x], Is.EqualTo(inside ? 255 : 0), $"U+{cp:X4} ({x},{y})");
            }
        }
    }

    [Test]
    public void ShadesUseGhosttysAlpha()
    {
        SpriteMetrics m = Snapped(10, 20);
        Assert.Multiple(() =>
        {
            Assert.That(SpriteTestUtil.RasterCell(0x2591, m).Distinct(), Is.EqualTo(new byte[] { 0x40 }));
            Assert.That(SpriteTestUtil.RasterCell(0x2592, m).Distinct(), Is.EqualTo(new byte[] { 0x80 }));
            Assert.That(SpriteTestUtil.RasterCell(0x2593, m).Distinct(), Is.EqualTo(new byte[] { 0xC0 }));
            Assert.That(SpriteFont.CoverageAlpha(0x2592), Is.EqualTo(128f / 255f));
            Assert.That(SpriteFont.CoverageAlpha(0x2500), Is.EqualTo(1f));
            Assert.That(SpriteFont.LayerCount(0x2592), Is.EqualTo(1));
        });

        // 🮑: medium shade with a solid upper half, as two layers.
        Assert.That(SpriteFont.LayerCount(0x1FB91), Is.EqualTo(2));
        byte[] mixed = SpriteTestUtil.RasterCell(0x1FB91, m);
        for (int y = 0; y < 20; y++)
        {
            Assert.That(mixed[y * 10 + 3], Is.EqualTo(y < 10 ? 255 : 0x80), $"row {y}");
        }
    }

    [Test]
    public void ContinuousMetricsKeepTheProportions()
    {
        SpriteMetrics m = SpriteMetrics.ForCell(10, 20, 16, 1f, pixelSnap: false);
        Assert.That(m.LightThickness, Is.EqualTo(1f));
        byte[] line = SpriteTestUtil.RasterCell(0x2500, m);
        // (20 - 1) / 2 = 9.5: the line straddles rows 9 and 10.
        Assert.That(line[9 * 10 + 4], Is.InRange(127, 128));
        Assert.That(line[10 * 10 + 4], Is.InRange(127, 128));
        Assert.That(line[8 * 10 + 4], Is.Zero);

        SpriteMetrics snapped = SpriteMetrics.ForCell(10, 20, 16, 1f, pixelSnap: true);
        byte[] crisp = SpriteTestUtil.RasterCell(0x2500, snapped);
        Assert.That(crisp[9 * 10 + 4], Is.EqualTo(255));
        Assert.That(crisp[10 * 10 + 4], Is.Zero);
    }

    [Test]
    public void MetricsDeriveThicknessLikeGhostty()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SpriteMetrics.ForCell(9, 19, 15, 1.3f, true).LightThickness, Is.EqualTo(2f));
            Assert.That(SpriteMetrics.ForCell(9, 19, 15, 0.4f, true).LightThickness, Is.EqualTo(1f));
            Assert.That(SpriteMetrics.ForCell(9, 19, 15, 2f, true).HeavyThickness, Is.EqualTo(4f));
            Assert.That(SpriteMetrics.ForCell(9.4f, 18.6f, 15, true).CellWidth, Is.EqualTo(9f));
            Assert.That(SpriteMetrics.ForCell(9, 16, 13, true).LightThickness, Is.EqualTo(1f));
            Assert.That(SpriteMetrics.ForCell(17, 37, 30, true).LightThickness, Is.EqualTo(2f));
        });
    }

    [Test]
    public void MirroredPowerlineGlyphsMirror()
    {
        SpriteMetrics m = Snapped(10, 20);
        byte[] right = SpriteTestUtil.RasterCell(0xE0B4, m);
        byte[] left = SpriteTestUtil.RasterCell(0xE0B6, m);
        for (int y = 0; y < 20; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                Assert.That(left[y * 10 + x], Is.EqualTo(right[y * 10 + 9 - x]).Within(1), $"({x},{y})");
            }
        }
    }

    [Test]
    public void DrawingAndRasterizingAllocatesNothingWhenWarm()
    {
        var r = new CoverageRasterizer();
        var rec = new PathRecorder();
        SpriteMetrics snapped = Snapped(17, 37);
        SpriteMetrics smooth = SpriteMetrics.ForCell(17, 37, 30, pixelSnap: false);
        int pad = 10, bw = 17 + 2 * pad, bh = 37 + 2 * pad;
        var buf = new byte[bw * bh];
        int[] cps = SpriteTestUtil.Covered;

        void Pass()
        {
            for (int i = 0; i < cps.Length; i++)
            {
                SpriteFont.Rasterize(cps[i], snapped, r, buf, bw, bh, bw, pad, pad);
                SpriteFont.Rasterize(cps[i], smooth, r, buf, bw, bh, bw, pad, pad);
                rec.Clear();
                var sink = rec.AsSink();
                SpriteFont.Draw(cps[i], smooth, ref sink);
                _ = SpriteFont.Covers(cps[i]);
                _ = SpriteFont.CoverageAlpha(cps[i]);
            }
        }

        Pass();
        long before = GC.GetAllocatedBytesForCurrentThread();
        Pass();
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.That(after - before, Is.Zero);
    }
}
