namespace TerminalKit.Text.Sprites;

/// <summary>How <see cref="CoverageRasterizer.Render"/> combines its coverage with the destination.</summary>
public enum CoverageBlend
{
    /// <summary>Write the coverage, replacing what was there (also writes zeros).</summary>
    Replace,

    /// <summary>Keep the larger of the existing value and the coverage.</summary>
    Max,
}

/// <summary>
/// An exact-area anti-aliasing rasterizer for filled outlines into an A8 coverage buffer (the
/// signed-area accumulation scheme of font-rs / stb_truetype v2).
/// </summary>
/// <remarks>
/// <para>Every edge adds, per scanline, the signed area it puts to its right into an accumulation row;
/// a running sum across the row is then the winding-weighted coverage of each pixel, so a pixel-aligned
/// rectangle produces exactly 255 inside and 0 outside. Coverage is <c>min(1, |sum|)</c>: overlapping
/// contours of the same direction add up and clamp (non-zero winding, they never cancel), and a hole of
/// the opposite direction subtracts. Béziers are flattened adaptively to <see cref="Tolerance"/>.</para>
/// <para>Use: <see cref="Reset"/>, feed the outline (directly, through <see cref="AsSink"/> for the
/// generic, devirtualized <see cref="SpriteFont.Draw{TSink}"/>, or as an <see cref="IPathSink"/>), then
/// <see cref="Render"/>. The accumulation buffer grows to the largest size seen and is reused, so a warm
/// rasterizer does not allocate. Not thread-safe.</para>
/// </remarks>
public sealed class CoverageRasterizer : IPathSink
{
    private float[] _acc = [];
    private int _width;
    private int _height;
    private int _rowStride;
    private float _originX;
    private float _originY;

    private float _startX, _startY, _penX, _penY;
    private bool _open;

    private float _minX, _minY, _maxX, _maxY;
    private bool _any;

    /// <summary>Maximum distance, in pixels, between a curve and its flattened polyline.</summary>
    public float Tolerance { get; set; } = 0.02f;

    /// <summary>Width of the target area in pixels.</summary>
    public int Width => _width;

    /// <summary>Height of the target area in pixels.</summary>
    public int Height => _height;

    /// <summary>
    /// Starts a new image of <paramref name="width"/>×<paramref name="height"/> pixels; path coordinate
    /// (x, y) lands on pixel coordinate (x + <paramref name="originX"/>, y + <paramref name="originY"/>).
    /// </summary>
    public void Reset(int width, int height, float originX = 0f, float originY = 0f)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        _width = width;
        _height = height;
        _rowStride = width + 2;
        _originX = originX;
        _originY = originY;
        int need = _rowStride * height;
        if (_acc.Length < need) _acc = new float[Math.Max(need, _acc.Length * 2)];
        else Array.Clear(_acc, 0, need);
        _open = false;
        _any = false;
    }

    /// <summary>A struct sink forwarding to this rasterizer, for <see cref="SpriteFont.Draw{TSink}"/>.</summary>
    public Sink AsSink() => new(this);

    /// <summary>
    /// The bounding box, in path coordinates, of every point fed since <see cref="Reset"/> (control points
    /// included, so it may be slightly larger than the ink). False when nothing was drawn.
    /// </summary>
    public bool TryGetPathBounds(out float minX, out float minY, out float maxX, out float maxY)
    {
        minX = _minX;
        minY = _minY;
        maxX = _maxX;
        maxY = _maxY;
        return _any;
    }

    /// <inheritdoc />
    public void MoveTo(float x, float y)
    {
        Close();
        Track(x, y);
        _startX = _penX = x + _originX;
        _startY = _penY = y + _originY;
        _open = true;
    }

    /// <inheritdoc />
    public void LineTo(float x, float y)
    {
        Track(x, y);
        float px = x + _originX, py = y + _originY;
        AddLine(_penX, _penY, px, py);
        _penX = px;
        _penY = py;
    }

    /// <inheritdoc />
    public void QuadTo(float cx, float cy, float x, float y)
    {
        Track(cx, cy);
        Track(x, y);
        float x0 = _penX, y0 = _penY;
        float x1 = cx + _originX, y1 = cy + _originY, x2 = x + _originX, y2 = y + _originY;
        // Error of n uniform segments is |p0 - 2p1 + p2| / (4 n²).
        float ddx = x0 - 2f * x1 + x2, ddy = y0 - 2f * y1 + y2;
        float dd = MathF.Sqrt(ddx * ddx + ddy * ddy);
        int n = Segments(dd / (4f * Tolerance));
        float lx = x0, ly = y0;
        for (int i = 1; i <= n; i++)
        {
            float t = (float)i / n, u = 1f - t;
            float qx = u * u * x0 + 2f * u * t * x1 + t * t * x2;
            float qy = u * u * y0 + 2f * u * t * y1 + t * t * y2;
            AddLine(lx, ly, qx, qy);
            lx = qx;
            ly = qy;
        }

        _penX = x2;
        _penY = y2;
    }

    /// <inheritdoc />
    public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        Track(c1x, c1y);
        Track(c2x, c2y);
        Track(x, y);
        float x0 = _penX, y0 = _penY;
        float x1 = c1x + _originX, y1 = c1y + _originY;
        float x2 = c2x + _originX, y2 = c2y + _originY;
        float x3 = x + _originX, y3 = y + _originY;
        // Error of n uniform segments is at most (3/4) max|second difference| / n².
        float ax = x0 - 2f * x1 + x2, ay = y0 - 2f * y1 + y2;
        float bx = x1 - 2f * x2 + x3, by = y1 - 2f * y2 + y3;
        float dd = MathF.Max(MathF.Sqrt(ax * ax + ay * ay), MathF.Sqrt(bx * bx + by * by));
        int n = Segments(0.75f * dd / Tolerance);
        float lx = x0, ly = y0;
        for (int i = 1; i <= n; i++)
        {
            float t = (float)i / n, u = 1f - t;
            float b0 = u * u * u, b1 = 3f * u * u * t, b2 = 3f * u * t * t, b3 = t * t * t;
            float qx = b0 * x0 + b1 * x1 + b2 * x2 + b3 * x3;
            float qy = b0 * y0 + b1 * y1 + b2 * y2 + b3 * y3;
            AddLine(lx, ly, qx, qy);
            lx = qx;
            ly = qy;
        }

        _penX = x3;
        _penY = y3;
    }

    /// <inheritdoc />
    public void Close()
    {
        if (!_open) return;
        AddLine(_penX, _penY, _startX, _startY);
        _penX = _startX;
        _penY = _startY;
        _open = false;
    }

    /// <summary>
    /// Resolves the accumulated outline into 8-bit coverage, scaled by <paramref name="alpha"/>, into
    /// the <see cref="Width"/>×<see cref="Height"/> area of <paramref name="destination"/> (row pitch
    /// <paramref name="stride"/> bytes), and clears the accumulation for the next outline.
    /// </summary>
    public void Render(Span<byte> destination, int stride, float alpha = 1f, CoverageBlend blend = CoverageBlend.Replace)
    {
        Close();
        if (_height > 0 && (stride < _width || destination.Length < (_height - 1) * stride + _width))
        {
            throw new ArgumentException("The destination is too small for the rasterizer's area.", nameof(destination));
        }

        float scale = 255f * Math.Clamp(alpha, 0f, 1f);
        float[] acc = _acc;
        for (int y = 0; y < _height; y++)
        {
            int a = y * _rowStride;
            Span<byte> row = destination.Slice(y * stride, _width);
            float sum = 0f;
            for (int x = 0; x < _width; x++)
            {
                sum += acc[a + x];
                acc[a + x] = 0f;
                float c = MathF.Abs(sum);
                if (c > 1f) c = 1f;
                byte v = (byte)(c * scale + 0.5f);
                if (blend == CoverageBlend.Replace || v > row[x]) row[x] = v;
            }

            acc[a + _width] = 0f;
            acc[a + _width + 1] = 0f;
        }
    }

    private static int Segments(float squared)
    {
        if (!(squared > 1f)) return 1;
        float n = MathF.Ceiling(MathF.Sqrt(squared));
        return n > 256f ? 256 : (int)n;
    }

    private void Track(float x, float y)
    {
        if (!_any)
        {
            _minX = _maxX = x;
            _minY = _maxY = y;
            _any = true;
            return;
        }

        if (x < _minX) _minX = x;
        if (x > _maxX) _maxX = x;
        if (y < _minY) _minY = y;
        if (y > _maxY) _maxY = y;
    }

    /// <summary>Adds one edge (pixel coordinates) to the accumulation buffer.</summary>
    private void AddLine(float x0, float y0, float x1, float y1)
    {
        if (y0 == y1 || _width == 0) return;
        float dir = 1f;
        if (y0 > y1)
        {
            (x0, x1) = (x1, x0);
            (y0, y1) = (y1, y0);
            dir = -1f;
        }

        float h = _height;
        if (y1 <= 0f || y0 >= h) return;
        float dxdy = (x1 - x0) / (y1 - y0);
        if (y0 < 0f)
        {
            x0 -= dxdy * y0;
            y0 = 0f;
        }

        if (y1 > h)
        {
            x1 = x0 + dxdy * (h - y0);
            y1 = h;
        }

        int yStart = (int)MathF.Floor(y0);
        int yEnd = Math.Min(_height, (int)MathF.Ceiling(y1));
        for (int y = yStart; y < yEnd; y++)
        {
            float ya = MathF.Max(y0, y), yb = MathF.Min(y1, y + 1f);
            float dy = yb - ya;
            if (dy <= 0f) continue;
            float xa = x0 + dxdy * (ya - y0), xb = x0 + dxdy * (yb - y0);
            AddRowSegment(y * _rowStride, xa, xb, dy * dir);
        }
    }

    /// <summary>
    /// Adds a segment confined to one scanline, spanning x in [xa, xb] (either order) with signed
    /// height <paramref name="d"/>: each column it crosses gets the area to the right of the segment
    /// within that column, and the column after it the rest of the segment's height.
    /// </summary>
    private void AddRowSegment(int row, float xa, float xb, float d)
    {
        if (xa > xb) (xa, xb) = (xb, xa);
        float w = _width;
        float[] acc = _acc;
        float span = xb - xa;

        if (xb <= 0f)
        {
            acc[row] += d;
            return;
        }

        if (xa >= w) return;

        if (span < 1e-6f)
        {
            Column(acc, row, xa, xa, d);
            return;
        }

        // Left of the area: the whole height lands in column 0 (it is left of every pixel).
        if (xa < 0f)
        {
            float part = d * (-xa / span);
            acc[row] += part;
            d -= part;
            span = xb;
            xa = 0f;
        }

        // Right of the area: affects no visible pixel.
        if (xb > w)
        {
            d *= (w - xa) / span;
            span = w - xa;
            xb = w;
            if (span <= 0f) return;
        }

        int i0 = (int)MathF.Floor(xa);
        int i1 = (int)MathF.Ceiling(xb);
        if (i1 - i0 <= 1)
        {
            Column(acc, row, xa, xb, d);
            return;
        }

        for (int i = i0; i < i1; i++)
        {
            float sx0 = MathF.Max(xa, i), sx1 = MathF.Min(xb, i + 1f);
            if (sx1 <= sx0) continue;
            Column(acc, row, sx0, sx1, d * (sx1 - sx0) / span);
        }
    }

    private void Column(float[] acc, int row, float sx0, float sx1, float d)
    {
        float xm = 0.5f * (sx0 + sx1);
        int i = (int)MathF.Floor(MathF.Min(sx0, sx1));
        if (i < 0) i = 0;
        if (i > _width) i = _width;
        float frac = xm - i;
        if (frac < 0f) frac = 0f;
        else if (frac > 1f) frac = 1f;
        acc[row + i] += d * (1f - frac);
        acc[row + i + 1] += d * frac;
    }

    /// <summary>A struct <see cref="IPathSink"/> forwarding to a <see cref="CoverageRasterizer"/>.</summary>
    public readonly struct Sink : IPathSink
    {
        private readonly CoverageRasterizer _r;

        public Sink(CoverageRasterizer rasterizer)
        {
            ArgumentNullException.ThrowIfNull(rasterizer);
            _r = rasterizer;
        }

        public void MoveTo(float x, float y) => _r.MoveTo(x, y);

        public void LineTo(float x, float y) => _r.LineTo(x, y);

        public void QuadTo(float cx, float cy, float x, float y) => _r.QuadTo(cx, cy, x, y);

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => _r.CubicTo(c1x, c1y, c2x, c2y, x, y);

        public void Close() => _r.Close();
    }
}
