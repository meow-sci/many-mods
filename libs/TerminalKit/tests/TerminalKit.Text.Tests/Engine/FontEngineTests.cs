using TerminalKit.Text.Atlas;
using TerminalKit.Text.Fonts;

namespace TerminalKit.Text.Tests.Engine;

[TestFixture]
public class FontEngineTests
{
    [Test]
    public void NativeLibraryLoadsWithExpectedVersions()
    {
        string v = FontLibrary.NativeVersion;
        Assert.That(v, Does.Contain("HarfBuzz 15.2.0"));
        Assert.That(v, Does.Contain("FreeType 2."));
    }

    [Test]
    public void CellMetricsAreWholePixelsWithBaselineInside()
    {
        using var engine = TestFonts.Engine();
        var m = engine.GetFontSet(TestFonts.Options()).Metrics;
        Assert.That(m.CellWidth, Is.InRange(8, 12));
        Assert.That(m.CellHeight, Is.InRange(16, 24));
        Assert.That(m.Baseline, Is.InRange(1, m.CellHeight - 1));
        Assert.That(m.UnderlineY + m.UnderlineThickness, Is.LessThanOrEqualTo(m.CellHeight));
        Assert.That(m.StrikethroughY, Is.LessThan(m.Baseline));
    }

    [Test]
    public void ResolvesPrimarySpriteAndEmoji()
    {
        using var engine = TestFonts.Engine();
        var fonts = engine.GetFontSet(TestFonts.Options());

        var a = fonts.Resolve('A', FontStyle.Regular, emoji: false);
        Assert.That(a.Kind, Is.EqualTo(GlyphSourceKind.Face));
        Assert.That(a.Face, Is.SameAs(fonts.Primary));

        Assert.That(fonts.Resolve(0x2500, FontStyle.Regular, false).Kind, Is.EqualTo(GlyphSourceKind.Sprite), "box drawing");
        Assert.That(fonts.Resolve(0x2588, FontStyle.Regular, false).Kind, Is.EqualTo(GlyphSourceKind.Sprite), "full block");
        Assert.That(fonts.Resolve(0x28FF, FontStyle.Regular, false).Kind, Is.EqualTo(GlyphSourceKind.Sprite), "braille");
        Assert.That(fonts.Resolve(0xE0B0, FontStyle.Regular, false).Kind, Is.EqualTo(GlyphSourceKind.Sprite), "powerline");

        var smile = fonts.ResolveGrapheme("\U0001F600", FontStyle.Regular, out bool emoji);
        Assert.That(emoji, Is.True);
        Assert.That(smile.Kind, Is.EqualTo(GlyphSourceKind.Face));
        Assert.That(smile.Color, Is.True);
        Assert.That(smile.Face!.HasColor, Is.True);
    }

    [Test]
    public void PresentationFollowsVariationSelectors()
    {
        Assert.That(FontSet.IsEmojiPresentation("❤"), Is.False, "heart defaults to text");
        Assert.That(FontSet.IsEmojiPresentation("❤️"), Is.True);
        Assert.That(FontSet.IsEmojiPresentation("\U0001F600︎"), Is.False);
        Assert.That(FontSet.IsEmojiPresentation("\U0001F600"), Is.True);
        Assert.That(FontSet.IsEmojiPresentation("\U0001F1FA\U0001F1F8"), Is.True, "flag");
        Assert.That(FontSet.IsEmojiPresentation("a"), Is.False);
    }

    [Test]
    public void MissingStylesAreSynthesized()
    {
        using var engine = TestFonts.Engine();
        var jb = engine.GetFontSet(TestFonts.Options());
        var bold = jb.Resolve('A', FontStyle.Bold, false);
        Assert.That(bold.Face!.IsBold, Is.True);
        Assert.That(bold.SyntheticBold, Is.False);

        var pro = engine.GetFontSet(TestFonts.Options("ProFont"));
        var synth = pro.Resolve('A', FontStyle.BoldItalic, false);
        Assert.That(synth.SyntheticBold, Is.True);
        Assert.That(synth.SyntheticItalic, Is.True);
    }

    [Test]
    public void ScreenGlyphsLandInTheRightAtlas()
    {
        using var engine = TestFonts.Engine();
        var entry = engine.GetEntry(TestFonts.Options());
        var fonts = entry.Set;

        var a = fonts.Resolve('A', FontStyle.Regular, false);
        var ga = entry.Screen.Get(in a, a.Face!.GlyphFor('A'), 1);
        Assert.That(ga.IsEmpty, Is.False);
        Assert.That(ga.Atlas, Is.EqualTo(AtlasKind.Mask));
        Assert.That(ga.OffsetY, Is.GreaterThanOrEqualTo(0));
        Assert.That(ga.OffsetY + ga.Height, Is.LessThanOrEqualTo(fonts.Metrics.Baseline + 1), "A sits on the baseline");

        var e = fonts.ResolveGrapheme("\U0001F600", FontStyle.Regular, out _);
        var ge = entry.Screen.Get(in e, e.Face!.GlyphFor(0x1F600), 2);
        Assert.That(ge.Atlas, Is.EqualTo(AtlasKind.Color));
        Assert.That(ge.Width, Is.LessThanOrEqualTo(fonts.Metrics.CellWidth * 2), "fitted to two cells");
        Assert.That(ge.Height, Is.LessThanOrEqualTo(fonts.Metrics.CellHeight));
        Assert.That(ge.Width, Is.GreaterThan(fonts.Metrics.CellWidth), "and not tiny");

        var box = entry.Screen.GetSprite(0x2588, 1);
        Assert.That(box.Width, Is.EqualTo(fonts.Metrics.CellWidth));
        Assert.That(box.Height, Is.EqualTo(fonts.Metrics.CellHeight));
        // A full block is fully covered: every texel 255.
        for (int y = 0; y < box.Height; y++)
        {
            var row = engine.MaskAtlas.Row(box.X, box.Y + y, box.Width);
            Assert.That(row.ToArray(), Is.All.EqualTo((byte)255));
        }

        // The colour atlas holds RGBA: the smiley's yellow has more red than blue.
        long r = 0, b = 0;
        for (int y = 0; y < ge.Height; y++)
        {
            var row = engine.ColorAtlas.Row(ge.X, ge.Y + y, ge.Width);
            for (int x = 0; x < row.Length; x += 4)
            {
                r += row[x];
                b += row[x + 2];
            }
        }

        Assert.That(r, Is.GreaterThan(b * 2));
    }

    [Test]
    public void ShapingFormsProgrammingLigatures()
    {
        using var engine = TestFonts.Engine();
        var fonts = engine.GetFontSet(TestFonts.Options());
        var face = fonts.Primary!;
        Assert.That(face.HasLigatures, Is.True);
        int[] text = ['-', '>'];
        var withLig = engine.Shaper.Shape(face, 16f, text, ligatures: true);
        var glyphs = engine.Shaper.Glyphs(in withLig).ToArray();
        var plain = engine.Shaper.Shape(face, 16f, text, ligatures: false);
        var plainGlyphs = engine.Shaper.Glyphs(in plain).ToArray();
        Assert.That(glyphs.Select(g => g.Glyph), Is.Not.EqualTo(plainGlyphs.Select(g => g.Glyph)));
        Assert.That(plainGlyphs[0].Glyph, Is.EqualTo(face.GlyphFor('-')));

        // Cached: shaping again returns the same range.
        var again = engine.Shaper.Shape(face, 16f, text, ligatures: true);
        Assert.That(again, Is.EqualTo(withLig));
    }

    [Test]
    public void WorldGlyphsEncodeOutlinesPaintAndSprites()
    {
        using var engine = TestFonts.Engine();
        var fonts = engine.GetFontSet(TestFonts.Options());
        var face = fonts.Primary!;
        var a = engine.WorldGlyphs.Get(face, face.GlyphFor('A'), 0, paint: false);
        Assert.That(a.Valid, Is.True);
        Assert.That(a.Width, Is.GreaterThan(0));
        Assert.That(a.Height, Is.LessThan(0));
        Assert.That(engine.GpuStore.CountTexels, Is.GreaterThan(0));

        var emojiFace = fonts.ResolveGrapheme("\U0001F600", FontStyle.Regular, out _).Face!;
        var paint = engine.WorldGlyphs.Get(emojiFace, emojiFace.GlyphFor(0x1F600), 0, paint: true);
        Assert.That(paint.Valid, Is.True);
        Assert.That(paint.Paint, Is.True);

        var m = fonts.Metrics;
        var box = engine.WorldGlyphs.GetSprite(0x2502, 0, 1, m.CellWidth, m.CellHeight, m.Baseline, m.BoxThickness, m.PixelSize);
        Assert.That(box.Valid, Is.True);
        Assert.That(box.Offset, Is.Not.EqualTo(a.Offset));
    }

    [Test]
    public void WorldOutlinesCarrySyntheticBold()
    {
        // The grid relies on this: synthetic bold for world text is encoded into the outline
        // (GpuStyle bit 0), not added again by the shader.
        using var engine = TestFonts.Engine();
        var face = engine.GetFontSet(TestFonts.Options()).Primary!;
        uint glyph = face.GlyphFor('l');
        var regular = engine.WorldGlyphs.Get(face, glyph, 0, paint: false);
        var bold = engine.WorldGlyphs.Get(face, glyph, 1, paint: false);
        Assert.That(bold.Valid, Is.True);
        Assert.That(bold.Offset, Is.Not.EqualTo(regular.Offset));
        Assert.That(bold.Width, Is.GreaterThan(regular.Width), "the emboldened outline is wider");
    }

    [Test]
    public void SystemFallbackFindsCjkAsynchronously()
    {
        using var engine = TestFonts.Engine(systemFallback: true);
        var fonts = engine.GetFontSet(TestFonts.Options());
        var first = fonts.Resolve('中', FontStyle.Regular, false); // 中
        if (first.Kind == GlyphSourceKind.Pending)
        {
            Assert.That(engine.Library.System!.WaitIdle(TimeSpan.FromSeconds(30)), Is.True, "lookup finished");
            Assert.That(fonts.Poll(), Is.True, "the answer invalidates the cache");
        }

        var resolved = fonts.Resolve('中', FontStyle.Regular, false);
        if (engine.Library.System!.IndexedFaceCount == 0)
        {
            Assert.Ignore("no system fonts on this machine");
        }

        if (resolved.Kind != GlyphSourceKind.Face || resolved.Face == fonts.Primary)
        {
            Assert.Ignore("no installed font covers U+4E2D");
        }

        Assert.That(resolved.Face!.Has(0x4E2D), Is.True);
        TestContext.Out.WriteLine($"U+4E2D -> {resolved.Face}");
    }
}
