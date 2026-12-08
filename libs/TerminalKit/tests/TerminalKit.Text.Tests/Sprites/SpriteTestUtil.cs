using TerminalKit.Text.Sprites;

namespace TerminalKit.Text.Tests.Sprites;

/// <summary>Shared helpers for the sprite tests.</summary>
internal static class SpriteTestUtil
{
    /// <summary>Every codepoint the sprite font covers, in ascending order.</summary>
    public static readonly int[] Covered = BuildCovered();

    /// <summary>Glyphs whose ink may overhang the cell slightly, as in Ghostty (diagonals, rounded corners).</summary>
    public static bool Overhangs(int cp) =>
        cp is >= 0x256D and <= 0x2573
            or >= 0xF5D6 and <= 0xF5ED
            or 0xE0B1 or 0xE0B3 or 0xE0B9 or 0xE0BB or 0xE0BD or 0xE0BF
            or >= 0x1FBA0 and <= 0x1FBAE
            or >= 0x1FBD0 and <= 0x1FBDF;

    private static int[] BuildCovered()
    {
        var list = new List<int>();
        for (int cp = 0; cp <= 0x1FFFF; cp++)
        {
            if (SpriteFont.Covers(cp)) list.Add(cp);
        }

        return list.ToArray();
    }

    /// <summary>Rasterizes a glyph (all layers, alpha baked) into a buffer exactly the cell's size.</summary>
    public static byte[] RasterCell(int cp, in SpriteMetrics m, CoverageRasterizer? r = null)
    {
        int w = (int)m.CellWidth, h = (int)m.CellHeight;
        var buf = new byte[w * h];
        SpriteFont.Rasterize(cp, m, r ?? new CoverageRasterizer(), buf, w, h, w);
        return buf;
    }

    /// <summary>Rows (inclusive range) where column <paramref name="x"/> is fully covered; -1 if none.</summary>
    public static (int First, int Last) FullRowsInColumn(byte[] buf, int w, int h, int x)
    {
        int first = -1, last = -1;
        for (int y = 0; y < h; y++)
        {
            if (buf[y * w + x] == 255)
            {
                if (first < 0) first = y;
                last = y;
            }
        }

        return (first, last);
    }

    /// <summary>Columns (inclusive range) where row <paramref name="y"/> is fully covered; -1 if none.</summary>
    public static (int First, int Last) FullColumnsInRow(byte[] buf, int w, int y)
    {
        int first = -1, last = -1;
        for (int x = 0; x < w; x++)
        {
            if (buf[y * w + x] == 255)
            {
                if (first < 0) first = x;
                last = x;
            }
        }

        return (first, last);
    }

    /// <summary>Records the outline of a glyph.</summary>
    public static PathRecorder Record(int cp, in SpriteMetrics m)
    {
        var rec = new PathRecorder();
        var sink = rec.AsSink();
        SpriteFont.Draw(cp, m, ref sink);
        return rec;
    }

    /// <summary>Writes an 8-bit grayscale binary PGM.</summary>
    public static void WritePgm(string path, ReadOnlySpan<byte> pixels, int width, int height)
    {
        using var fs = File.Create(path);
        byte[] header = System.Text.Encoding.ASCII.GetBytes($"P5\n{width} {height}\n255\n");
        fs.Write(header);
        fs.Write(pixels[..(width * height)]);
    }
}
