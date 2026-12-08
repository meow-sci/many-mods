using System.Text;
using NUnit.Framework;
using PurrTTY.Terminal.Ghostty;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// Surface-level integration tests for kitty graphics: feed APC graphics commands
/// through <see cref="GhosttyTerminalSurface"/> and assert the renderer-neutral
/// frame carries the placements + decoded RGBA the frontend needs.
/// </summary>
[TestFixture]
public sealed class GhosttyKittyGraphicsTests
{
    // 1x2 RGB image, displayed as 10 cols x 1 row at the cursor (image_id=1).
    private const string TransmitAndDisplay =
        "\x1b_Ga=T,t=d,f=24,i=1,p=1,s=1,v=2,c=10,r=1;////////\x1b\\";

    private static GhosttyTerminalSurface NewSurface()
    {
        var surface = new GhosttyTerminalSurface(80, 24);
        surface.Resize(80, 24, 10, 20); // 10x20 px cells
        return surface;
    }

    private static void Write(GhosttyTerminalSurface surface, string s)
        => surface.Write(Encoding.UTF8.GetBytes(s));

    [Test]
    public void QuietTicks_SkipTheImageScan_ButKeepPlacementsAndReDecode()
    {
        // gatOS PERF_IMPROVEMENT_PLAN.md P5: a tick with no input skips the whole placement +
        // payload-hash scan (the steady-state tax of a visible video placement), keeps the
        // placement list, clears the per-tick NewImages hand-off, and a later re-transmit is
        // still detected.
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        var first = surface.BuildFrame();
        Assert.That(first.ImagePlacements, Has.Length.EqualTo(1));
        Assert.That(first.NewImages, Has.Length.EqualTo(1));

        var quiet = surface.BuildFrame(); // no bytes fed - nothing can have changed
        Assert.That(quiet.ImagePlacements, Has.Length.EqualTo(1), "placements survive quiet ticks");
        Assert.That(quiet.NewImages, Is.Empty, "the NewImages hand-off is per-tick");

        // Same-id, equal-length re-transmit (the video pattern) must still re-decode.
        Write(surface, "_Ga=T,t=d,f=24,i=1,p=1,s=1,v=2,c=10,r=1;AAAAAAAA\\");
        var retransmit = surface.BuildFrame();
        Assert.That(retransmit.NewImages, Has.Length.EqualTo(1), "content change detected after quiet ticks");
    }

    [Test]
    public void DecodeGate_SkipsDecode_AndRecoversOnReEnable()
    {
        // Background tabs keep ticking (placements, inbox) but skip hash + decode; flipping
        // the gate back on decodes without needing new bytes (perf plan P5).
        using var surface = NewSurface();
        surface.DecodeKittyImages = false;
        Write(surface, TransmitAndDisplay);
        var background = surface.BuildFrame();
        Assert.That(background.ImagePlacements, Has.Length.EqualTo(1), "placements still tracked");
        Assert.That(background.NewImages, Is.Empty, "no decode while the gate is off");

        surface.DecodeKittyImages = true; // forces a scan on the next tick
        var activated = surface.BuildFrame();
        Assert.That(activated.NewImages, Has.Length.EqualTo(1), "activation decodes the pending image");
    }

    [Test]
    public void Placement_AppearsInFrameWithGeometry()
    {
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        var frame = surface.BuildFrame();

        Assert.That(frame.ImagePlacements.Length, Is.EqualTo(1));
        var p = frame.ImagePlacements[0];
        Assert.That(p.ImageId, Is.EqualTo(1));
        Assert.That(p.Col, Is.EqualTo(0));
        Assert.That(p.Row, Is.EqualTo(0));
        Assert.That(p.WidthCells, Is.EqualTo(10));
        Assert.That(p.HeightCells, Is.EqualTo(1));
        Assert.That(p.PixelWidth, Is.EqualTo(100)); // 10 cols * 10px
        Assert.That(p.PixelHeight, Is.EqualTo(20)); // 1 row * 20px
        Assert.That((p.CellPixelWidth, p.CellPixelHeight), Is.EqualTo((10, 20)), "the cell size PixelWidth was resolved against");
        Assert.That((p.ImageWidth, p.ImageHeight), Is.EqualTo((1, 2)), "the source image size, for the crop");
    }

    [Test]
    public void ResendImages_ReEmitsVisibleImagesWithTheSameHash()
    {
        // A renderer that lost a texture (evicted while hidden, or a view switching tabs) asks for
        // the pixels again; the re-sent image carries the same content hash.
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        var first = surface.BuildFrame().NewImages[0];
        Assert.That(first.ContentHash, Is.Not.EqualTo(0UL));
        Assert.That(surface.BuildFrame().NewImages, Is.Empty);

        surface.ResendImages();
        var again = surface.BuildFrame();
        Assert.That(again.NewImages, Has.Length.EqualTo(1));
        Assert.That(again.NewImages[0].ContentHash, Is.EqualTo(first.ContentHash));
        Assert.That(surface.BuildFrame().NewImages, Is.Empty, "once");
    }

    [Test]
    public void DeletingAnImageAndItsData_ReportsItDroppedOnce()
    {
        // a=d,d=I frees the image's data: the renderer is told so it can free the texture now.
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        Assert.That(surface.BuildFrame().NewImages, Has.Length.EqualTo(1));

        Write(surface, "\x1b_Ga=d,d=I,i=1\x1b\\");
        var deleted = surface.BuildFrame();
        Assert.That(deleted.ImagePlacements, Is.Empty);
        Assert.That(deleted.DroppedImageIds, Is.EqualTo(new[] { 1 }));
        Assert.That(surface.BuildFrame().DroppedImageIds, Is.Empty, "once");
    }

    [Test]
    public void DeletingOnlyThePlacement_KeepsTheImage()
    {
        // a=d,d=i removes the placement but keeps the data (it may be placed again): not dropped.
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        surface.BuildFrame();

        Write(surface, "\x1b_Ga=d,d=i,i=1\x1b\\");
        var deleted = surface.BuildFrame();
        Assert.That(deleted.ImagePlacements, Is.Empty);
        Assert.That(deleted.DroppedImageIds, Is.Empty);
    }

    [Test]
    public void NewImage_DecodedToRgba()
    {
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        var frame = surface.BuildFrame();

        Assert.That(frame.NewImages.Length, Is.EqualTo(1));
        var img = frame.NewImages[0];
        Assert.That(img.ImageId, Is.EqualTo(1));
        Assert.That(img.Width, Is.EqualTo(1));
        Assert.That(img.Height, Is.EqualTo(2));
        // 1x2 RGB expands to 1*2*4 = 8 RGBA bytes; alpha filled opaque.
        Assert.That(img.Rgba.Length, Is.EqualTo(8));
        Assert.That(img.Rgba[3], Is.EqualTo(255));
        Assert.That(img.Rgba[7], Is.EqualTo(255));
    }

    [Test]
    public void Image_DecodedOnce_NotReEmittedNextFrame()
    {
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);

        var first = surface.BuildFrame();
        Assert.That(first.NewImages.Length, Is.EqualTo(1), "image decoded on first sighting");

        var second = surface.BuildFrame();
        Assert.That(second.NewImages.Length, Is.EqualTo(0), "already-known image not re-decoded");
        Assert.That(second.ImagePlacements.Length, Is.EqualTo(1), "placement still present");
    }

    [Test]
    public void DeleteAll_RemovesPlacements()
    {
        using var surface = NewSurface();
        Write(surface, TransmitAndDisplay);
        Assert.That(surface.BuildFrame().ImagePlacements.Length, Is.EqualTo(1));

        // a=d with default deletes all visible placements.
        Write(surface, "\x1b_Ga=d\x1b\\");
        Assert.That(surface.BuildFrame().ImagePlacements.Length, Is.EqualTo(0));
    }

    [Test]
    public void PngTransmission_IsDecodedAndStored()
    {
        // libghostty-vt rejects f=100 unless a PNG decoder is installed; kittybrowser sends every page
        // frame as PNG, so without it the page never drew and re-placements answered ENOENT.
        using var surface = NewSurface();
        var replies = new List<byte>();
        surface.PtyReply += b => replies.AddRange(b);
        string png = Convert.ToBase64String(Png2x1(255, 0, 0, 0, 0, 255));
        Write(surface, $"\x1b_Ga=T,f=100,i=5,p=1,c=2,r=1;{png}\x1b\\");
        var frame = surface.BuildFrame();

        Assert.That(Encoding.ASCII.GetString(replies.ToArray()), Does.Contain("i=5,p=1;OK"));
        Assert.That(frame.ImagePlacements, Has.Length.EqualTo(1));
        var image = frame.NewImages.Single();
        Assert.That((image.Width, image.Height), Is.EqualTo((2, 1)));
        Assert.That(image.Rgba, Is.EqualTo(new byte[] { 255, 0, 0, 255, 0, 0, 255, 255 }));
    }

    [Test]
    public void PlacementInCellOffset_ReachesTheFrame()
    {
        using var surface = NewSurface();
        Write(surface, "\x1b_Ga=T,t=d,f=24,i=1,p=1,s=1,v=2,X=3,Y=7,q=2;////////\x1b\\");
        var placement = surface.BuildFrame().ImagePlacements.Single();
        Assert.That((placement.OffsetX, placement.OffsetY), Is.EqualTo((3, 7)));
    }

    private static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }

    // A 2x1 RGB PNG (no filter, stored as zlib), built here so the test needs no image files.
    private static byte[] Png2x1(byte r0, byte g0, byte b0, byte r1, byte g1, byte b1)
    {
        static void Chunk(Stream s, string type, byte[] data)
        {
            var be = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(be, data.Length);
            s.Write(be);
            var body = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            s.Write(body);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(be, Crc32(body));
            s.Write(be);
        }

        using var ms = new MemoryStream();
        ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(ms, "IHDR", [0, 0, 0, 2, 0, 0, 0, 1, 8, 2, 0, 0, 0]);
        using var raw = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(raw, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write([0, r0, g0, b0, r1, g1, b1]);
        }

        Chunk(ms, "IDAT", raw.ToArray());
        Chunk(ms, "IEND", []);
        return ms.ToArray();
    }

    [Test]
    public void NoImages_FrameHasEmptyPlacements()
    {
        using var surface = NewSurface();
        Write(surface, "hello world");
        var frame = surface.BuildFrame();

        Assert.That(frame.ImagePlacements, Is.Empty);
        Assert.That(frame.NewImages, Is.Empty);
    }

    // The canonical kitty-graphics feature-detection probe (chafa --probe, the
    // kitty query_terminal kitten, viuer/yazi): a kitty query (a=q) immediately
    // followed by a Primary DA request (CSI c). A supporting terminal replies to
    // the query *before* the DA, so a prober that reads until the DA sentinel and
    // sees the kitty "OK" first concludes graphics are supported.
    [Test]
    public void KittyGraphicsProbe_RepliesOkBeforeDeviceAttributes()
    {
        using var surface = NewSurface();

        var reply = new List<byte>();
        surface.PtyReply += bytes => reply.AddRange(bytes);

        // i=31, 1x1 RGB, query action, direct transmission — chafa's exact probe.
        Write(surface, "\x1b_Gi=31,s=1,v=1,a=q,t=d,f=24;AAAA\x1b\\\x1b[c");
        surface.BuildFrame();

        var text = Encoding.ASCII.GetString(reply.ToArray());

        int okAt = text.IndexOf("\x1b_Gi=31;OK\x1b\\", StringComparison.Ordinal);
        Assert.That(okAt, Is.GreaterThanOrEqualTo(0), "engine must answer the kitty graphics query");

        // DA1 reply: CSI ? ... c, advertising VT220 + ANSI color, and crucially
        // NOT sixel (feature 4) since purrtty cannot render it yet.
        int daAt = text.IndexOf("\x1b[?62;22;52c", StringComparison.Ordinal);
        Assert.That(daAt, Is.GreaterThanOrEqualTo(0), "Primary DA must be answered (the probe's sentinel)");
        Assert.That(text, Does.Not.Contain(";4;").And.Not.Contain(";4c"), "must not advertise sixel");

        Assert.That(okAt, Is.LessThan(daAt), "kitty OK must precede the DA sentinel");
    }
}
