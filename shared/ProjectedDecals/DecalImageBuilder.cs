using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Brutal.KtxApi;

namespace MeowSci.ProjectedDecals;

/// <summary>An image decoded to RGBA8: <see cref="Frames"/> frames of the same size, stacked top to bottom.</summary>
internal sealed record DecodedImage(int Width, int Height, int Frames, byte[] Rgba, int[] DelaysMs);

/// <summary>A decal image ready for the GPU: a KTX2 file's bytes (BC7 with every mip level) and its frame layout.</summary>
internal sealed record BuiltImage(byte[] Ktx2, DecalAtlas Atlas);

/// <summary>
/// Turns an image file into a block-compressed decal texture, off the game thread: decode (stb, which the game ships;
/// every frame of a GIF), lay the frames out in an atlas (<see cref="DecalAtlas"/>), build the mip chain on the CPU
/// (a GPU blit cannot write BC7), encode with the Basis encoder in the game's own <c>Ktx</c> library (UASTC) and
/// transcode to BC7: a quarter of the memory of RGBA8, at the cost of an encode the disk cache does once.
/// </summary>
/// <remarks>
/// stb's GIF loader is not wrapped by <c>Brutal.StbApi</c>, so it is called directly. Its flip-on-load setting is
/// left at the default (the game never sets it). Mip levels average colour weighted by alpha, so transparent pixels
/// (often black) do not darken a logo's edges as it shrinks into the distance.
/// </remarks>
internal static unsafe class DecalImageBuilder
{
    /// <summary>Bump when the output changes, so the disk cache rebuilds instead of serving stale files.</summary>
    public const int Version = 1;

    [DllImport("stb", EntryPoint = "stbi_load_from_memory", ExactSpelling = true)]
    private static extern byte* StbLoad(byte* buffer, int length, int* x, int* y, int* channels, int wanted);

    [DllImport("stb", EntryPoint = "stbi_load_gif_from_memory", ExactSpelling = true)]
    private static extern byte* StbLoadGif(byte* buffer, int length, int** delays, int* x, int* y, int* frames,
        int* channels, int wanted);

    [DllImport("stb", EntryPoint = "stbi_image_free", ExactSpelling = true)]
    private static extern void StbFree(void* pointer);

    /// <summary>True for a GIF file's bytes (its signature, whatever its extension).</summary>
    public static bool IsGif(ReadOnlySpan<byte> bytes)
        => bytes.Length >= 6 && bytes[0] == 'G' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == '8';

    /// <summary>Decodes any image stb reads; a GIF keeps every frame and its delays.</summary>
    public static DecodedImage Decode(byte[] bytes)
    {
        int width, height, channels, frames = 1;
        int* delays = null;
        byte* pixels;
        var gif = IsGif(bytes);
        fixed (byte* source = bytes)
            pixels = gif
                ? StbLoadGif(source, bytes.Length, &delays, &width, &height, &frames, &channels, 4)
                : StbLoad(source, bytes.Length, &width, &height, &channels, 4);
        if (pixels == null)
            throw new InvalidDataException("the image could not be decoded (not a PNG, GIF or other image stb reads)");
        try
        {
            if (width <= 0 || height <= 0 || frames <= 0)
                throw new InvalidDataException($"the image decoded as {width} x {height}, {frames} frame(s)");
            var length = checked((long)width * height * 4 * frames);
            var rgba = new byte[length];
            new ReadOnlySpan<byte>(pixels, checked((int)length)).CopyTo(rgba);
            var delaysMs = new int[frames];
            if (delays != null)
                new ReadOnlySpan<int>(delays, frames).CopyTo(delaysMs);
            return new DecodedImage(width, height, frames, rgba, delaysMs);
        }
        finally
        {
            StbFree(pixels);
            if (delays != null)
                StbFree(delays);
        }
    }

    /// <summary>
    /// Decodes <paramref name="bytes"/> and builds its BC7 texture, frames in an atlas no larger than
    /// <paramref name="maxDimension"/> on a side.
    /// </summary>
    public static BuiltImage Build(byte[] bytes, int maxDimension, out DecodedSize source)
    {
        var image = Decode(bytes);
        source = new DecodedSize(image.Width, image.Height, image.DelaysMs);
        var atlas = DecalAtlas.Layout(image.Width, image.Height, image.Frames, maxDimension, image.DelaysMs);
        var pixels = Compose(image, atlas);
        return new BuiltImage(EncodeBc7(pixels, atlas.Width, atlas.Height), atlas);
    }

    /// <summary>Lays the frames out in the atlas, each with its edge pixels repeated into its gutter.</summary>
    internal static byte[] Compose(DecodedImage image, DecalAtlas atlas)
    {
        var width = atlas.Width;
        var height = atlas.Height;
        var output = new byte[checked(width * height * 4)];
        var frameBytes = image.Width * image.Height * 4;
        for (var frame = 0; frame < image.Frames; frame++)
        {
            var source = new ReadOnlySpan<byte>(image.Rgba, frame * frameBytes, frameBytes);
            var (left, top) = atlas.FramePixel(frame);
            var g = atlas.FrameGutter;
            var w = atlas.FrameWidth;
            var h = atlas.FrameHeight;
            for (var y = -g; y < h + g; y++)
            {
                // Nearest source row for this atlas row (clamped: the gutter repeats the edge).
                var fy = Math.Clamp(y, 0, h - 1);
                for (var x = -g; x < w + g; x++)
                {
                    var fx = Math.Clamp(x, 0, w - 1);
                    Sample(source, image.Width, image.Height, w, h, fx, fy,
                        output.AsSpan(((top + y) * width + left + x) * 4, 4));
                }
            }
        }
        return output;
    }

    /// <summary>
    /// The pixel at (<paramref name="x"/>, <paramref name="y"/>) of the frame shrunk to <paramref name="w"/> x
    /// <paramref name="h"/>: the source pixel itself at full size, else the alpha-weighted average of the source
    /// pixels it covers.
    /// </summary>
    private static void Sample(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, int w, int h, int x, int y,
        Span<byte> into)
    {
        if (w == sourceWidth && h == sourceHeight)
        {
            source.Slice((y * sourceWidth + x) * 4, 4).CopyTo(into);
            return;
        }
        var x0 = x * sourceWidth / w;
        var x1 = Math.Max(x0 + 1, (x + 1) * sourceWidth / w);
        var y0 = y * sourceHeight / h;
        var y1 = Math.Max(y0 + 1, (y + 1) * sourceHeight / h);
        Average(source, sourceWidth, x0, x1, y0, y1, into);
    }

    private static void Average(ReadOnlySpan<byte> source, int stride, int x0, int x1, int y0, int y1, Span<byte> into)
    {
        long r = 0, g = 0, b = 0, a = 0, count = 0;
        for (var sy = y0; sy < y1; sy++)
            for (var sx = x0; sx < x1; sx++)
            {
                var i = (sy * stride + sx) * 4;
                var alpha = source[i + 3];
                r += source[i] * alpha;
                g += source[i + 1] * alpha;
                b += source[i + 2] * alpha;
                a += alpha;
                count++;
            }
        if (a > 0)
        {
            into[0] = (byte)((r + a / 2) / a);
            into[1] = (byte)((g + a / 2) / a);
            into[2] = (byte)((b + a / 2) / a);
        }
        else
        {
            into[0] = into[1] = into[2] = 0;
        }
        into[3] = (byte)((a + count / 2) / count);
    }

    /// <summary>The next mip level: each pixel the alpha-weighted average of the 2 x 2 (or 2 x 1) above it.</summary>
    internal static byte[] HalfSize(byte[] level, int width, int height, out int halfWidth, out int halfHeight)
    {
        halfWidth = Math.Max(1, width / 2);
        halfHeight = Math.Max(1, height / 2);
        var output = new byte[halfWidth * halfHeight * 4];
        for (var y = 0; y < halfHeight; y++)
            for (var x = 0; x < halfWidth; x++)
            {
                var x0 = x * width / halfWidth;
                var y0 = y * height / halfHeight;
                Average(level, width, x0, Math.Max(x0 + 1, (x + 1) * width / halfWidth), y0,
                    Math.Max(y0 + 1, (y + 1) * height / halfHeight), output.AsSpan((y * halfWidth + x) * 4, 4));
            }
        return output;
    }

    /// <summary>Encodes RGBA8 pixels, with a full mip chain, to a BC7 KTX2 file (zstd-deflated).</summary>
    internal static byte[] EncodeBc7(byte[] rgba, int width, int height)
    {
        var levels = 1 + (int)Math.Floor(Math.Log2(Math.Max(width, height)));
        var info = new KtxTextureCreateInfo
        {
            VkFormat = 37, // R8G8B8A8_UNORM, as the game uploads logos
            BaseWidth = (uint)width,
            BaseHeight = (uint)height,
            BaseDepth = 1,
            NumDimensions = 2,
            NumLevels = (uint)levels,
            NumLayers = 1,
            NumFaces = 1,
        };
        Check(KtxTexture2.Create(in info, KtxTextureCreateStorageEnum.TextureCreateAllocStorage, out var texture),
            "create");
        try
        {
            var level = rgba;
            var (w, h) = (width, height);
            for (var i = 0; i < levels; i++)
            {
                Check(texture.SetImageFromMemory((uint)i, 0, 0, level), $"set level {i}");
                if (i + 1 < levels)
                    level = HalfSize(level, w, h, out w, out h);
            }
            var parameters = KtxBasisParams.Create();
            parameters.Uastc = true;
            parameters.UastcFlags = KtxPackUastcFlagBits.LevelFastest;
            // Leave the game most of the CPU: this runs while it plays.
            parameters.ThreadCount = (uint)Math.Clamp(Environment.ProcessorCount / 4, 1, 8);
            Check(texture.CompressBasisEx(in parameters), "encode");
            Check(texture.TranscodeBasis(KtxTranscodeFmt.Bc7Rgba, 0), "transcode to BC7");
            Check(texture.DeflateZstd(3), "deflate");
            Check(texture.WriteToMemory(out var buffer), "write");
            using (buffer)
                return buffer.Span.ToArray();
        }
        finally
        {
            texture.Dispose();
        }
    }

    private static void Check(KtxErrorCode code, string step)
    {
        if (code != KtxErrorCode.Success)
            throw new InvalidOperationException($"BC7 {step} failed ({code})");
    }
}

/// <summary>
/// Built decal images on disk, so each image is encoded once: <c>&lt;key&gt;.ktx2</c> and <c>&lt;key&gt;.json</c> (its
/// frame layout and delays) per source file version. The key hashes the file's full path, size, write time and
/// <see cref="DecalImageBuilder.Version"/>, so an edited image or a new builder makes a new entry. Entries unused for
/// <see cref="PruneAfter"/> are deleted when the cache opens. Thread-safe for distinct keys.
/// </summary>
internal sealed class DecalImageDiskCache
{
    public static readonly TimeSpan PruneAfter = TimeSpan.FromDays(30);

    private sealed class Layout
    {
        public int Version { get; set; }
        public int FrameWidth { get; set; }
        public int FrameHeight { get; set; }
        public int Frames { get; set; }
        public int MaxDimension { get; set; }
        public int[] DelaysMs { get; set; } = Array.Empty<int>();
    }

    private readonly string _directory;

    public DecalImageDiskCache(string directory)
    {
        _directory = directory;
        Prune();
    }

    /// <summary>The key for one version of a source file (hex, 32 characters).</summary>
    public static string Key(string path, long length, DateTime lastWriteUtc, int maxDimension)
    {
        var text = $"{Path.GetFullPath(path).ToUpperInvariant()}|{length}|{lastWriteUtc.Ticks}|{maxDimension}|v{DecalImageBuilder.Version}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 16);
    }

    /// <summary>The built image for <paramref name="key"/>, or null when it is not cached (or unreadable).</summary>
    public BuiltImage? TryRead(string key)
    {
        try
        {
            var data = Path.Combine(_directory, key + ".ktx2");
            var meta = Path.Combine(_directory, key + ".json");
            if (!File.Exists(data) || !File.Exists(meta))
                return null;
            var layout = JsonSerializer.Deserialize<Layout>(File.ReadAllText(meta));
            if (layout == null || layout.Version != DecalImageBuilder.Version)
                return null;
            var atlas = DecalAtlas.Layout(layout.FrameWidth, layout.FrameHeight, layout.Frames, layout.MaxDimension,
                layout.DelaysMs);
            var bytes = File.ReadAllBytes(data);
            // Mark it used, so pruning keeps it.
            File.SetLastWriteTimeUtc(meta, DateTime.UtcNow);
            return new BuiltImage(bytes, atlas);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException
                                       or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Stores a built image (best effort: a failed write only costs a rebuild next time).</summary>
    public void Write(string key, BuiltImage image, DecodedSize source, int maxDimension)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            var data = Path.Combine(_directory, key + ".ktx2");
            var temp = data + ".tmp";
            File.WriteAllBytes(temp, image.Ktx2);
            File.Move(temp, data, overwrite: true);
            File.WriteAllText(Path.Combine(_directory, key + ".json"), JsonSerializer.Serialize(new Layout
            {
                Version = DecalImageBuilder.Version,
                FrameWidth = source.Width,
                FrameHeight = source.Height,
                Frames = image.Atlas.Frames,
                MaxDimension = maxDimension,
                DelaysMs = source.DelaysMs,
            }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"decals: could not cache a built image: {ex.Message}");
        }
    }

    private void Prune()
    {
        try
        {
            if (!Directory.Exists(_directory))
                return;
            var cutoff = DateTime.UtcNow - PruneAfter;
            foreach (var meta in Directory.EnumerateFiles(_directory, "*.json"))
            {
                if (File.GetLastWriteTimeUtc(meta) >= cutoff)
                    continue;
                File.Delete(meta);
                var data = Path.ChangeExtension(meta, ".ktx2");
                if (File.Exists(data))
                    File.Delete(data);
            }
            foreach (var data in Directory.EnumerateFiles(_directory, "*.ktx2"))
                if (!File.Exists(Path.ChangeExtension(data, ".json")))
                    File.Delete(data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"decals: pruning the image cache failed: {ex.Message}");
        }
    }
}

/// <summary>A source image's frame size and delays (what the cache needs to lay its atlas out again).</summary>
internal readonly record struct DecodedSize(int Width, int Height, int[] DelaysMs);
