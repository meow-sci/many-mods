using TerminalKit.Text.Images;

namespace TerminalKit.Text.Tests.Images;

[TestFixture]
public class ImagePixelsTests
{
    [Test]
    public void PremultipliesWithRounding()
    {
        Assert.That(ImagePixels.Premultiply(0xFF102030u), Is.EqualTo(0xFF102030u), "opaque is unchanged");
        Assert.That(ImagePixels.Premultiply(0x00FFFFFFu), Is.EqualTo(0u), "transparent is black");
        uint half = ImagePixels.Premultiply(0x80FF8000u); // a=128: r 255 -> 128, g 128 -> 64
        Assert.That(half & 0xFF, Is.EqualTo(0u));
        Assert.That((half >> 8) & 0xFF, Is.EqualTo(64u));
        Assert.That((half >> 16) & 0xFF, Is.EqualTo(128u));
        Assert.That(half >> 24, Is.EqualTo(128u));
        for (uint a = 0; a < 256; a++)
        {
            for (uint x = 0; x < 256; x += 15)
            {
                uint p = ImagePixels.Premultiply(x | (a << 24));
                Assert.That(p & 0xFF, Is.EqualTo((uint)Math.Round(x * a / 255.0, MidpointRounding.AwayFromZero)));
            }
        }
    }

    [Test]
    public void ReductionHalvesUntilBothSidesFit()
    {
        Assert.That(ImagePixels.Reduction(2048, 1024, 2048), Is.EqualTo(0));
        Assert.That(ImagePixels.Reduction(2049, 10, 2048), Is.EqualTo(1));
        Assert.That(ImagePixels.Reduction(10, 9000, 2048), Is.EqualTo(3));
        Assert.That(ImagePixels.Reduced(10, 9000, 3), Is.EqualTo((1, 1125)));
        Assert.That(ImagePixels.MipLevels(1, 1), Is.EqualTo(1));
        Assert.That(ImagePixels.MipLevels(256, 64), Is.EqualTo(9));
        Assert.That(ImagePixels.TextureBytes(4, 2), Is.EqualTo(4 * 2 * 4 + 2 * 1 * 4 + 1 * 1 * 4));
    }

    [Test]
    public void DownscaleAveragesPremultipliedBlocks()
    {
        // 4x2: left block opaque white + transparent, right block solid red.
        byte[] src =
        [
            255, 255, 255, 255, 0, 0, 0, 0, 255, 0, 0, 255, 255, 0, 0, 255,
            255, 255, 255, 255, 0, 0, 0, 0, 255, 0, 0, 255, 255, 0, 0, 255,
        ];
        var dst = new byte[2 * 1 * 4];
        ImagePixels.WritePremultiplied(src, 4, 2, 1, dst);
        // Premultiplied average of white and transparent: half-alpha white, not grey-on-opaque.
        Assert.That(dst[..4], Is.EqualTo(new byte[] { 128, 128, 128, 128 }));
        Assert.That(dst[4..], Is.EqualTo(new byte[] { 255, 0, 0, 255 }));
    }

    [Test]
    public void FullSizeWriteAllocatesNothing()
    {
        var src = new byte[64 * 64 * 4];
        Array.Fill(src, (byte)200);
        var dst = new byte[src.Length];
        for (int i = 0; i < 100; i++)
        {
            ImagePixels.WritePremultiplied(src, 64, 64, 0, dst);
            ImagePixels.WritePremultiplied(src, 64, 64, 2, dst);
        }

        // Best of three: the runtime's one-off work (tiering) can land in any single measurement.
        long allocated = long.MaxValue;
        for (int trial = 0; trial < 3; trial++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            ImagePixels.WritePremultiplied(src, 64, 64, 0, dst);
            ImagePixels.WritePremultiplied(src, 64, 64, 2, dst);
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.That(allocated, Is.EqualTo(0));
    }
}
