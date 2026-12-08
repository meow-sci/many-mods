using TerminalKit.Model;

namespace TerminalKit.Text.Images;

/// <summary>Limits of an <see cref="ImageResidency{T}"/>.</summary>
public sealed class ImageResidencyOptions
{
    /// <summary>
    /// Texture memory kept for images (all grids together). Images that were not drawn in the last
    /// two frames are evicted, least recently used first, to stay under it; images on screen are never
    /// evicted, so it is a soft limit that only on-screen images can exceed. Default 96 MiB.
    /// </summary>
    public long BudgetBytes { get; set; } = 96L << 20;

    /// <summary>
    /// Longest texture side; larger images are halved until they fit. Default 4096: every Vulkan device
    /// supports it (<c>maxImageDimension2D</c> is at least 4096), and a full-window frame from a pixel-exact
    /// program (kittybrowser on a Retina display is about 3000 px wide) stays sharp instead of halved.
    /// </summary>
    public int MaxImageSize { get; init; } = 4096;

    /// <summary>Frames an image may go undrawn (deleted, scrolled away, hidden) before its texture is freed. Default 300.</summary>
    public int EvictAfterFrames { get; init; } = 300;

    /// <summary>Minimum frames between two requests to re-send the pixels of one grid's missing images. Default 120.</summary>
    public int ResendIntervalFrames { get; init; } = 120;
}

/// <summary>
/// Creates, updates and frees the textures of an <see cref="ImageResidency{T}"/>. Implemented by the
/// GPU layer; tests use a fake.
/// </summary>
/// <typeparam name="T">The texture type.</typeparam>
public interface IImageTextureBackend<T>
    where T : class
{
    /// <summary>A new texture of <paramref name="width"/> x <paramref name="height"/> holding the image reduced by <paramref name="shift"/> halvings; null on failure.</summary>
    T? Create(TerminalImage image, int width, int height, int shift);

    /// <summary>Replaces the pixels of <paramref name="texture"/> (same size) with the image reduced by <paramref name="shift"/>; false on failure.</summary>
    bool Update(T texture, TerminalImage image, int shift);

    /// <summary>Frees the texture once no frame in flight can still use it.</summary>
    void Release(T texture);
}

/// <summary>
/// The texture policy of kitty graphics images, shared by every grid of one renderer: which images
/// have textures, when their pixels are uploaded again, and when textures are freed. Engine-agnostic
/// (the textures come from an <see cref="IImageTextureBackend{T}"/>), so it is unit-tested on its own.
/// <para>
/// Images are keyed by owner (one per grid: image ids are per terminal) and id. A new id gets a
/// texture; the same id with new content is re-uploaded in place when the size matches and replaced
/// otherwise; the same content again (an image scrolled back into view) is not uploaded at all. Pixel
/// buffers are dropped as soon as they are uploaded. Textures nobody drew for
/// <see cref="ImageResidencyOptions.EvictAfterFrames"/> frames are freed, and the least recently drawn
/// ones go first whenever the total would pass the budget. Nothing grows without bound: every texture
/// belongs to a live owner, and <see cref="ReleaseOwner"/> frees an owner's textures at once.
/// </para>
/// Render thread only. Allocates only when an image is first seen.
/// </summary>
/// <typeparam name="T">The texture type.</typeparam>
public sealed class ImageResidency<T>
    where T : class
{
    private readonly IImageTextureBackend<T> _backend;
    private readonly Dictionary<long, Entry> _entries = new();
    private readonly Dictionary<int, long> _lastResend = new();
    private readonly List<long> _scratch = new();
    private int _nextOwner;

    public ImageResidency(IImageTextureBackend<T> backend, ImageResidencyOptions? options = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        Options = options ?? new ImageResidencyOptions();
    }

    public ImageResidencyOptions Options { get; }

    /// <summary>The current frame (advanced by <see cref="BeginFrame"/>).</summary>
    public long Frame { get; private set; } = 1;

    /// <summary>Textures alive.</summary>
    public int Count => _entries.Count;

    /// <summary>Texture memory alive (mip chains included).</summary>
    public long Bytes { get; private set; }

    /// <summary>Uploads since creation (diagnostics: a still image uploads once).</summary>
    public long Uploads { get; private set; }

    /// <summary>Textures freed since creation (diagnostics).</summary>
    public long Evictions { get; private set; }

    /// <summary>A new owner (a grid); its image ids do not collide with other owners'.</summary>
    public int RegisterOwner() => ++_nextOwner;

    /// <summary>Starts a frame: advances the clock and frees textures that went unused too long.</summary>
    public void BeginFrame()
    {
        Frame++;
        if ((Frame & 31) == 0 || Bytes > Options.BudgetBytes)
        {
            Sweep();
        }
    }

    /// <summary>
    /// Takes a decoded image for <paramref name="owner"/>: uploads it (or skips the upload when the
    /// same content is already resident) and drops its pixel buffer.
    /// </summary>
    public void Accept(int owner, TerminalImage image)
    {
        try
        {
            AcceptCore(owner, image);
        }
        finally
        {
            image.ClearPixelData();
        }
    }

    /// <summary>The texture of an image, marked as drawn this frame; null when it has none.</summary>
    public T? Use(int owner, int imageId)
    {
        if (_entries.TryGetValue(Key(owner, imageId), out var e))
        {
            e.LastUsed = Frame;
            return e.Texture;
        }

        return null;
    }

    /// <summary>True when an image has a texture (does not mark it used).</summary>
    public bool Contains(int owner, int imageId) => _entries.ContainsKey(Key(owner, imageId));

    /// <summary>
    /// Marks the images of <paramref name="placements"/> as in use (so a hidden window's images are
    /// not evicted while it keeps building) and returns true when some placed image has no texture and
    /// the owner may ask the terminal to send its pixels again (at most once per
    /// <see cref="ImageResidencyOptions.ResendIntervalFrames"/>).
    /// </summary>
    public bool Touch(int owner, ReadOnlySpan<ImagePlacement> placements)
    {
        bool missing = false;
        foreach (ref readonly var p in placements)
        {
            if (_entries.TryGetValue(Key(owner, p.ImageId), out var e))
            {
                e.LastUsed = Frame;
            }
            else
            {
                missing = true;
            }
        }

        if (!missing)
        {
            return false;
        }

        if (_lastResend.TryGetValue(owner, out long last) && Frame - last < Options.ResendIntervalFrames)
        {
            return false;
        }

        _lastResend[owner] = Frame;
        return true;
    }

    /// <summary>Frees one image's texture (a terminal that knows the image was deleted).</summary>
    public void Remove(int owner, int imageId)
    {
        long key = Key(owner, imageId);
        if (_entries.TryGetValue(key, out var e))
        {
            Free(key, e);
        }
    }

    /// <summary>Frees every texture of an owner (its grid went away, or switched to another terminal).</summary>
    public void ReleaseOwner(int owner)
    {
        _scratch.Clear();
        foreach (var (key, e) in _entries)
        {
            if (e.Owner == owner)
            {
                _scratch.Add(key);
            }
        }

        foreach (long key in _scratch)
        {
            Free(key, _entries[key]);
        }

        _lastResend.Remove(owner);
    }

    /// <summary>Owner-scoped statistics: textures and bytes.</summary>
    public (int Count, long Bytes) OwnerStats(int owner)
    {
        int count = 0;
        long bytes = 0;
        foreach (var e in _entries.Values)
        {
            if (e.Owner == owner)
            {
                count++;
                bytes += e.Bytes;
            }
        }

        return (count, bytes);
    }

    /// <summary>Frees every texture.</summary>
    public void Clear()
    {
        foreach (var e in _entries.Values)
        {
            _backend.Release(e.Texture);
            Evictions++;
        }

        _entries.Clear();
        _lastResend.Clear();
        Bytes = 0;
    }

    /// <summary>Frees textures unused for longer than the eviction age, then enforces the budget.</summary>
    public void Sweep()
    {
        _scratch.Clear();
        long cutoff = Frame - Options.EvictAfterFrames;
        foreach (var (key, e) in _entries)
        {
            if (e.LastUsed < cutoff)
            {
                _scratch.Add(key);
            }
        }

        foreach (long key in _scratch)
        {
            Free(key, _entries[key]);
        }

        MakeRoom(0);
    }

    private void AcceptCore(int owner, TerminalImage image)
    {
        int w = image.Width;
        int h = image.Height;
        if (w <= 0 || h <= 0 || image.Rgba.LongLength < (long)w * h * 4)
        {
            return;
        }

        int shift = ImagePixels.Reduction(w, h, Options.MaxImageSize);
        var (tw, th) = ImagePixels.Reduced(w, h, shift);
        long key = Key(owner, image.ImageId);
        if (_entries.TryGetValue(key, out var e))
        {
            e.LastUsed = Frame;
            if (image.ContentHash != 0 && e.Hash == image.ContentHash && e.SourceWidth == w && e.SourceHeight == h)
            {
                return; // the same pixels are already resident
            }

            if (e.Width == tw && e.Height == th)
            {
                if (_backend.Update(e.Texture, image, shift))
                {
                    e.Hash = image.ContentHash;
                    Uploads++;
                    return;
                }
            }

            Free(key, e);
        }

        long bytes = ImagePixels.TextureBytes(tw, th);
        MakeRoom(bytes);
        var texture = _backend.Create(image, tw, th, shift);
        if (texture == null)
        {
            return;
        }

        Uploads++;
        _entries[key] = new Entry
        {
            Texture = texture,
            Owner = owner,
            Width = tw,
            Height = th,
            SourceWidth = w,
            SourceHeight = h,
            Hash = image.ContentHash,
            Bytes = bytes,
            LastUsed = Frame,
        };
        Bytes += bytes;
    }

    /// <summary>Evicts least recently drawn textures (not drawn this frame or the last) until <paramref name="incoming"/> more bytes fit the budget.</summary>
    private void MakeRoom(long incoming)
    {
        while (Bytes + incoming > Options.BudgetBytes)
        {
            long victimKey = 0;
            Entry? victim = null;
            foreach (var (key, e) in _entries)
            {
                if (e.LastUsed < Frame - 1 && (victim == null || e.LastUsed < victim.LastUsed))
                {
                    victim = e;
                    victimKey = key;
                }
            }

            if (victim == null)
            {
                return; // everything left is on screen
            }

            Free(victimKey, victim);
        }
    }

    private void Free(long key, Entry e)
    {
        _entries.Remove(key);
        Bytes -= e.Bytes;
        Evictions++;
        _backend.Release(e.Texture);
    }

    private static long Key(int owner, int imageId) => ((long)owner << 32) | (uint)imageId;

    private sealed class Entry
    {
        public T Texture = null!;
        public int Owner;
        public int Width;
        public int Height;
        public int SourceWidth;
        public int SourceHeight;
        public ulong Hash;
        public long Bytes;
        public long LastUsed;
    }
}
