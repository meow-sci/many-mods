using System.Runtime.InteropServices;

namespace Ghostty.Vt.Native;

// purrtty addition: the process-global system interface (sys.h) and the library allocator
// (allocator.h), bound for the PNG decoder (GhosttySys.SetPngDecoder).
internal static unsafe partial class NativeMethods
{
    /// <summary>GHOSTTY_SYS_OPT_DECODE_PNG (sys.h): input is the GhosttySysDecodePngFn pointer, or null.</summary>
    internal const int SysOptDecodePng = 2;

    [LibraryImport(LibraryName)]
    internal static partial int ghostty_sys_set(int option, void* value);

    [LibraryImport(LibraryName)]
    internal static partial byte* ghostty_alloc(void* allocator, nuint len);
}

// Mirrors GhosttySysImage (sys.h, frozen): u32 width, u32 height, u8* data, size_t data_len.
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GhosttySysImageNative
{
    public uint Width;
    public uint Height;
    public byte* Data;
    public nuint DataLength;
}
