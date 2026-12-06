using System.Runtime.InteropServices;

namespace Ghostty.Vt.Native;

// purrtty addition: native imports + structs for selection and per-row selection
// ranges (libghostty-vt 1.0 selection.h / terminal.h).
internal static unsafe partial class NativeMethods
{
    // --- Selection derivation (snapshots; not installed until ghostty_terminal_set OPT_SELECTION=22) ---

    [LibraryImport(LibraryName)]
    internal static partial int ghostty_terminal_select_word(
        nint terminal, GhosttyTerminalSelectWordOptionsNative* options, GhosttySelectionNative* outSelection);

    [LibraryImport(LibraryName)]
    internal static partial int ghostty_terminal_select_line(
        nint terminal, GhosttyTerminalSelectLineOptionsNative* options, GhosttySelectionNative* outSelection);

    [LibraryImport(LibraryName)]
    internal static partial int ghostty_terminal_select_all(
        nint terminal, GhosttySelectionNative* outSelection);
}

// Note: GhosttySelectionNative is already defined in NativeMethods.cs (used by KittyGraphics).

// GhosttyTerminalSelectWordOptions (40 bytes): { size_t size; GhosttyGridRef ref (16); const uint32_t* boundary; size_t boundary_len; }
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GhosttyTerminalSelectWordOptionsNative
{
    public nuint Size;
    public GhosttyGridRefNative Ref;
    public uint* BoundaryCodepoints;
    public nuint BoundaryCodepointsLen;
}

// GhosttyTerminalSelectLineOptions:
//   (48 bytes) { size_t size; GhosttyGridRef ref (16); const uint32_t* whitespace; size_t whitespace_len; bool semantic_prompt_boundary; }
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GhosttyTerminalSelectLineOptionsNative
{
    public nuint Size;
    public GhosttyGridRefNative Ref;
    public uint* Whitespace;
    public nuint WhitespaceLen;
    public byte SemanticPromptBoundary;
}

// GhosttyRenderStateRowSelection: { size_t size; uint16_t start_x; uint16_t end_x; }
[StructLayout(LayoutKind.Sequential)]
internal struct GhosttyRenderStateRowSelectionNative
{
    public nuint Size;
    public ushort StartX;
    public ushort EndX;
}
