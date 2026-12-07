using System.Runtime.InteropServices;
using Ghostty.Vt.Enums;
using Ghostty.Vt.Native;

namespace Ghostty.Vt;

// purrtty addition: managed wrapper over libghostty's read-only kitty graphics
// C API. The engine parses and stores images + placements from APC graphics
// commands inside Terminal.VTWrite; this surface only *reads* them so the
// frontend can composite the bitmaps. There is no command-injection API —
// images come from the shell. All access must be on the engine's tick thread
// (gotcha 1): the storage/image handles are raw pointers into engine-owned maps,
// valid only until the next mutating engine call.

/// <summary>Static metadata about a stored kitty graphics image.</summary>
public readonly struct KittyImageInfo
{
    public uint ImageId { get; init; }
    public uint Width { get; init; }
    public uint Height { get; init; }
    public KittyImageFormat Format { get; init; }
    public KittyImageCompression Compression { get; init; }
}

/// <summary>
/// Render-ready info for one placement, computed by libghostty against the live
/// terminal (cell metrics, scroll position). <see cref="ViewportVisible"/> is
/// false for placements scrolled off-screen and for virtual (Unicode-placeholder)
/// placements, which have no fixed screen position.
/// </summary>
public readonly struct KittyPlacementRenderInfo
{
    public uint ImageId { get; init; }
    public uint PlacementId { get; init; }
    public bool IsVirtual { get; init; }
    public int Z { get; init; }
    /// <summary>purrtty addition: pixel offset of the image's top-left within its first cell (kitty <c>X=</c> / <c>Y=</c>), in cell pixels.</summary>
    public uint OffsetX { get; init; }
    public uint OffsetY { get; init; }
    public uint PixelWidth { get; init; }
    public uint PixelHeight { get; init; }
    public uint GridCols { get; init; }
    public uint GridRows { get; init; }
    /// <summary>Top-left column of the placement in the viewport (0-based).</summary>
    public int ViewportCol { get; init; }
    /// <summary>Top-left row in the viewport; negative when scrolled partly above the top.</summary>
    public int ViewportRow { get; init; }
    public bool ViewportVisible { get; init; }
    /// <summary>Source crop rect within the (decoded) image, in pixels. 0-size means full image.</summary>
    public uint SourceX { get; init; }
    public uint SourceY { get; init; }
    public uint SourceWidth { get; init; }
    public uint SourceHeight { get; init; }
}

// Mirrors GhosttyKittyGraphicsPlacementRenderInfo (kitty_graphics.h: size,u32×4,i32×2,bool(1B),u32×4;
// 56 bytes, unchanged in the 1.0 ABI). Field order/offsets must
// match exactly; `Size` is set to sizeof before the call (native rejects undersize).
[StructLayout(LayoutKind.Sequential)]
internal struct KittyPlacementRenderInfoNative
{
    public nuint Size;
    public uint PixelWidth;
    public uint PixelHeight;
    public uint GridCols;
    public uint GridRows;
    public int ViewportCol;
    public int ViewportRow;
    public byte ViewportVisible; // Zig bool = 1 byte
    public uint SourceX;
    public uint SourceY;
    public uint SourceWidth;
    public uint SourceHeight;
}

// Native GhosttyKittyGraphicsImageData indices (libghostty-vt 1.0 kitty_graphics.h).
internal enum KittyImageDataKey
{
    Id = 1,
    Number = 2,
    Width = 3,
    Height = 4,
    Format = 5,
    Compression = 6,
    /// <summary>GhosttyString: the stored, fully decoded pixels (NO_VALUE while still pending).</summary>
    Pixels = 7,
    /// <summary>size_t: width * height * bpp, available before the pixels arrive.</summary>
    ExpectedLen = 8,
    /// <summary>uint64_t: changes on every add/replace of this image id (never 0 for a stored image).</summary>
    Generation = 9,
}

// Native GhosttyKittyGraphicsPlacementData indices (the subset we read).
internal enum KittyPlacementDataKey
{
    ImageId = 1,
    PlacementId = 2,
    IsVirtual = 3,
    // purrtty addition: the in-cell pixel offset (kitty X= / Y=), uint32.
    XOffset = 4,
    YOffset = 5,
    Z = 12,
}

/// <summary>
/// Reusable cursor over the active screen's kitty graphics placements. The
/// single-threaded surface owns one and reuses it across frames: each tick call
/// <see cref="Reset"/> once, then <see cref="MoveNext"/> + <see cref="Current"/>
/// in a loop, optionally pulling image bytes via <see cref="CopyImageData"/>.
/// </summary>
public sealed unsafe class KittyPlacementCursor : IDisposable
{
    private readonly Terminal _terminal;
    private nint _iterator;
    private nint _storage;

    public KittyPlacementCursor(Terminal terminal)
    {
        _terminal = terminal;
        nint iter;
        var result = NativeMethods.ghostty_kitty_graphics_placement_iterator_new(nint.Zero, &iter);
        GhosttyException.ThrowIfFailure(result);
        _iterator = iter;
    }

    /// <summary>
    /// Rebinds the cursor to the active screen's current placement set and resets
    /// traversal. Call once per tick before iterating. Returns false if the engine
    /// has no kitty graphics storage (built without support) — treat as "no images".
    /// </summary>
    public bool Reset(KittyPlacementLayer layer = KittyPlacementLayer.All)
    {
        ThrowIfDisposed();

        // Storage handle for the *active* screen (changes across main/alt switches),
        // so it must be re-fetched every tick.
        nint storage = nint.Zero;
        NativeMethods.ghostty_terminal_get(
            _terminal.NativeHandle, (int)TerminalData.KittyGraphics, &storage);
        if (storage == nint.Zero)
        {
            return false;
        }

        _storage = storage;

        // GHOSTTY_KITTY_GRAPHICS_PLACEMENT_ITERATOR_OPT_LAYER (1) takes a uint32 mask with one bit
        // per GhosttyImageLayer (BELOW_BACKGROUND=0, BELOW_TEXT=1, ABOVE_TEXT=2); 0 = no filter.
        uint layerMask = layer == KittyPlacementLayer.All ? 0u : 1u << ((int)layer - 1);
        NativeMethods.ghostty_kitty_graphics_placement_iterator_set(_iterator, 1, &layerMask);

        // Data index 1 = placement_iterator: binds the iterator to the storage's
        // placement map and resets it (preserving the layer filter).
        nint iter = _iterator;
        var result = NativeMethods.ghostty_kitty_graphics_get(_storage, 1, &iter);
        return result == 0;
    }

    /// <summary>Advances to the next placement matching the layer filter.</summary>
    public bool MoveNext()
    {
        ThrowIfDisposed();
        return NativeMethods.ghostty_kitty_graphics_placement_next(_iterator);
    }

    /// <summary>
    /// Computed render info for the current placement (valid after <see cref="MoveNext"/>
    /// returned true), or null if the placement's backing image is gone.
    /// </summary>
    public KittyPlacementRenderInfo? Current
    {
        get
        {
            ThrowIfDisposed();

            uint imageId = 0, placementId = 0;
            byte isVirtual = 0;
            int z = 0;
            uint xOffset = 0, yOffset = 0;
            NativeMethods.ghostty_kitty_graphics_placement_get(_iterator, (int)KittyPlacementDataKey.ImageId, &imageId);
            NativeMethods.ghostty_kitty_graphics_placement_get(_iterator, (int)KittyPlacementDataKey.XOffset, &xOffset);
            NativeMethods.ghostty_kitty_graphics_placement_get(_iterator, (int)KittyPlacementDataKey.YOffset, &yOffset);
            NativeMethods.ghostty_kitty_graphics_placement_get(_iterator, (int)KittyPlacementDataKey.PlacementId, &placementId);
            NativeMethods.ghostty_kitty_graphics_placement_get(_iterator, (int)KittyPlacementDataKey.IsVirtual, &isVirtual);
            NativeMethods.ghostty_kitty_graphics_placement_get(_iterator, (int)KittyPlacementDataKey.Z, &z);

            nint image = NativeMethods.ghostty_kitty_graphics_image(_storage, imageId);
            if (image == nint.Zero)
            {
                return null;
            }

            var native = new KittyPlacementRenderInfoNative
            {
                Size = (nuint)sizeof(KittyPlacementRenderInfoNative),
            };
            var result = NativeMethods.ghostty_kitty_graphics_placement_render_info(
                _iterator, image, _terminal.NativeHandle, &native);
            if (result != 0)
            {
                return null;
            }

            return new KittyPlacementRenderInfo
            {
                ImageId = imageId,
                PlacementId = placementId,
                IsVirtual = isVirtual != 0,
                Z = z,
                OffsetX = xOffset,
                OffsetY = yOffset,
                PixelWidth = native.PixelWidth,
                PixelHeight = native.PixelHeight,
                GridCols = native.GridCols,
                GridRows = native.GridRows,
                ViewportCol = native.ViewportCol,
                ViewportRow = native.ViewportRow,
                ViewportVisible = native.ViewportVisible != 0,
                SourceX = native.SourceX,
                SourceY = native.SourceY,
                SourceWidth = native.SourceWidth,
                SourceHeight = native.SourceHeight,
            };
        }
    }

    /// <summary>Static info for a stored image by id (uses the last <see cref="Reset"/> storage); null if absent.</summary>
    public KittyImageInfo? GetImage(uint imageId)
    {
        ThrowIfDisposed();
        if (_storage == nint.Zero)
        {
            return null;
        }

        nint image = NativeMethods.ghostty_kitty_graphics_image(_storage, imageId);
        if (image == nint.Zero)
        {
            return null;
        }

        uint id = 0, width = 0, height = 0;
        int format = 0, compression = 0;
        NativeMethods.ghostty_kitty_graphics_image_get(image, (int)KittyImageDataKey.Id, &id);
        NativeMethods.ghostty_kitty_graphics_image_get(image, (int)KittyImageDataKey.Width, &width);
        NativeMethods.ghostty_kitty_graphics_image_get(image, (int)KittyImageDataKey.Height, &height);
        NativeMethods.ghostty_kitty_graphics_image_get(image, (int)KittyImageDataKey.Format, &format);
        NativeMethods.ghostty_kitty_graphics_image_get(image, (int)KittyImageDataKey.Compression, &compression);

        return new KittyImageInfo
        {
            ImageId = id,
            Width = width,
            Height = height,
            Format = (KittyImageFormat)format,
            Compression = (KittyImageCompression)compression,
        };
    }

    /// <summary>
    /// Returns the raw data length in bytes for the stored image, or -1 if absent/empty.
    /// Cheaper than <see cref="CopyImageData"/> — does not allocate; used to detect
    /// re-transmission of the same image id (same id, different length → new content).
    /// </summary>
    public long GetImageDataLen(uint imageId)
    {
        ThrowIfDisposed();
        if (_storage == nint.Zero)
        {
            return -1;
        }

        nint image = NativeMethods.ghostty_kitty_graphics_image(_storage, imageId);
        if (image == nint.Zero)
        {
            return -1;
        }

        return TryGetPixels(image, out _, out nuint dataLen) ? (long)dataLen : -1;
    }

    // The stored pixels as a borrowed GhosttyString. False when the image has no pixels yet
    // (a pending chunked transmission reports GHOSTTY_NO_VALUE) or they are empty.
    private static bool TryGetPixels(nint image, out nint dataPtr, out nuint dataLen)
    {
        GhosttyStringNative pixels = default;
        if (NativeMethods.ghostty_kitty_graphics_image_get(image, (int)KittyImageDataKey.Pixels, &pixels) != 0
            || pixels.Ptr == nint.Zero || pixels.Len == 0)
        {
            dataPtr = nint.Zero;
            dataLen = 0;
            return false;
        }

        dataPtr = pixels.Ptr;
        dataLen = pixels.Len;
        return true;
    }

    /// <summary>
    /// purrtty addition: FNV-1a-64 content hash of the stored image payload, computed straight
    /// over the engine's buffer (8-byte lanes, no copy, no allocation), or null if absent/empty.
    /// This is the change signal for video-style delete + re-transmit of one image id: the data
    /// <b>length</b> alone is not usable (raw-format frames all have identical length, and
    /// compressed frames collide), which froze the frontend texture on frame 1. Not
    /// cryptographic — a change detector.
    /// </summary>
    public ulong? HashImageData(uint imageId)
    {
        ThrowIfDisposed();
        if (_storage == nint.Zero)
        {
            return null;
        }

        nint image = NativeMethods.ghostty_kitty_graphics_image(_storage, imageId);
        if (image == nint.Zero)
        {
            return null;
        }

        if (!TryGetPixels(image, out nint dataPtr, out nuint dataLen))
        {
            return null;
        }

        var span = new ReadOnlySpan<byte>((void*)dataPtr, (int)dataLen);
        const ulong prime = 1099511628211;
        ulong hash = 14695981039346656037;
        var lanes = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ulong>(span[..(span.Length & ~7)]);
        foreach (ulong lane in lanes)
        {
            hash = (hash ^ lane) * prime;
        }

        for (int i = span.Length & ~7; i < span.Length; i++)
        {
            hash = (hash ^ span[i]) * prime;
        }

        return hash;
    }

    /// <summary>
    /// Copies the stored image pixels for <paramref name="imageId"/> (the 1.0 engine always stores
    /// fully decoded pixels: zlib is inflated and PNG decoded at transmission time) into a new array, or null if absent/empty. The engine owns the buffer only for
    /// the current tick, so the copy must happen before any further engine mutation.
    /// </summary>
    public byte[]? CopyImageData(uint imageId)
    {
        ThrowIfDisposed();
        if (_storage == nint.Zero)
        {
            return null;
        }

        nint image = NativeMethods.ghostty_kitty_graphics_image(_storage, imageId);
        if (image == nint.Zero)
        {
            return null;
        }

        if (!TryGetPixels(image, out nint dataPtr, out nuint dataLen))
        {
            return null;
        }

        var bytes = new byte[(int)dataLen];
        new ReadOnlySpan<byte>((void*)dataPtr, (int)dataLen).CopyTo(bytes);
        return bytes;
    }

    /// <summary>
    /// purrtty addition (gatOS PERF_IMPROVEMENT_PLAN.md P5): copies up to
    /// <paramref name="destination"/>.Length bytes of the stored payload for
    /// <paramref name="imageId"/> straight into caller-owned memory — no intermediate
    /// allocation (video streams re-transmit a ~5 MB payload every frame; the copy-per-frame
    /// path was pure LOH churn). Returns the bytes copied, or -1 if the image is absent/empty.
    /// The engine owns its buffer only for the current tick, so consume before any further
    /// engine mutation.
    /// </summary>
    public int ReadImageData(uint imageId, Span<byte> destination)
    {
        ThrowIfDisposed();
        if (_storage == nint.Zero)
        {
            return -1;
        }

        nint image = NativeMethods.ghostty_kitty_graphics_image(_storage, imageId);
        if (image == nint.Zero)
        {
            return -1;
        }

        if (!TryGetPixels(image, out nint dataPtr, out nuint dataLen))
        {
            return -1;
        }

        int take = (int)Math.Min((ulong)destination.Length, dataLen);
        new ReadOnlySpan<byte>((void*)dataPtr, take).CopyTo(destination);
        return take;
    }

    private void ThrowIfDisposed()
    {
        if (_iterator == nint.Zero)
        {
            throw new ObjectDisposedException(nameof(KittyPlacementCursor));
        }
    }

    public void Dispose()
    {
        if (_iterator != nint.Zero)
        {
            NativeMethods.ghostty_kitty_graphics_placement_iterator_free(_iterator);
            _iterator = nint.Zero;
        }
    }
}
