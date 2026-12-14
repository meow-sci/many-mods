using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.Numerics;

namespace SkyFawkes.Rendering;

/// <summary>Push constants of the compute passes. Sync with GasPush in Content/SkyFawkes/Gas.glsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GasPush
{
    public const uint Fresh = 1u, Count = 2u;

    public Vector4 FromCellX, FromCellY, FromCellZ;
    public int OtherCellsX, OtherCellsY, OtherCellsZ;
    public uint OtherFirst;
    public int DimX, DimY, DimZ;
    public uint ReadHalf;
    public float DtOverH, Mach, Gamma;
    public uint Flags;
    public float OpenThreshold, AfterglowDecay, MiddleFrom, MiddleTo;
    public Vector4 Turn;
}

/// <summary>One craft in one view. Sync with CraftDraw in Content/SkyFawkes/Glow.glsl, which says what each is.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CraftDraw
{
    public float4x4 CellToClip;
    public Vector4 Camera, Layer, Wake, Hull, Size, Streak, Trail;
    public Vector4 CellFromAsmbX, CellFromAsmbY, CellFromAsmbZ;
    public Vector4 Streamer, Ribbon, Spark, Hot, Cool, Copies;
}

/// <summary>Push constants of the draws. Sync with DrawPush in Content/SkyFawkes/Glow.glsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DrawPush
{
    public uint Craft, Layer;
    public Vector2 Pixel;
}
