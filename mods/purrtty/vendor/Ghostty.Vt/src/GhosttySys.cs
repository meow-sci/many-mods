using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ghostty.Vt.Native;

namespace Ghostty.Vt;

/// <summary>An image decoded to 8-bit RGBA, rows top-down, no padding (<c>Width * Height * 4</c> bytes).</summary>
public readonly record struct DecodedRgbaImage(int Width, int Height, byte[] Pixels);

/// <summary>
/// purrtty addition: libghostty-vt's process-global system interface (<c>sys.h</c>). The library cannot
/// decode PNG by itself: until a decoder is installed, every kitty graphics transmission with
/// <c>f=100</c> is rejected (the image is never stored, so later placements answer ENOENT).
/// </summary>
public static unsafe class GhosttySys
{
    private static readonly object s_lock = new();
    private static Func<ReadOnlySpan<byte>, DecodedRgbaImage?>? s_pngDecoder;

    /// <summary>
    /// Installs (or with null, removes) the PNG decoder the engine calls when a kitty graphics image
    /// arrives as PNG. Process-wide and not thread-safe in the library: call it before any terminal is
    /// in use on another thread. The callback runs on the thread feeding the terminal; it must not
    /// throw (exceptions are swallowed and reject the image) and should return null to reject.
    /// </summary>
    public static void SetPngDecoder(Func<ReadOnlySpan<byte>, DecodedRgbaImage?>? decoder)
    {
        lock (s_lock)
        {
            s_pngDecoder = decoder;
            delegate* unmanaged[Cdecl]<void*, void*, byte*, nuint, GhosttySysImageNative*, byte> fn = &DecodePng;
            int result = NativeMethods.ghostty_sys_set(NativeMethods.SysOptDecodePng, decoder is null ? null : fn);
            GhosttyException.ThrowIfFailure(result);
        }
    }

    /// <summary>True when a PNG decoder is installed.</summary>
    public static bool HasPngDecoder => s_pngDecoder is not null;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte DecodePng(void* userdata, void* allocator, byte* data, nuint dataLength, GhosttySysImageNative* output)
    {
        try
        {
            var decoder = s_pngDecoder;
            if (decoder is null || data is null || dataLength == 0 || dataLength > int.MaxValue)
            {
                return 0;
            }

            if (decoder(new ReadOnlySpan<byte>(data, (int)dataLength)) is not { } image
                || image.Width <= 0 || image.Height <= 0
                || (long)image.Width * image.Height * 4 != image.Pixels.Length)
            {
                return 0;
            }

            nuint length = (nuint)image.Pixels.Length;
            byte* buffer = NativeMethods.ghostty_alloc(allocator, length);
            if (buffer is null)
            {
                return 0; // over the library's per-image memory limit
            }

            image.Pixels.AsSpan().CopyTo(new Span<byte>(buffer, image.Pixels.Length));
            output->Width = (uint)image.Width;
            output->Height = (uint)image.Height;
            output->Data = buffer;
            output->DataLength = length;
            return 1;
        }
        catch
        {
            return 0;
        }
    }
}
