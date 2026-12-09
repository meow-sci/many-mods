using System;
using System.Collections.Generic;
using System.IO;
using Brutal.TextureApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using KSA;
using RenderCore;

namespace MeowSci.ProjectedDecals;

/// <summary>How a decal image resolved on the GPU.</summary>
internal enum DecalImageState
{
    Ready,
    Missing,
    Failed,
}

/// <summary>
/// The image half of a projected-decal feature: PNG file path → a mod-owned GPU image occupying one
/// slot of KSA's bindless texture table, so the decal shader can address it with a single uint push
/// constant. Game thread only. Keys are absolute file paths; the consumer decides where images live.
/// </summary>
/// <remarks>
/// <para><b>Uploads.</b> PNGs are decoded with the game's own <c>TextureLoader</c> (stb forced to
/// 4 channels via <c>R8G8B8A8UNorm</c> — a 3-channel PNG would otherwise decode to the widely
/// unsupported R8G8B8), wrapped into a <c>SimpleVkTexture</c> with a full mip chain, and given a
/// slot with <c>BindlessTextureLibrary.AddTexture</c>. The table's layout is
/// UpdateAfterBind|PartiallyBound, so writing a slot while other slots are in flight is legal.</para>
/// <para><b>Hot swap.</b> Entries are keyed by file name + last-write time: when the file on disk
/// changes, the next <see cref="Resolve"/> frees the old slot and uploads the new bytes.</para>
/// <para><b>Deferred destroy.</b> A freed slot is safe immediately (<c>FreeTexture</c> rewrites
/// its descriptor to the engine's empty texture), but the image itself may still be sampled by
/// frames already recorded, so it waits out MaxFramesInFlight + 1 ticks in the retire queue.</para>
/// </remarks>
internal sealed class DecalTextureCache
{
    /// <summary>The default ceiling on a decal image's longest edge; larger sources are downscaled, not rejected.</summary>
    internal const int DefaultMaxDimension = 2048;

    /// <summary>A <c>maxDimension</c> that keeps every image at the size it was made (no downscale).</summary>
    internal const int NativeSize = 0;

    // Longest edge an upload keeps, or NativeSize. An RGBA8 image with mips costs about 5.6 MB at 1024 x 1024 and
    // 22 MB at 2048. The game's downscale picks the nearest pixel (no averaging), so thin lines can break.
    private readonly int _maxDimension;

    private sealed record Bound(SimpleVkTexture Image, int Handle, DateTime LastWriteUtc);

    private readonly Dictionary<string, Bound> _bound = new(StringComparer.OrdinalIgnoreCase);

    // Decodes that threw, keyed by name + the write time that failed, so a broken file is retried
    // exactly once per new version instead of on every resolve.
    private readonly Dictionary<string, DateTime> _failed = new(StringComparer.OrdinalIgnoreCase);

    private readonly List<(SimpleVkTexture Image, int TicksRemaining)> _retiring = new();
    private readonly string _tag;

    /// <param name="tag">The consuming mod's short name, for log lines and image debug names.</param>
    /// <param name="maxDimension">Longest edge kept on upload, larger images downscaled; <see cref="NativeSize"/>
    /// keeps every image as it is.</param>
    internal DecalTextureCache(string tag, int maxDimension = DefaultMaxDimension)
    {
        _tag = tag;
        _maxDimension = maxDimension;
    }

    /// <summary>The last decode/upload/bind fault text; empty while healthy.</summary>
    internal string LastError { get; private set; } = "";

    internal bool HasResources => _bound.Count != 0 || _retiring.Count != 0;

    /// <summary>
    /// The bindless slot for the current on-disk bytes of the PNG at <paramref name="path"/>, or null
    /// when the file is missing or failed to decode. Uploads lazily on first reference.
    /// </summary>
    internal int? Resolve(string path, out DecalImageState state)
    {
        var name = path;
        if (!File.Exists(path))
        {
            state = DecalImageState.Missing;
            return null;
        }

        var lastWrite = File.GetLastWriteTimeUtc(path);
        if (_bound.TryGetValue(name, out var bound))
        {
            if (bound.LastWriteUtc == lastWrite)
            {
                state = DecalImageState.Ready;
                return bound.Handle;
            }
            Release(name); // the file changed on disk — hot-swap to the new bytes
        }

        if (_failed.TryGetValue(name, out var failedWrite) && failedWrite == lastWrite)
        {
            state = DecalImageState.Failed;
            return null;
        }

        if (Program.GetRenderer() is not { } renderer || Program.Instance?.BindlessTextures is null)
        {
            // Transient (too early in startup) — report missing without latching a failure.
            state = DecalImageState.Missing;
            return null;
        }

        try
        {
            var live = Bind(renderer, name, path, lastWrite);
            _bound[name] = live;
            _failed.Remove(name);
            LastError = "";
            state = DecalImageState.Ready;
            return live.Handle;
        }
        catch (Exception ex)
        {
            _failed[name] = lastWrite;
            LastError = ex.Message;
            Console.WriteLine($"{_tag}: decal image '{Path.GetFileName(name)}' failed to load: {ex.Message}");
            state = DecalImageState.Failed;
            return null;
        }
    }

    /// <summary>
    /// Frees every image no placed decal references any more. Call after removals — a
    /// steady-state frame never walks this.
    /// </summary>
    internal void Reconcile(IReadOnlySet<string> referencedNames)
    {
        if (_bound.Count == 0)
            return;
        foreach (var name in new List<string>(_bound.Keys))
            if (!referencedNames.Contains(name))
                Release(name);
    }

    /// <summary>One tick: ages the retire queue and destroys whatever has outlived every frame in flight.</summary>
    internal void Drain()
    {
        for (var i = _retiring.Count - 1; i >= 0; i--)
        {
            var (image, ticks) = _retiring[i];
            if (--ticks > 0)
            {
                _retiring[i] = (image, ticks);
                continue;
            }
            _retiring.RemoveAt(i);
            DisposeImage(image);
        }
    }

    /// <summary>
    /// Frees every slot and destroys every image immediately. Only legal once the device is idle
    /// — the submod's teardown waits on the graphics queue first.
    /// </summary>
    internal void DisposeAll()
    {
        foreach (var name in new List<string>(_bound.Keys))
            Release(name);
        _failed.Clear();
        foreach (var (image, _) in _retiring)
            DisposeImage(image);
        _retiring.Clear();
    }

    /// <summary>Decodes one PNG into a mod-owned image and claims a bindless slot for it.</summary>
    private Bound Bind(Core.Renderer renderer, string name, string path, DateTime lastWrite)
    {
        if (Program.Instance?.BindlessTextures is not { } bindless)
            throw new InvalidOperationException("the bindless texture table is not available yet");

        var image = Upload(renderer, name, File.ReadAllBytes(path));
        var handle = -1;
        try
        {
            handle = bindless.AddTexture(image.VkImageView);
            return new Bound(image, handle, lastWrite);
        }
        catch
        {
            // Anything after AddTexture must give the slot back: retiring the image while a
            // claimed slot still points at it would leave the table sampling destroyed memory.
            if (handle >= 0)
                bindless.FreeTexture(handle);
            Retire(image);
            throw;
        }
    }

    private SimpleVkTexture Upload(Core.Renderer renderer, string name, byte[] bytes)
        => UploadPng(renderer, bytes, $"{_tag}:decals/{Path.GetFileName(name)}", _maxDimension, _tag);

    /// <summary>
    /// Decodes PNG bytes and uploads them as a mip-mapped RGBA8 image — the exact settings pair
    /// KSA's own <c>TextureReference.DoLoad</c> uses for game assets. Blocks until the upload is done.
    /// Also used for UI thumbnails (a smaller <paramref name="maxDimension"/>).
    /// </summary>
    /// <param name="debugName">Names the Vulkan image; must be non-empty.</param>
    /// <param name="maxDimension">Longest edge, larger sources downscaled; <see cref="NativeSize"/> for none.</param>
    /// <param name="tag">The consuming mod's short name, for log lines.</param>
    internal static SimpleVkTexture UploadPng(Core.Renderer renderer, byte[] bytes, string debugName, int maxDimension,
        string tag)
    {
        // Kept at its own size, an image must fit the graphics card. Past that limit Vulkan's behaviour is undefined
        // (some drivers accept it, others fail or lose the device), so refuse it here, before decoding.
        if (maxDimension <= NativeSize && PngSize(bytes) is var (width, height)
            && renderer.PhysicalDevice.GetProperties().Limits.MaxImageDimension2D is var limit and > 0
            && (width > limit || height > limit))
            throw new InvalidOperationException(
                $"it is {width} x {height} px, larger than this graphics card allows ({limit} px a side)");

        var decoded = TextureLoader.LoadFromMemory(bytes, TextureLoader.FormatType.Png,
            TextureAsset.LoadOptions(VkFormat.R8G8B8A8UNorm, Brutal.KtxApi.KtxTranscodeFmt.Rgba32));
        try
        {
            var asset = new TextureAsset(decoded, debugName);
            using var pool = renderer.Allocator.CreateStagingPool(renderer.Graphics, 1);
            var image = new SimpleVkTexture(renderer.Allocator, pool, asset,
                maxDimension > NativeSize
                    ? new SimpleVkTexture.CreateOptions(maxDimension,
                        SimpleVkTexture.CreateOptions.ReductionMethod.Downsample, fillMipChain: true)
                    : new SimpleVkTexture.CreateOptions(fillMipChain: true));
            pool.Submit().Wait();
            return image;
        }
        finally
        {
            DestroyDecoded(decoded, tag);
        }
    }

    /// <summary>
    /// Returns one slot to the library and queues its image for destruction. The slot is safe the
    /// moment it is freed; the image is not, so it waits out every frame in flight.
    /// </summary>
    /// <summary>Width and height from a PNG's IHDR header, or null when the bytes are not a PNG.</summary>
    private static (int Width, int Height)? PngSize(byte[] bytes)
    {
        if (bytes.Length < 24 || bytes[0] != 0x89 || bytes[1] != (byte)'P' || bytes[12] != (byte)'I'
            || bytes[13] != (byte)'H')
            return null;
        static int BigEndian(byte[] b, int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];
        return (BigEndian(bytes, 16), BigEndian(bytes, 20));
    }

    private void Release(string name)
    {
        if (!_bound.Remove(name, out var bound))
            return;
        try
        {
            Program.Instance?.BindlessTextures?.FreeTexture(bound.Handle);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{_tag}: bindless slot {bound.Handle} free failed: {ex.Message}");
        }
        Retire(bound.Image);
    }

    private void Retire(SimpleVkTexture image)
    {
        var frames = Program.GetRenderer()?.MaxFramesInFlight ?? 3;
        _retiring.Add((image, frames + 1));
    }

    /// <summary>
    /// Frees the decoded CPU-side image. <c>ITexture</c> is neither IDisposable nor finalized —
    /// only the concrete loaders expose a public Destroy() — so without this every upload leaks
    /// its native decode buffer.
    /// </summary>
    private static void DestroyDecoded(Brutal.TextureApi.ITexture texture, string tag)
    {
        try
        {
            switch (texture)
            {
                case Brutal.TextureApi.Stb.StbTexture stb: stb.Destroy(); break;
                case Brutal.TextureApi.Ktx.KtxTexture ktx: ktx.Destroy(); break;
                case Brutal.TextureApi.Gli.GliTexture gli: gli.Destroy(); break;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{tag}: decode cleanup failed: {ex.Message}");
        }
    }

    private void DisposeImage(SimpleVkTexture image)
    {
        try
        {
            image.Dispose();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{_tag}: decal image disposal failed: {ex.Message}");
        }
    }
}
