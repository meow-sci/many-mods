using TerminalKit.Model;
using TerminalKit.Text.Grid;

namespace TerminalKit.Text.Tests.Engine;

[TestFixture]
public class GridBuilderTests
{
    private static readonly RgbaColor Fg = new(220, 220, 220);
    private static readonly RgbaColor Bg = new(20, 20, 30);

    private static TerminalFrame Frame(int cols, int rows, params string[] lines)
    {
        var frame = new TerminalFrame(cols, rows);
        frame.Colors.DefaultBackground = Bg;
        frame.Colors.DefaultForeground = Fg;
        frame.Colors.Cursor = new RgbaColor(255, 200, 0);
        long version = 1;
        for (int r = 0; r < rows; r++)
        {
            var row = frame.RowData[r];
            string line = r < lines.Length ? lines[r] : string.Empty;
            var e = System.Globalization.StringInfo.GetTextElementEnumerator(line);
            int c = 0;
            while (e.MoveNext() && c < cols)
            {
                string g = (string)e.Current;
                bool wide = char.ConvertToUtf32(g, 0) >= 0x1F000 || g[0] is >= '一' and <= '鿿';
                row.Cells[c] = new FrameCell { Grapheme = g, Fg = Fg, Bg = Bg, Width = wide ? CellWidth.Wide : CellWidth.Narrow };
                if (wide && c + 1 < cols)
                {
                    row.Cells[c + 1] = new FrameCell { Fg = Fg, Bg = Bg, Width = CellWidth.Spacer };
                    c++;
                }

                c++;
            }

            for (; c < cols; c++)
            {
                row.Cells[c] = new FrameCell { Fg = Fg, Bg = Bg };
            }

            row.Version = version++;
        }

        frame.Cursor = new CursorState { X = 0, Y = rows - 1, Visible = true, Shape = CursorShape.Block };
        return frame;
    }

    [Test]
    public void BuildsBackgroundsFirstThenGlyphsAndCursor()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(20, 3, "hello ── \U0001F600", "a -> b");
        frame.RowData[0].Cells[0].Bg = new RgbaColor(200, 0, 0);
        frame.RowData[0].Version = 100;

        Assert.That(builder.Build(frame, TestFonts.Options(), new GridStyle()), Is.True);
        var geo = builder.Geometry;
        var all = geo.AsSpan().ToArray();
        Assert.That(geo.BackgroundCount, Is.EqualTo(1), "one red background run");
        Assert.That(all[0].Flags & 0xF, Is.EqualTo((uint)GridInstanceKind.Solid));
        Assert.That(all.Skip(geo.BackgroundCount).Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Mask), Is.GreaterThanOrEqualTo(5 + 2 + 3));
        Assert.That(all.Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Color), Is.EqualTo(1), "the emoji");
        Assert.That(geo.Width, Is.EqualTo(20 * geo.CellWidth));
        // The block cursor is drawn last: a solid quad at row 2, col 0.
        var cursor = all.Last(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Solid);
        Assert.That(cursor.Y0, Is.EqualTo(2 * geo.CellHeight));
    }

    [Test]
    public void UnchangedFramesCostNothingAndAllocateNothing()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(80, 24, "the quick brown fox -> jumps != over", "│ box │", "⣿⡇ braille");
        var options = TestFonts.Options();
        var style = new GridStyle();
        builder.Build(frame, options, style);
        long version = builder.Geometry.Version;

        // Warm up, then measure.
        builder.Build(frame, options, style);
        bool anyChange = false;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            anyChange |= builder.Build(frame, options, style);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(anyChange, Is.False);
        Assert.That(allocated, Is.EqualTo(0), "steady-state frames allocate nothing");
        Assert.That(builder.Geometry.Version, Is.EqualTo(version));
    }

    [Test]
    public void OnlyChangedRowsAreRebuiltWithoutAllocating()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(80, 24, "line one", "line two", "line three");
        var options = TestFonts.Options();
        var style = new GridStyle();
        builder.Build(frame, options, style);

        frame.RowData[1].Cells[0].Grapheme = "L";
        frame.RowData[1].Version = 1000;
        builder.Build(frame, options, style); // warm the new glyph
        frame.RowData[1].Cells[0].Grapheme = "l";
        frame.RowData[1].Version = 1001;

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool changed = builder.Build(frame, options, style);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(changed, Is.True);
        Assert.That(builder.RowsRebuilt, Is.EqualTo(1));
        Assert.That(allocated, Is.EqualTo(0), "rebuilding a warm row allocates nothing");
    }

    [Test]
    public void CursorBlinkAndFocusRebuildNoRows()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(80, 24, "line one", "line two", "line three");
        frame.Cursor = frame.Cursor with { Blinking = true };
        var options = TestFonts.Options();
        builder.Build(frame, options, new GridStyle { CursorBlinkOn = true, Focused = true });
        long version = builder.Geometry.Version;

        // Blink off: the cursor disappears (the geometry changes) but no row is rebuilt.
        builder.Build(frame, options, new GridStyle { CursorBlinkOn = false, Focused = true });
        Assert.That(builder.RowsRebuilt, Is.EqualTo(0));
        Assert.That(builder.Geometry.Version, Is.Not.EqualTo(version));

        builder.Build(frame, options, new GridStyle { CursorBlinkOn = true, Focused = false });
        Assert.That(builder.RowsRebuilt, Is.EqualTo(0));
    }

    [Test]
    public void LigaturesBreakAtTheCursor()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(10, 1, "->");
        frame.Cursor = new CursorState { X = 5, Y = 0, Visible = true, Shape = CursorShape.Bar };
        builder.Build(frame, TestFonts.Options(), new GridStyle());
        var ligated = builder.Geometry.AsSpan().ToArray().Where(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Mask).Select(i => (i.U0, i.V0)).ToArray();

        frame.Cursor = new CursorState { X = 1, Y = 0, Visible = true, Shape = CursorShape.Bar };
        builder.Build(frame, TestFonts.Options(), new GridStyle());
        var split = builder.Geometry.AsSpan().ToArray().Where(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Mask).Select(i => (i.U0, i.V0)).ToArray();

        Assert.That(split, Is.Not.EqualTo(ligated), "the cursor on '>' shows the plain glyphs");
    }

    [Test]
    public void WorldSurfaceUsesVectorGlyphs()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.World);
        var frame = Frame(20, 2, "Hi ─ \U0001F600");
        Assert.That(builder.Build(frame, TestFonts.Options(), new GridStyle { FillBackground = true }), Is.True);
        var all = builder.Geometry.AsSpan().ToArray();
        Assert.That(all[0].X1, Is.EqualTo(builder.Geometry.Width), "default background fill first");
        Assert.That(all.Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Outline), Is.EqualTo(3), "H, i and the box line");
        Assert.That(all.Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Paint), Is.EqualTo(1), "the emoji");
        Assert.That(all.Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Mask), Is.EqualTo(0));
        var h = all.First(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Outline);
        Assert.That(h.U1, Is.GreaterThan(h.U0));
        Assert.That(h.V0, Is.GreaterThan(h.V1), "em space is y-up");
    }

    [Test]
    public void FillPadding_ExtendsTheUnclippedFill()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.World);
        var frame = Frame(4, 2, "ab");
        Assert.That(builder.Build(frame, TestFonts.Options(), new GridStyle { FillBackground = true }), Is.True);
        var plain = builder.Geometry.AsSpan()[0];
        Assert.That(plain.Flags & (uint)GridInstanceFlags.NoClip, Is.EqualTo(0u), "an unpadded fill stays clipped");

        Assert.That(builder.Build(frame, TestFonts.Options(), new GridStyle { FillBackground = true, FillPaddingX = 7f, FillPaddingY = 3f }), Is.True,
            "a padding change rebuilds");
        var fill = builder.Geometry.AsSpan()[0];
        Assert.That(fill.X0, Is.EqualTo(-7f));
        Assert.That(fill.Y0, Is.EqualTo(-3f));
        Assert.That(fill.X1, Is.EqualTo(builder.Geometry.Width + 7f));
        Assert.That(fill.Y1, Is.EqualTo(builder.Geometry.Height + 3f));
        Assert.That(fill.Flags & (uint)GridInstanceFlags.NoClip, Is.Not.EqualTo(0u), "the bars lie outside the clip rect");
    }

    [Test]
    public void DecorationsAreSolidQuadsInsideTheCell()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(10, 1, "ab");
        frame.RowData[0].Cells[0].Underline = UnderlineStyle.Double;
        frame.RowData[0].Cells[1].Underline = UnderlineStyle.Curly;
        frame.RowData[0].Cells[1].Flags = CellFlags.Strikethrough;
        frame.Cursor.Visible = false;
        builder.Build(frame, TestFonts.Options(), new GridStyle());
        var all = builder.Geometry.AsSpan().ToArray();
        float ch = builder.Geometry.CellHeight;
        Assert.That(all.Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Curly), Is.EqualTo(1));
        Assert.That(all.Count(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Solid), Is.EqualTo(3), "two underline strokes and a strikethrough");
        Assert.That(all.All(i => i.Y1 <= ch + 0.01f && i.Y0 >= -0.01f), Is.True);
    }

    private static ImagePlacement Placement(int id, int col, int row, int cols, int rows, int z = 0) => new()
    {
        ImageId = id, Col = col, Row = row, WidthCells = cols, HeightCells = rows, Z = z,
        ImageWidth = 100, ImageHeight = 50,
    };

    [Test]
    public void ImagesLandInTheirZLayersAsSeparateRuns()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(20, 6, "text over images");
        frame.RowData[0].Cells[0].Bg = new RgbaColor(200, 0, 0);
        frame.RowData[0].Version = 50;
        frame.ImagePlacements =
        [
            Placement(3, 0, 0, 4, 2, z: 5),
            Placement(1, 0, 0, 4, 2, z: GridBuilder.BelowBackgroundZ - 1),
            Placement(2, 0, 0, 4, 2, z: -1),
            Placement(4, 0, 0, 4, 2, z: 1),
        ];
        builder.Build(frame, TestFonts.Options(), new GridStyle { ForegroundOpacity = 0.5f });
        var geo = builder.Geometry;
        var all = geo.AsSpan().ToArray();
        var kinds = all.Select(i => (GridInstanceKind)(i.Flags & 0xF)).ToArray();
        int[] imageAt = Enumerable.Range(0, all.Length).Where(i => kinds[i] == GridInstanceKind.Image).ToArray();
        Assert.That(geo.ImageCount, Is.EqualTo(4));
        Assert.That(imageAt.Select(i => all[i].Data), Is.EqualTo(new uint[] { 1, 2, 4, 3 }), "layer, then z order");

        int firstBg = Array.FindIndex(all, i => (i.Flags & 0xF) == 0 && i.Color == GridBuilder.Pack(new RgbaColor(200, 0, 0), 1f));
        int firstGlyph = Array.FindIndex(kinds, k => k == GridInstanceKind.Mask);
        Assert.That(imageAt[0], Is.LessThan(firstBg), "z < INT32_MIN/2: under the cell backgrounds");
        Assert.That(imageAt[1], Is.GreaterThan(firstBg).And.LessThan(firstGlyph), "z < 0: between backgrounds and text");
        Assert.That(imageAt[2], Is.GreaterThan(firstGlyph), "z >= 0: over the text");
        Assert.That(all[imageAt[0]].Color >> 24, Is.EqualTo(128u), "foreground opacity applies");

        var runs = geo.Runs.ToArray();
        Assert.That(runs.Where(r => r.IsImage).Select(r => r.ImageId), Is.EqualTo(new[] { 1, 2, 4, 3 }));
        Assert.That(runs.Sum(r => r.Count), Is.EqualTo(geo.Count), "runs cover every instance once");
        for (int i = 1; i < runs.Length; i++)
        {
            Assert.That(runs[i].First, Is.EqualTo(runs[i - 1].First + runs[i - 1].Count));
        }
    }

    [Test]
    public void ImageQuadsFollowPixelSizeCropAndClip()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(10, 4);
        var m = engine.GetFontSet(TestFonts.Options()).Metrics;
        frame.ImagePlacements =
        [
            // Natural size: 30 x 20 terminal pixels with 10 x 20 terminal cells = 3 cells by 1 cell.
            new ImagePlacement
            {
                ImageId = 7, Col = 1, Row = 1, WidthCells = 3, HeightCells = 1, PixelWidth = 30, PixelHeight = 20,
                CellPixelWidth = 10, CellPixelHeight = 20, ImageWidth = 30, ImageHeight = 20,
                SrcX = 15, SrcWidth = 15,
            },
            // Scrolled half above the top: clipped, with the source cropped to match.
            Placement(8, 0, -1, 2, 2),
        ];
        builder.Build(frame, TestFonts.Options(), new GridStyle());
        var images = builder.Geometry.AsSpan().ToArray().Where(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Image).ToArray();
        var a = images.Single(i => i.Data == 7);
        Assert.That(a.X0, Is.EqualTo(m.CellWidth));
        Assert.That(a.X1 - a.X0, Is.EqualTo(3 * m.CellWidth).Within(1e-3));
        Assert.That(a.Y1 - a.Y0, Is.EqualTo(m.CellHeight).Within(1e-3));
        Assert.That((a.U0, a.U1, a.V0, a.V1), Is.EqualTo((0.5f, 1f, 0f, 1f)));

        var b = images.Single(i => i.Data == 8);
        Assert.That(b.Y0, Is.EqualTo(0f));
        Assert.That(b.Y1, Is.EqualTo(m.CellHeight).Within(1e-3));
        Assert.That(b.V0, Is.EqualTo(0.5f).Within(1e-5), "top half cropped away");
        Assert.That(b.V1, Is.EqualTo(1f).Within(1e-5));
    }

    [Test]
    public void ImageInCellOffsetMovesTheQuadInCellPixels()
    {
        // kitty X=/Y=: kittybrowser lays every changed rectangle at a pixel offset inside a cell.
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(10, 4);
        var m = engine.GetFontSet(TestFonts.Options()).Metrics;
        frame.ImagePlacements =
        [
            new ImagePlacement
            {
                ImageId = 9, Col = 2, Row = 1, WidthCells = 1, HeightCells = 1, PixelWidth = 4, PixelHeight = 6,
                CellPixelWidth = 10, CellPixelHeight = 20, ImageWidth = 4, ImageHeight = 6,
                OffsetX = 5, OffsetY = 10,
            },
        ];
        builder.Build(frame, TestFonts.Options(), new GridStyle());
        var q = builder.Geometry.AsSpan().ToArray().Single(i => (i.Flags & 0xF) == (uint)GridInstanceKind.Image);
        float sx = m.CellWidth / 10f, sy = m.CellHeight / 20f;
        Assert.That(q.X0, Is.EqualTo(2 * m.CellWidth + 5 * sx).Within(1e-3));
        Assert.That(q.Y0, Is.EqualTo(m.CellHeight + 10 * sy).Within(1e-3));
        Assert.That(q.X1 - q.X0, Is.EqualTo(4 * sx).Within(1e-3));
        Assert.That(q.Y1 - q.Y0, Is.EqualTo(6 * sy).Within(1e-3));
    }

    [Test]
    public void SamePlacementsInANewArrayRebuildNothing()
    {
        using var engine = TestFonts.Engine();
        var builder = new GridBuilder(engine, GridSurface.Screen);
        var frame = Frame(20, 4, "hi");
        var options = TestFonts.Options();
        var style = new GridStyle();
        frame.ImagePlacements = [Placement(1, 0, 0, 4, 2)];
        Assert.That(builder.Build(frame, options, style), Is.True);
        frame.ImagePlacements = [Placement(1, 0, 0, 4, 2)]; // the surface re-scanned: same contents
        Assert.That(builder.Build(frame, options, style), Is.False);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool changed = builder.Build(frame, options, style);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(changed, Is.False);
        Assert.That(allocated, Is.EqualTo(0));

        frame.ImagePlacements = [Placement(1, 0, 1, 4, 2)]; // moved (scrolled)
        Assert.That(builder.Build(frame, options, style), Is.True);
        Assert.That(builder.RowsRebuilt, Is.EqualTo(0), "moving an image rebuilds no text");
        frame.ImagePlacements = [];
        Assert.That(builder.Build(frame, options, style), Is.True);
        Assert.That(builder.Geometry.ImageCount, Is.EqualTo(0));
        Assert.That(builder.Geometry.RunCount, Is.EqualTo(1));
    }
}
