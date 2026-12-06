using TerminalKit.Text.Sprites;

namespace TerminalKit.Text.Tests.Sprites;

/// <summary>
/// Renders every sprite into sheets for looking at (and for diffing against Ghostty's own reference
/// atlases, src/font/sprite/testdata). Each 256-codepoint page is a 16×16 grid in Ghostty's test layout:
/// every slot is the cell plus a quarter-cell margin on each side (Ghostty's canvas padding), so
/// overhanging ink is visible. Written to <c>sprite-sheets/</c> in the test work directory as PGM.
/// </summary>
[TestFixture]
public class SpriteSheetTests
{
    // Ghostty's sprite regression metrics: (width, ascent + descent, thickness).
    private static readonly (int W, int H, int T)[] s_ghosttyMetrics = [(18, 36, 4), (12, 24, 3), (11, 21, 2), (9, 17, 1)];

    [Test]
    public void WritesSpriteSheets()
    {
        string dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "sprite-sheets");
        Directory.CreateDirectory(dir);
        var r = new CoverageRasterizer();
        int written = 0;

        foreach ((int w, int h, int t) in s_ghosttyMetrics)
        {
            foreach (bool snap in new[] { true, false })
            {
                SpriteMetrics m = SpriteMetrics.ForCell(w, h, h * 0.8f, t, snap);
                int padX = w / 4, padY = h / 4;
                int sw = w + 2 * padX, sh = h + 2 * padY;
                int pw = sw * 16, ph = sh * 16;
                var page = new byte[pw * ph];
                var slot = new byte[sw * sh];

                int pageStart = -1;
                foreach (int cp in SpriteTestUtil.Covered)
                {
                    int start = cp & ~0xFF;
                    if (start != pageStart)
                    {
                        if (pageStart >= 0) Flush(dir, pageStart, w, h, t, snap, page, pw, ph, ref written);
                        Array.Clear(page);
                        pageStart = start;
                    }

                    SpriteFont.Rasterize(cp, m, r, slot, sw, sh, sw, padX, padY);
                    int col = (cp - start) % 16, row = (cp - start) / 16;
                    for (int y = 0; y < sh; y++)
                    {
                        slot.AsSpan(y * sw, sw).CopyTo(page.AsSpan((row * sh + y) * pw + col * sw, sw));
                    }
                }

                Flush(dir, pageStart, w, h, t, snap, page, pw, ph, ref written);
            }
        }

        Assert.That(written, Is.EqualTo(s_ghosttyMetrics.Length * 2 * 9));
    }

    private static void Flush(string dir, int start, int w, int h, int t, bool snap, byte[] page, int pw, int ph, ref int written)
    {
        string name = $"U+{start:X}...U+{start + 0xFF:X}-{w}x{h}+{t}{(snap ? "" : "-smooth")}.pgm";
        SpriteTestUtil.WritePgm(Path.Combine(dir, name), page, pw, ph);
        written++;
    }
}
