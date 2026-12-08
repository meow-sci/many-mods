using TerminalKit.Model;
using TerminalKit.Text.Images;

namespace TerminalKit.Text.Tests.Images;

[TestFixture]
public class ImageResidencyTests
{
    private sealed class FakeTexture(int width, int height)
    {
        public int Width { get; } = width;
        public int Height { get; } = height;
        public int Uploads { get; set; } = 1;
        public bool Released { get; set; }
    }

    private sealed class FakeBackend : IImageTextureBackend<FakeTexture>
    {
        public readonly List<FakeTexture> Created = new();
        public int Live => Created.Count(t => !t.Released);
        public bool Fail { get; set; }

        public FakeTexture? Create(TerminalImage image, int width, int height, int shift)
        {
            if (Fail)
            {
                return null;
            }

            var t = new FakeTexture(width, height);
            Created.Add(t);
            return t;
        }

        public bool Update(FakeTexture texture, TerminalImage image, int shift)
        {
            Assert.That(texture.Released, Is.False, "never updates a released texture");
            texture.Uploads++;
            return true;
        }

        public void Release(FakeTexture texture)
        {
            Assert.That(texture.Released, Is.False, "released once");
            texture.Released = true;
        }
    }

    private static TerminalImage Image(int id, int w, int h, ulong hash = 0) => new()
    {
        ImageId = id,
        Width = w,
        Height = h,
        ContentHash = hash,
        Rgba = new byte[w * h * 4],
    };

    private static ImagePlacement Placed(int id) => new() { ImageId = id, WidthCells = 1, HeightCells = 1 };

    [Test]
    public void UploadsOnceAndDropsPixels()
    {
        var backend = new FakeBackend();
        var r = new ImageResidency<FakeTexture>(backend);
        int owner = r.RegisterOwner();
        var img = Image(1, 16, 8, hash: 42);
        r.Accept(owner, img);
        Assert.That(img.Rgba, Is.Empty, "pixel buffer dropped after upload");
        Assert.That(r.Count, Is.EqualTo(1));
        Assert.That(r.Bytes, Is.EqualTo(ImagePixels.TextureBytes(16, 8)));
        Assert.That(r.Use(owner, 1), Is.SameAs(backend.Created[0]));
        Assert.That(r.Use(owner, 2), Is.Null);

        // Same content again (scrolled back into view): no upload.
        r.Accept(owner, Image(1, 16, 8, hash: 42));
        Assert.That(r.Uploads, Is.EqualTo(1));
        Assert.That(backend.Created[0].Uploads, Is.EqualTo(1));
    }

    [Test]
    public void SameSizeUpdatesInPlaceOtherSizeReplaces()
    {
        var backend = new FakeBackend();
        var r = new ImageResidency<FakeTexture>(backend);
        int owner = r.RegisterOwner();
        r.Accept(owner, Image(1, 16, 8, 1));
        for (int i = 0; i < 100; i++)
        {
            r.BeginFrame();
            r.Accept(owner, Image(1, 16, 8, (ulong)(i + 2))); // a video: new pixels every frame
        }

        Assert.That(backend.Created, Has.Count.EqualTo(1), "a video stream reuses its texture");
        Assert.That(backend.Created[0].Uploads, Is.EqualTo(101));

        r.Accept(owner, Image(1, 32, 8, 999));
        Assert.That(backend.Created, Has.Count.EqualTo(2));
        Assert.That(backend.Created[0].Released, Is.True);
        Assert.That(backend.Live, Is.EqualTo(1));
        Assert.That(r.Bytes, Is.EqualTo(ImagePixels.TextureBytes(32, 8)));
    }

    [Test]
    public void OwnersAreSeparateAndReleaseFreesEverything()
    {
        var backend = new FakeBackend();
        var r = new ImageResidency<FakeTexture>(backend);
        int a = r.RegisterOwner();
        int b = r.RegisterOwner();
        r.Accept(a, Image(1, 4, 4));
        r.Accept(b, Image(1, 8, 8));
        Assert.That(r.Use(a, 1)!.Width, Is.EqualTo(4));
        Assert.That(r.Use(b, 1)!.Width, Is.EqualTo(8));
        Assert.That(r.OwnerStats(b), Is.EqualTo((1, ImagePixels.TextureBytes(8, 8))));

        r.ReleaseOwner(a);
        Assert.That(r.Use(a, 1), Is.Null);
        Assert.That(r.Count, Is.EqualTo(1));
        r.Clear();
        Assert.That(backend.Live, Is.EqualTo(0));
        Assert.That(r.Bytes, Is.EqualTo(0));
    }

    [Test]
    public void UnusedImagesAreEvictedAfterTheirAge()
    {
        var backend = new FakeBackend();
        var r = new ImageResidency<FakeTexture>(backend, new ImageResidencyOptions { EvictAfterFrames = 100 });
        int owner = r.RegisterOwner();
        r.Accept(owner, Image(1, 4, 4));
        r.Accept(owner, Image(2, 4, 4));
        for (int i = 0; i < 200; i++)
        {
            r.BeginFrame();
            r.Use(owner, 1); // drawn every frame
        }

        Assert.That(r.Use(owner, 1), Is.Not.Null);
        Assert.That(r.Use(owner, 2), Is.Null, "deleted / scrolled-away image freed");
        Assert.That(backend.Live, Is.EqualTo(1));
    }

    [Test]
    public void BudgetEvictsLeastRecentlyDrawnButNeverOnScreen()
    {
        var backend = new FakeBackend();
        long one = ImagePixels.TextureBytes(64, 64);
        var r = new ImageResidency<FakeTexture>(backend, new ImageResidencyOptions { BudgetBytes = one * 3 });
        int owner = r.RegisterOwner();
        for (int id = 1; id <= 3; id++)
        {
            r.Accept(owner, Image(id, 64, 64));
            r.BeginFrame();
            r.BeginFrame();
        }

        r.Use(owner, 1); // 1 is on screen now; 2 is the least recently used of the rest
        r.Accept(owner, Image(4, 64, 64));
        Assert.That(r.Count, Is.EqualTo(3));
        Assert.That(r.Contains(owner, 2), Is.False);
        Assert.That(r.Contains(owner, 1), Is.True);
        Assert.That(r.Bytes, Is.LessThanOrEqualTo(one * 3));

        // Everything on screen: the budget is exceeded rather than dropping a visible image.
        r.BeginFrame();
        r.Use(owner, 1);
        r.Use(owner, 3);
        r.Use(owner, 4);
        r.Accept(owner, Image(5, 64, 64));
        Assert.That(r.Count, Is.EqualTo(4));
    }

    [Test]
    public void ChurnOfNewIdsStaysBounded()
    {
        // A program that sends a new id every frame and deletes the previous one: memory stays at the budget.
        var backend = new FakeBackend();
        long one = ImagePixels.TextureBytes(32, 32);
        var r = new ImageResidency<FakeTexture>(backend, new ImageResidencyOptions { BudgetBytes = one * 10, EvictAfterFrames = 50 });
        int owner = r.RegisterOwner();
        for (int frame = 0; frame < 5000; frame++)
        {
            r.BeginFrame();
            r.Accept(owner, Image(frame + 1, 32, 32));
            r.Use(owner, frame + 1);
            Assert.That(r.Bytes, Is.LessThanOrEqualTo(one * 10));
        }

        Assert.That(backend.Live, Is.EqualTo(r.Count));
        Assert.That(r.Count, Is.LessThanOrEqualTo(10));

        for (int frame = 0; frame < 100; frame++)
        {
            r.BeginFrame();
        }

        Assert.That(r.Count, Is.EqualTo(0), "all aged out once nothing draws them");
        Assert.That(backend.Live, Is.EqualTo(0));
    }

    [Test]
    public void TouchKeepsPlacedImagesAndRateLimitsResends()
    {
        var backend = new FakeBackend();
        var r = new ImageResidency<FakeTexture>(backend, new ImageResidencyOptions { EvictAfterFrames = 10, ResendIntervalFrames = 30 });
        int owner = r.RegisterOwner();
        r.Accept(owner, Image(1, 4, 4));
        ImagePlacement[] placed = [Placed(1)];
        for (int i = 0; i < 50; i++)
        {
            r.BeginFrame();
            Assert.That(r.Touch(owner, placed), Is.False);
        }

        Assert.That(r.Contains(owner, 1), Is.True, "a placed image is kept even when no draw used it");

        ImagePlacement[] missing = [Placed(1), Placed(7)];
        Assert.That(r.Touch(owner, missing), Is.True, "first request goes out");
        r.BeginFrame();
        Assert.That(r.Touch(owner, missing), Is.False, "rate limited");
        for (int i = 0; i < 30; i++)
        {
            r.BeginFrame();
        }

        Assert.That(r.Touch(owner, missing), Is.True);
        r.ReleaseOwner(owner);
        Assert.That(r.Touch(owner, missing), Is.True, "a released owner may ask again at once");
    }

    [Test]
    public void FailedUploadsAndBadImagesLeaveNothingBehind()
    {
        var backend = new FakeBackend { Fail = true };
        var r = new ImageResidency<FakeTexture>(backend);
        int owner = r.RegisterOwner();
        var img = Image(1, 4, 4);
        r.Accept(owner, img);
        Assert.That(r.Count, Is.EqualTo(0));
        Assert.That(img.Rgba, Is.Empty);

        backend.Fail = false;
        r.Accept(owner, new TerminalImage { ImageId = 2, Width = 4, Height = 4, Rgba = new byte[3] });
        r.Accept(owner, new TerminalImage { ImageId = 3, Width = 0, Height = 4, Rgba = [] });
        Assert.That(r.Count, Is.EqualTo(0));
        Assert.That(backend.Created, Is.Empty);
    }

    [Test]
    public void LargeImagesAreReduced()
    {
        var backend = new FakeBackend();
        var r = new ImageResidency<FakeTexture>(backend, new ImageResidencyOptions { MaxImageSize = 64 });
        int owner = r.RegisterOwner();
        r.Accept(owner, Image(1, 300, 100));
        Assert.That(backend.Created[0].Width, Is.EqualTo(37));
        Assert.That(backend.Created[0].Height, Is.EqualTo(12));
    }
}
