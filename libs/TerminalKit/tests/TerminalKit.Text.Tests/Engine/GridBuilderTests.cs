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
}
