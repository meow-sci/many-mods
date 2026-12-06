using TerminalKit.Text.Fonts;
using TerminalKit.Text.Native;
using TerminalKit.Text.Sprites;

namespace TerminalKit.Text.Gpu;

/// <summary>An hb-gpu encoded glyph: where its blob is and its ink box in its own units (y up).</summary>
public readonly struct WorldGlyph
{
    public WorldGlyph(uint offset, float xBearing, float yBearing, float width, float height, float unitsPerEm, bool paint)
    {
        Offset = offset;
        XBearing = xBearing;
        YBearing = yBearing;
        Width = width;
        Height = height;
        UnitsPerEm = unitsPerEm;
        Paint = paint;
        Valid = true;
    }

    /// <summary>False for blank or failed glyphs: nothing to draw.</summary>
    public bool Valid { get; }

    /// <summary>Texel offset in the <see cref="GpuGlyphStore"/>.</summary>
    public uint Offset { get; }

    /// <summary>Left of the ink box, from the pen, in glyph units.</summary>
    public float XBearing { get; }

    /// <summary>Top of the ink box, above the baseline, in glyph units.</summary>
    public float YBearing { get; }

    public float Width { get; }

    /// <summary>Ink height, negative (HarfBuzz extents: top + height = bottom).</summary>
    public float Height { get; }

    /// <summary>Glyph units per em (font units, or the sprite encoding's scale).</summary>
    public float UnitsPerEm { get; }

    /// <summary>A colour paint program (COLR) rather than an outline.</summary>
    public bool Paint { get; }
}

/// <summary>
/// hb-gpu glyphs for in-world text, shared by every terminal and every size (blobs are in font units,
/// so one encoding serves any scale and angle). Outlines carry synthetic bold/italic baked in; colour
/// glyphs are encoded as hb-gpu paint programs. Sprite glyphs are drawn with the sprite font in
/// continuous coordinates and encoded through hb-gpu's path API, per cell shape.
/// Render thread only.
/// </summary>
public sealed unsafe class WorldGlyphCache : IDisposable
{
    /// <summary>Sprite encoding units per sprite pixel (hb-gpu stores 16-bit integer coordinates).</summary>
    private const float SpriteUnits = 16f;

    private readonly GpuGlyphStore _store;
    private readonly Dictionary<ulong, WorldGlyph> _glyphs = new();
    private readonly Dictionary<SpriteKey, WorldGlyph> _sprites = new();
    private nint _gpu;
    private int _generation;

    public WorldGlyphCache(GpuGlyphStore store)
    {
        _store = store;
        _generation = store.Generation;
    }

    public int Count => _glyphs.Count + _sprites.Count;

    /// <summary>Drops entries if the store was cleared.</summary>
    public void Sync()
    {
        if (_store.Generation != _generation)
        {
            _glyphs.Clear();
            _sprites.Clear();
            _generation = _store.Generation;
        }
    }

    /// <summary>A font glyph as an outline (or paint program when <paramref name="paint"/>).</summary>
    public WorldGlyph Get(FontFace face, uint glyph, int style, bool paint)
    {
        ulong key = ((ulong)(uint)face.Id << 40) | ((ulong)((style & 3) | (paint ? 4 : 0)) << 32) | glyph;
        if (_glyphs.TryGetValue(key, out var hit))
        {
            return hit;
        }

        FsGpuBlob blob;
        int rc = FontStack.fs_gpu_encode_glyph(Gpu(), face.Handle, glyph, paint ? 1 : 0, paint ? 0 : style, &blob);
        var entry = rc == 1 ? Store(in blob, face.UnitsPerEm, paint) : default;
        _glyphs[key] = entry;
        return entry;
    }

    /// <summary>
    /// A sprite glyph for a cell of <paramref name="cellWidth"/> x <paramref name="cellHeight"/> pixels
    /// spanning <paramref name="spanCells"/> cells (one <paramref name="layer"/> of a multi-layer
    /// sprite; see <see cref="SpriteFont.LayerCount"/>). Its units are sprite pixels x 16; the quad covering
    /// the cell span maps (0, 0)..(width, height) in those units with y up.
    /// </summary>
    public WorldGlyph GetSprite(int codepoint, int layer, int spanCells, int cellWidth, int cellHeight, int baseline, int lineThickness, float pixelSize)
    {
        int upem = (int)MathF.Round(pixelSize * SpriteUnits);
        var key = new SpriteKey(codepoint, layer, spanCells, cellWidth, cellHeight, baseline, lineThickness, upem);
        if (_sprites.TryGetValue(key, out var hit))
        {
            return hit;
        }

        float w = cellWidth * Math.Max(1, spanCells);
        float h = cellHeight;
        var metrics = SpriteMetrics.ForCell(w, h, baseline, lineThickness, pixelSnap: false);
        nint gpu = Gpu();
        FontStack.fs_gpu_path_begin(gpu, upem);
        // Grow the shape by half a pixel on every side so that neighbouring cells overlap instead of
        // leaving an anti-aliased seam where two filled sprites meet (blocks, box lines).
        var sink = new GpuPathSink(gpu, SpriteUnits, h, (w + 1f) / w, (h + 1f) / h, w / 2f, h / 2f);
        if (SpriteFont.LayerCount(codepoint) > 1)
        {
            SpriteFont.DrawLayer(codepoint, layer, in metrics, ref sink);
        }
        else
        {
            SpriteFont.Draw(codepoint, in metrics, ref sink);
        }

        FsGpuBlob blob;
        int rc = FontStack.fs_gpu_path_encode(gpu, &blob);
        var entry = rc == 1 ? Store(in blob, pixelSize * SpriteUnits, paint: false) : default;
        _sprites[key] = entry;
        return entry;
    }

    public void Dispose()
    {
        if (_gpu != 0)
        {
            FontStack.fs_gpu_destroy(_gpu);
            _gpu = 0;
        }
    }

    private nint Gpu()
    {
        if (_gpu == 0)
        {
            _gpu = FontStack.fs_gpu_create();
            if (_gpu == 0)
            {
                throw new InvalidOperationException("fontstack: could not create an hb-gpu encoder");
            }
        }

        return _gpu;
    }

    private WorldGlyph Store(in FsGpuBlob blob, float unitsPerEm, bool paint)
    {
        if (blob.Empty != 0 || blob.Length <= 0 || blob.Data == null)
        {
            return default;
        }

        var data = new ReadOnlySpan<byte>(blob.Data, blob.Length);
        if (!_store.TryAppend(data, out uint offset))
        {
            _store.Clear();
            _glyphs.Clear();
            _sprites.Clear();
            _generation = _store.Generation;
            if (!_store.TryAppend(data, out offset))
            {
                return default;
            }
        }

        return new WorldGlyph(offset, blob.XBearing, blob.YBearing, blob.Width, blob.Height, unitsPerEm, paint);
    }

    private readonly record struct SpriteKey(int Codepoint, int Layer, int Span, int CellWidth, int CellHeight, int Baseline, int Thickness, int Upem);

    /// <summary>Feeds sprite paths (y down, pixels) to hb-gpu (y up, units), scaled about the cell centre.</summary>
    private readonly struct GpuPathSink : IPathSink
    {
        private readonly nint _gpu;
        private readonly float _units;
        private readonly float _height;
        private readonly float _sx;
        private readonly float _sy;
        private readonly float _cx;
        private readonly float _cy;

        public GpuPathSink(nint gpu, float units, float height, float sx, float sy, float cx, float cy)
        {
            _gpu = gpu;
            _units = units;
            _height = height;
            _sx = sx;
            _sy = sy;
            _cx = cx;
            _cy = cy;
        }

        public void MoveTo(float x, float y) => FontStack.fs_gpu_move_to(_gpu, X(x), Y(y));

        public void LineTo(float x, float y) => FontStack.fs_gpu_line_to(_gpu, X(x), Y(y));

        public void QuadTo(float cx, float cy, float x, float y) => FontStack.fs_gpu_quad_to(_gpu, X(cx), Y(cy), X(x), Y(y));

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) =>
            FontStack.fs_gpu_cubic_to(_gpu, X(c1x), Y(c1y), X(c2x), Y(c2y), X(x), Y(y));

        public void Close() => FontStack.fs_gpu_close_path(_gpu);

        private float X(float x) => (_cx + (x - _cx) * _sx) * _units;

        private float Y(float y) => (_height - (_cy + (y - _cy) * _sy)) * _units;
    }
}
