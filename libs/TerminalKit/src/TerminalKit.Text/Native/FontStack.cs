using System.Runtime.InteropServices;

namespace TerminalKit.Text.Native;

// Managed mirror of natives/fontstack/shim/fontstack.c. Every type here is blittable and every
// import is a LibraryImport with blittable parameters, so calls marshal nothing and allocate
// nothing. Keep the struct layouts in step with the C file.

[Flags]
internal enum FsFaceFlags
{
    None = 0,
    Scalable = 1 << 0,
    FixedPitch = 1 << 1,
    ColorLayers = 1 << 2,
    ColorPaint = 1 << 3,
    ColorPng = 1 << 4,
    ColorSvg = 1 << 5,
    Bold = 1 << 6,
    Italic = 1 << 7,

    AnyColor = ColorLayers | ColorPaint | ColorPng,
}

[Flags]
internal enum FsRenderFlags
{
    HintLight = 1 << 0,
    NoHinting = 1 << 1,
    Bold = 1 << 2,
    Italic = 1 << 3,
    Color = 1 << 4,
    HintNormal = 1 << 5,
}

internal enum FsFormat
{
    A8 = 0,
    BgraPremul = 1,
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsFaceInfo
{
    public int UnitsPerEm;
    public int Ascender;
    public int Descender;
    public int Height;
    public int UnderlinePosition;
    public int UnderlineThickness;
    public int StrikeoutPosition;
    public int StrikeoutThickness;
    public int CapHeight;
    public int XHeight;
    public int NumGlyphs;
    public FsFaceFlags Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsSizeMetrics
{
    public float Ascender;
    public float Descender;
    public float Height;
    public float MaxAdvance;
    public float CellAdvance;
    public float UnderlinePosition;
    public float UnderlineThickness;
    public float StrikeoutPosition;
    public float StrikeoutThickness;
    public float CapHeight;
    public float XHeight;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FsBitmap
{
    public int Width;
    public int Height;
    public int Pitch;
    public int Left;
    public int Top;
    public FsFormat Format;
    public float Advance;
    public int Reserved;
    public byte* Buffer;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FsGlyphPos
{
    public uint Glyph;
    public uint Cluster;
    public float XAdvance;
    public float XOffset;
    public float YOffset;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FsGpuBlob
{
    public byte* Data;
    public int Length;
    public int Empty;
    public float XBearing;
    public float YBearing;
    public float Width;
    public float Height;
}

internal static unsafe partial class FontStack
{
    public const string Library = "fontstack";

    public const int ShapeNoLigatures = 1;

    public const int ShaderFragmentCommon = 0;
    public const int ShaderFragmentDraw = 1;
    public const int ShaderFragmentPaint = 2;
    public const int ShaderVertex = 3;

    [LibraryImport(Library)] public static partial byte* fs_version();
    [LibraryImport(Library)] public static partial byte* fs_harfbuzz_version();
    [LibraryImport(Library)] public static partial int fs_freetype_version();

    [LibraryImport(Library)] public static partial nint fs_ctx_create();
    [LibraryImport(Library)] public static partial void fs_ctx_destroy(nint ctx);

    [LibraryImport(Library)] public static partial int fs_face_count(nint ctx, byte* data, int length);
    [LibraryImport(Library)] public static partial nint fs_face_open(nint ctx, byte* data, int length, int index);
    [LibraryImport(Library)] public static partial nint fs_face_open_file(nint ctx, byte* utf8Path, int index);
    [LibraryImport(Library)] public static partial int fs_file_face_count(nint ctx, byte* utf8Path);
    [LibraryImport(Library)] public static partial void fs_face_close(nint face);
    [LibraryImport(Library)] public static partial int fs_face_info_get(nint face, FsFaceInfo* info);
    [LibraryImport(Library)] public static partial int fs_face_name(nint face, int which, byte* buffer, int capacity);
    [LibraryImport(Library)] public static partial uint fs_face_glyph(nint face, uint codepoint);
    [LibraryImport(Library)] public static partial uint fs_face_variation_glyph(nint face, uint codepoint, uint selector);
    [LibraryImport(Library)] public static partial int fs_face_glyph_is_color(nint face, uint glyph);
    [LibraryImport(Library)] public static partial int fs_face_has_ligatures(nint face);

    [LibraryImport(Library)] public static partial int fs_size_metrics_get(nint face, float px, FsRenderFlags flags, FsSizeMetrics* metrics);
    [LibraryImport(Library)] public static partial int fs_render(nint face, float px, uint glyph, FsRenderFlags flags, FsBitmap* bitmap);
    [LibraryImport(Library)] public static partial int fs_shape(nint face, float px, uint* text, int count, int flags, FsGlyphPos* output, int capacity);

    [LibraryImport(Library)] public static partial nint fs_gpu_create();
    [LibraryImport(Library)] public static partial void fs_gpu_destroy(nint gpu);
    [LibraryImport(Library)] public static partial int fs_gpu_encode_glyph(nint gpu, nint face, uint glyph, int paint, int style, FsGpuBlob* blob);
    [LibraryImport(Library)] public static partial void fs_gpu_path_begin(nint gpu, int unitsPerEm);
    [LibraryImport(Library)] public static partial void fs_gpu_move_to(nint gpu, float x, float y);
    [LibraryImport(Library)] public static partial void fs_gpu_line_to(nint gpu, float x, float y);
    [LibraryImport(Library)] public static partial void fs_gpu_quad_to(nint gpu, float cx, float cy, float x, float y);
    [LibraryImport(Library)] public static partial void fs_gpu_cubic_to(nint gpu, float c1x, float c1y, float c2x, float c2y, float x, float y);
    [LibraryImport(Library)] public static partial void fs_gpu_close_path(nint gpu);
    [LibraryImport(Library)] public static partial int fs_gpu_path_encode(nint gpu, FsGpuBlob* blob);
    [LibraryImport(Library)] public static partial byte* fs_gpu_shader(int which);

    /// <summary>Reads a NUL-terminated UTF-8 string the library owns (version and shader sources).</summary>
    public static string? Utf8(byte* s) => s == null ? null : Marshal.PtrToStringUTF8((nint)s);
}
