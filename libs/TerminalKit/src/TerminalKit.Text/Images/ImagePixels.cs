using System.Runtime.InteropServices;

namespace TerminalKit.Text.Images;

/// <summary>
/// CPU pixel work between a decoded kitty image (straight-alpha sRGB RGBA8) and a GPU texture
/// (premultiplied RGBA8, the form every TerminalKit colour path uses): premultiplying, and box
/// downscaling of images larger than the texture size limit. Writes straight into the destination
/// (a mapped staging buffer), so it allocates nothing.
/// </summary>
public static class ImagePixels
{
    /// <summary>
    /// How many times an image must be halved so that neither side exceeds <paramref name="maxSize"/>
    /// (0 when it fits). Halving keeps the downscale a plain box filter.
    /// </summary>
    public static int Reduction(int width, int height, int maxSize)
    {
        maxSize = Math.Max(1, maxSize);
        int shift = 0;
        while (((width >> shift) > maxSize || (height >> shift) > maxSize) && shift < 30)
        {
            shift++;
        }

        return shift;
    }

    /// <summary>The texture size of an image after <paramref name="shift"/> halvings (at least 1x1).</summary>
    public static (int Width, int Height) Reduced(int width, int height, int shift)
        => (Math.Max(1, width >> shift), Math.Max(1, height >> shift));

    /// <summary>Mip levels of a full chain down to 1x1.</summary>
    public static int MipLevels(int width, int height)
    {
        int levels = 1;
        int size = Math.Max(width, height);
        while (size > 1)
        {
            size >>= 1;
            levels++;
        }

        return levels;
    }

    /// <summary>Bytes of a texture with a full mip chain (RGBA8).</summary>
    public static long TextureBytes(int width, int height)
    {
        long total = 0;
        int w = width, h = height;
        while (true)
        {
            total += (long)w * h * 4;
            if (w == 1 && h == 1)
            {
                return total;
            }

            w = Math.Max(1, w >> 1);
            h = Math.Max(1, h >> 1);
        }
    }

    /// <summary>
    /// Writes <paramref name="rgba"/> (straight alpha, <paramref name="width"/> x <paramref name="height"/>)
    /// premultiplied into <paramref name="destination"/>, reduced by <paramref name="shift"/> halvings
    /// (each destination pixel the average of its 2^shift square of premultiplied source pixels).
    /// </summary>
    public static void WritePremultiplied(ReadOnlySpan<byte> rgba, int width, int height, int shift, Span<byte> destination)
    {
        var (dw, dh) = Reduced(width, height, shift);
        if ((long)width * height * 4 > rgba.Length || (long)dw * dh * 4 > destination.Length)
        {
            throw new ArgumentException("pixel buffer too small");
        }

        var src = MemoryMarshal.Cast<byte, uint>(rgba.Slice(0, width * height * 4));
        var dst = MemoryMarshal.Cast<byte, uint>(destination.Slice(0, dw * dh * 4));
        if (shift == 0)
        {
            for (int i = 0; i < src.Length; i++)
            {
                dst[i] = Premultiply(src[i]);
            }

            return;
        }

        int f = 1 << shift;
        for (int dy = 0; dy < dh; dy++)
        {
            int sy0 = dy * f;
            int sy1 = Math.Min(height, sy0 + f);
            for (int dx = 0; dx < dw; dx++)
            {
                int sx0 = dx * f;
                int sx1 = Math.Min(width, sx0 + f);
                uint r = 0, g = 0, b = 0, a = 0;
                for (int sy = sy0; sy < sy1; sy++)
                {
                    var row = src.Slice(sy * width);
                    for (int sx = sx0; sx < sx1; sx++)
                    {
                        uint p = Premultiply(row[sx]);
                        r += p & 0xFF;
                        g += (p >> 8) & 0xFF;
                        b += (p >> 16) & 0xFF;
                        a += p >> 24;
                    }
                }

                uint n = (uint)((sy1 - sy0) * (sx1 - sx0));
                uint half = n / 2;
                dst[dy * dw + dx] = ((r + half) / n) | (((g + half) / n) << 8) | (((b + half) / n) << 16) | (((a + half) / n) << 24);
            }
        }
    }

    /// <summary>One little-endian RGBA8 pixel, premultiplied (rounded).</summary>
    public static uint Premultiply(uint p)
    {
        uint a = p >> 24;
        if (a == 255)
        {
            return p;
        }

        if (a == 0)
        {
            return 0;
        }

        uint r = Mul(p & 0xFF, a);
        uint g = Mul((p >> 8) & 0xFF, a);
        uint b = Mul((p >> 16) & 0xFF, a);
        return r | (g << 8) | (b << 16) | (a << 24);
    }

    // x * a / 255, rounded, without a division.
    private static uint Mul(uint x, uint a)
    {
        uint t = x * a + 128;
        return (t + (t >> 8)) >> 8;
    }
}
