using System;
using System.IO;

namespace MeowSci.Influenced.Core;

/// <summary>How a logo is laid onto a vessel. <see cref="Auto"/> takes the image's aspect ratio.</summary>
public enum LogoOrientation
{
    Auto,
    Horizontal,
    Vertical,
    Square,
}

/// <summary>Logo shape rules: classification by aspect ratio and reading PNG sizes without decoding.</summary>
public static class LogoShape
{
    /// <summary>Wider than this (width / height) is horizontal; narrower than its inverse is vertical.</summary>
    public const double SquareTolerance = 1.25;

    /// <summary>The orientation a <paramref name="width"/> × <paramref name="height"/> image classifies as.</summary>
    public static LogoOrientation Classify(int width, int height)
    {
        if (width <= 0 || height <= 0)
            return LogoOrientation.Square;
        var aspect = (double)width / height;
        if (aspect > SquareTolerance)
            return LogoOrientation.Horizontal;
        if (aspect < 1.0 / SquareTolerance)
            return LogoOrientation.Vertical;
        return LogoOrientation.Square;
    }

    /// <summary><paramref name="chosen"/> unless it is <see cref="LogoOrientation.Auto"/>, then the classified shape.</summary>
    public static LogoOrientation Resolve(LogoOrientation chosen, int width, int height)
        => chosen == LogoOrientation.Auto ? Classify(width, height) : chosen;

    /// <summary>The image files a brand holds: PNG, and GIF (animated or not).</summary>
    public static readonly string[] Extensions = { ".png", ".gif" };

    /// <summary>True for a file name a brand can hold (<see cref="Extensions"/>).</summary>
    public static bool IsImageFile(string fileName)
    {
        foreach (var extension in Extensions)
            if (fileName.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>Reads a PNG's or GIF's pixel size from its header; false if it is neither.</summary>
    public static bool TryReadImageSize(string path, out int width, out int height)
    {
        width = height = 0;
        try
        {
            Span<byte> header = stackalloc byte[24];
            using var stream = File.OpenRead(path);
            var read = stream.ReadAtLeast(header, 24, throwOnEndOfStream: false);
            return TryReadPngSize(header[..read], out width, out height)
                   || TryReadGifSize(header[..read], out width, out height);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Reads a GIF's logical screen size (bytes 6 to 9, little-endian); false if it is not a GIF.</summary>
    public static bool TryReadGifSize(ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = height = 0;
        if (header.Length < 10 || header[0] != 'G' || header[1] != 'I' || header[2] != 'F' || header[3] != '8'
            || (header[4] != '7' && header[4] != '9') || header[5] != 'a')
            return false;
        width = header[6] | (header[7] << 8);
        height = header[8] | (header[9] << 8);
        return width > 0 && height > 0;
    }

    /// <summary>Reads a PNG's pixel size from its IHDR chunk (the first 24 bytes); false if it is not a PNG.</summary>
    public static bool TryReadPngSize(string path, out int width, out int height)
    {
        width = height = 0;
        try
        {
            Span<byte> header = stackalloc byte[24];
            using var stream = File.OpenRead(path);
            if (stream.ReadAtLeast(header, 24, throwOnEndOfStream: false) < 24)
                return false;
            return TryReadPngSize(header, out width, out height);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Reads a PNG's pixel size from its first 24 bytes.</summary>
    public static bool TryReadPngSize(ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = height = 0;
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (header.Length < 24 || !header[..8].SequenceEqual(signature))
            return false;
        // IHDR is always the first chunk: length(4) "IHDR"(4) width(4, big-endian) height(4).
        if (header[12] != (byte)'I' || header[13] != (byte)'H' || header[14] != (byte)'D' || header[15] != (byte)'R')
            return false;
        width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        return width > 0 && height > 0;
    }
}
