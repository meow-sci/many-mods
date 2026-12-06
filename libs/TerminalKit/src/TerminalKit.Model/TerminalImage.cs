namespace TerminalKit.Model;

/// <summary>
/// A decoded image (tightly-packed 32-bpp RGBA) the frontend has not uploaded yet.
/// The backend decodes kitty-graphics payloads (zlib inflate + PNG/raw) into this
/// renderer-neutral form so the frontend only has to upload + draw — no engine or
/// codec types cross the seam. Emitted once, the first frame an image id is seen
/// (or when its content changes, signalled by a new <see cref="ContentVersion"/>).
/// </summary>
public sealed class TerminalImage
{
    /// <summary>Source image id; matches <see cref="ImagePlacement.ImageId"/>.</summary>
    public int ImageId { get; init; }

    /// <summary>Bumps when the bytes for this id change, so a cached texture is invalidated.</summary>
    public long ContentVersion { get; init; }

    /// <summary>
    /// A hash of the image's stored payload (0: unknown). The same id arriving again with the same
    /// hash (an image scrolled back into view) can keep its existing texture instead of re-uploading.
    /// </summary>
    public ulong ContentHash { get; init; }

    public int Width { get; init; }
    public int Height { get; init; }

    private byte[] _rgba = [];

    /// <summary>Tightly packed RGBA8888, length == Width * Height * 4.</summary>
    public byte[] Rgba
    {
        get => _rgba;
        init => _rgba = value;
    }

    /// <summary>Releases the pixel buffer after GPU upload to free the LOH allocation immediately.</summary>
    public void ClearPixelData() => _rgba = [];
}
