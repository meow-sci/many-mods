using TerminalKit.Text.Atlas;

namespace TerminalKit.Text.Tests.Engine;

[TestFixture]
public class GlyphAtlasTests
{
    [Test]
    public void AllocationsNeverOverlapAndGrowByDoubling()
    {
        var atlas = new GlyphAtlas(256, 32, 1024, 1);
        var rects = new List<(int X, int Y, int W, int H)>();
        var rng = new Random(7);
        for (int i = 0; i < 400; i++)
        {
            int w = rng.Next(3, 24);
            int h = rng.Next(5, 30);
            Assert.That(atlas.TryAllocate(w, h, out int x, out int y), Is.True, $"allocation {i}");
            Assert.That(x + w, Is.LessThanOrEqualTo(atlas.Width));
            Assert.That(y + h, Is.LessThanOrEqualTo(atlas.Height));
            foreach (var r in rects)
            {
                bool overlap = x < r.X + r.W && r.X < x + w && y < r.Y + r.H && r.Y < y + h;
                Assert.That(overlap, Is.False, $"({x},{y},{w},{h}) overlaps ({r.X},{r.Y},{r.W},{r.H})");
            }

            rects.Add((x, y, w, h));
        }

        Assert.That(atlas.Height, Is.GreaterThan(32));
        Assert.That(atlas.Height & (atlas.Height - 1), Is.EqualTo(0), "power-of-two growth from 32");
        Assert.That(atlas.Data.Length, Is.EqualTo(atlas.Width * atlas.Height));
    }

    [Test]
    public void FullAtlasReportsFailureAndClearStartsANewGeneration()
    {
        var atlas = new GlyphAtlas(64, 16, 64, 4);
        int placed = 0;
        while (atlas.TryAllocate(16, 16, out _, out _))
        {
            placed++;
        }

        Assert.That(placed, Is.GreaterThan(0));
        Assert.That(atlas.Height, Is.EqualTo(64));
        int gen = atlas.Generation;
        atlas.Clear();
        Assert.That(atlas.Generation, Is.EqualTo(gen + 1));
        Assert.That(atlas.TryAllocate(16, 16, out int x, out int y), Is.True);
        Assert.That((x, y), Is.EqualTo((1, 1)), "padding of one pixel from the corner");
    }

    [Test]
    public void WritesTrackDirtyRows()
    {
        var atlas = new GlyphAtlas(32, 32, 32, 1);
        atlas.ClearDirty();
        Assert.That(atlas.TryAllocate(4, 4, out int x, out int y), Is.True);
        atlas.Write(x, y, 4, 4, new byte[16], 4);
        Assert.That(atlas.IsDirty, Is.True);
        Assert.That(atlas.DirtyMinY, Is.EqualTo(y));
        Assert.That(atlas.DirtyMaxY, Is.EqualTo(y + 4));
    }
}
