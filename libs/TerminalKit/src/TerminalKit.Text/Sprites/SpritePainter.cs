// Parts of the geometry helpers follow Ghostty (MIT), src/font/sprite/canvas.zig and
// src/font/sprite/draw/common.zig. Ghostty rasterizes on a padded CPU canvas; here every primitive
// is turned into closed, filled contours instead (strokes become outlines, clips are done on the
// outline), so the same glyph can be rasterized at a pixel size or encoded as a scalable outline.

using System.Runtime.CompilerServices;

namespace TerminalKit.Text.Sprites;

/// <summary>A 2D point/vector for the sprite geometry.</summary>
internal readonly struct V2
{
    public readonly float X;
    public readonly float Y;

    public V2(float x, float y)
    {
        X = x;
        Y = y;
    }

    public static V2 operator +(V2 a, V2 b) => new(a.X + b.X, a.Y + b.Y);
    public static V2 operator -(V2 a, V2 b) => new(a.X - b.X, a.Y - b.Y);
    public static V2 operator *(V2 a, float s) => new(a.X * s, a.Y * s);

    public float Length => MathF.Sqrt(X * X + Y * Y);

    public static float Cross(V2 a, V2 b) => a.X * b.Y - a.Y * b.X;

    public static float Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;

    public static V2 Lerp(V2 a, V2 b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    /// <summary>Unit normal (rotated +90° in y-down coordinates) of a direction; zero for a zero vector.</summary>
    public static V2 Normal(V2 d)
    {
        float len = d.Length;
        return len < 1e-12f ? default : new V2(-d.Y / len, d.X / len);
    }
}

/// <summary>
/// Builds the contours of one sprite glyph and sends them to a sink. A ref struct over three
/// caller-provided scratch buffers (stack memory), so drawing allocates nothing.
/// </summary>
/// <remarks>
/// Contours are collected one at a time (<see cref="Begin"/>, <see cref="L"/>, <see cref="C"/>,
/// <see cref="ArcTo"/>, then <see cref="End"/>), may be clipped by half-planes on the way (curves are
/// split at the clip line, so clipping keeps them curves), and are emitted with a canonical
/// orientation: positive (clockwise on screen) for filled contours, negative for holes. That makes
/// every union of contours safe under the non-zero rule no matter in which order a drawing routine
/// listed its points.
/// </remarks>
internal ref struct SpritePainter<TSink> where TSink : struct, IPathSink
{
    /// <summary>Floats per stored segment: kind, end x, end y, c1x, c1y, c2x, c2y.</summary>
    private const int E = 7;

    /// <summary>Segments each scratch buffer holds.</summary>
    public const int MaxSegments = 96;

    /// <summary>Floats each of the three scratch buffers needs.</summary>
    public const int BufferFloats = E * MaxSegments;

    private const float KindMove = 0f;
    private const float KindLine = 1f;
    private const float KindCubic = 3f;

    private ref TSink _sink;
    private Span<float> _cur;
    private Span<float> _alt;
    private readonly Span<float> _path;
    private int _n;
    private int _pathN;
    private readonly int _layerFilter;

    /// <summary>Cell width.</summary>
    public readonly float W;

    /// <summary>Cell height.</summary>
    public readonly float H;

    /// <summary>Light line thickness (Ghostty's <c>box_thickness</c>).</summary>
    public readonly float Light;

    /// <summary>Heavy line thickness.</summary>
    public readonly float Heavy;

    /// <summary>Whether positions are snapped to whole pixels with Ghostty's integer math.</summary>
    public readonly bool Snap;

    /// <summary>Layer the following contours belong to (see <see cref="SpriteFont.LayerCount"/>).</summary>
    public int Layer;

    /// <summary>Mirror horizontally (Ghostty's <c>canvas.flipHorizontal</c>).</summary>
    public bool FlipX;

    /// <summary>Contours emitted so far.</summary>
    public int Contours;

    public SpritePainter(ref TSink sink, in SpriteMetrics m, int layerFilter, Span<float> scratch)
    {
        _sink = ref sink;
        _cur = scratch.Slice(0, BufferFloats);
        _alt = scratch.Slice(BufferFloats, BufferFloats);
        _path = scratch.Slice(2 * BufferFloats, BufferFloats);
        _n = 0;
        _pathN = 0;
        _layerFilter = layerFilter;
        W = m.CellWidth;
        H = m.CellHeight;
        Light = m.LightThickness;
        Heavy = m.HeavyThickness;
        Snap = m.PixelSnap;
        Layer = 0;
        FlipX = false;
        Contours = 0;
    }

    // ---------------------------------------------------------------- snapping helpers

    /// <summary>Ghostty's <c>(a -| b) / 2</c> on unsigned ints; continuous when not snapping.</summary>
    public readonly float HalfSat(float a, float b)
    {
        float v = a - b;
        if (v <= 0f) return 0f;
        return Snap ? MathF.Floor(v * 0.5f) : v * 0.5f;
    }

    /// <summary>Ghostty's saturating subtraction <c>a -| b</c>.</summary>
    public static float Sat(float a, float b) => MathF.Max(0f, a - b);

    /// <summary>Ghostty's <c>@round</c> (half away from zero) when snapping.</summary>
    public readonly float Rnd(float v) => Snap ? MathF.Round(v, MidpointRounding.AwayFromZero) : v;

    /// <summary>Integer division of non-negative values when snapping.</summary>
    public readonly float Div(float a, float n) => Snap ? MathF.Floor(a / n) : a / n;

    /// <summary>Ghostty's <c>Fraction.min</c>: the min (left/top) edge at a fraction of a size.</summary>
    public readonly float FracMin(double f, float size) =>
        Snap ? (float)(size - Math.Round((1.0 - f) * size, MidpointRounding.AwayFromZero)) : (float)(f * size);

    /// <summary>Ghostty's <c>Fraction.max</c>: the max (right/bottom) edge at a fraction of a size.</summary>
    public readonly float FracMax(double f, float size) =>
        Snap ? (float)Math.Round(f * size, MidpointRounding.AwayFromZero) : (float)(f * size);

    // ---------------------------------------------------------------- primitives

    /// <summary>Filled rectangle between two corners (Ghostty's <c>canvas.box</c>).</summary>
    public void Box(float x0, float y0, float x1, float y1)
    {
        if (x1 < x0) (x0, x1) = (x1, x0);
        if (y1 < y0) (y0, y1) = (y1, y0);
        if (x1 - x0 <= 0f || y1 - y0 <= 0f) return;
        Begin(x0, y0);
        L(x1, y0);
        L(x1, y1);
        L(x0, y1);
        End();
    }

    /// <summary>Filled triangle.</summary>
    public void Triangle(float x0, float y0, float x1, float y1, float x2, float y2)
    {
        Begin(x0, y0);
        L(x1, y1);
        L(x2, y2);
        End();
    }

    /// <summary>
    /// A straight stroke with butt caps (Ghostty's <c>canvas.line</c>), optionally clipped to the cell.
    /// </summary>
    public void StrokeLine(float x0, float y0, float x1, float y1, float thickness, bool clipToCell = false)
    {
        V2 a = new(x0, y0), b = new(x1, y1);
        V2 n = V2.Normal(b - a) * (thickness * 0.5f);
        if (n.X == 0f && n.Y == 0f) return;
        V2 p0 = a + n, p1 = b + n, p2 = b - n, p3 = a - n;
        Begin(p0.X, p0.Y);
        L(p1.X, p1.Y);
        L(p2.X, p2.Y);
        L(p3.X, p3.Y);
        if (clipToCell) EndClipped();
        else End();
    }

    /// <summary>Filled ellipse (or circle), optionally as a hole.</summary>
    public void Disc(float cx, float cy, float rx, float ry, bool hole = false)
    {
        if (rx <= 0f || ry <= 0f) return;
        Begin(cx + rx, cy);
        ArcTo(cx, cy, rx, ry, 0f, 2f * MathF.PI);
        End(hole);
    }

    // ---------------------------------------------------------------- contour building

    /// <summary>Starts a contour.</summary>
    public void Begin(float x, float y)
    {
        _n = 0;
        Add(KindMove, x, y, 0f, 0f, 0f, 0f);
    }

    /// <summary>Line to.</summary>
    public void L(float x, float y) => Add(KindLine, x, y, 0f, 0f, 0f, 0f);

    /// <summary>Cubic to.</summary>
    public void C(float c1x, float c1y, float c2x, float c2y, float x, float y) =>
        Add(KindCubic, x, y, c1x, c1y, c2x, c2y);

    /// <summary>
    /// Appends an elliptical arc around (cx, cy) from angle <paramref name="a0"/> to <paramref name="a1"/>
    /// (radians, y down, so increasing angles turn clockwise on screen). The current point must be the
    /// arc's start point. Uses one cubic per quarter turn or less.
    /// </summary>
    public void ArcTo(float cx, float cy, float rx, float ry, float a0, float a1)
    {
        float sweep = a1 - a0;
        int n = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(sweep) / (MathF.PI * 0.5f) - 1e-4f));
        float step = sweep / n;
        float k = 4f / 3f * MathF.Tan(step / 4f);
        float a = a0;
        for (int i = 0; i < n; i++)
        {
            float b = i == n - 1 ? a1 : a + step;
            float ca = MathF.Cos(a), sa = MathF.Sin(a), cb = MathF.Cos(b), sb = MathF.Sin(b);
            float p0x = cx + rx * ca, p0y = cy + ry * sa;
            float p3x = cx + rx * cb, p3y = cy + ry * sb;
            C(p0x - k * rx * sa, p0y + k * ry * ca,
              p3x + k * rx * sb, p3y - k * ry * cb,
              p3x, p3y);
            a = b;
        }
    }

    /// <summary>Emits the current contour (filled, or a hole when <paramref name="hole"/>).</summary>
    public void End(bool hole = false)
    {
        Emit(hole);
        _n = 0;
    }

    /// <summary>Clips the current contour to the cell, then emits it.</summary>
    public void EndClipped(bool hole = false)
    {
        ClipToCell();
        Emit(hole);
        _n = 0;
    }

    /// <summary>Clips the current contour to the cell rectangle.</summary>
    public void ClipToCell()
    {
        ClipHalfPlane(1f, 0f, 0f);
        ClipHalfPlane(-1f, 0f, W);
        ClipHalfPlane(0f, 1f, 0f);
        ClipHalfPlane(0f, -1f, H);
    }

    /// <summary>
    /// Clips the current contour to the half-plane <c>a·x + b·y + c ≥ 0</c> (Sutherland–Hodgman, with
    /// curves split at the crossings so they stay curves). Coordinates are the stored (already
    /// mirrored) ones.
    /// </summary>
    public void ClipHalfPlane(float a, float b, float c)
    {
        if (_n < 2) return;

        bool allIn = true, allOut = true;
        for (int i = 0; i < _n; i++)
        {
            int o = i * E;
            Classify(a * _cur[o + 1] + b * _cur[o + 2] + c, ref allIn, ref allOut);
            if (_cur[o] == KindCubic)
            {
                Classify(a * _cur[o + 3] + b * _cur[o + 4] + c, ref allIn, ref allOut);
                Classify(a * _cur[o + 5] + b * _cur[o + 6] + c, ref allIn, ref allOut);
            }
        }

        if (allIn) return;
        if (allOut)
        {
            _n = 0;
            return;
        }

        Span<float> roots = stackalloc float[8];
        int outN = 0;
        bool started = false;
        V2 pen = default;

        for (int i = 1; i <= _n; i++)
        {
            int prev = (i - 1) * E;
            V2 p0 = new(_cur[prev + 1], _cur[prev + 2]);
            bool cubic;
            V2 c1, c2, p3;
            if (i == _n)
            {
                // The implicit closing segment.
                p3 = new V2(_cur[1], _cur[2]);
                if (Near(p0, p3)) break;
                cubic = false;
                c1 = c2 = default;
            }
            else
            {
                int o = i * E;
                p3 = new V2(_cur[o + 1], _cur[o + 2]);
                cubic = _cur[o] == KindCubic;
                c1 = cubic ? new V2(_cur[o + 3], _cur[o + 4]) : default;
                c2 = cubic ? new V2(_cur[o + 5], _cur[o + 6]) : default;
            }

            int rootCount = cubic
                ? CubicRoots(p0, c1, c2, p3, a, b, c, roots)
                : LineRoots(p0, p3, a, b, c, roots);

            float ta = 0f;
            for (int r = 0; r <= rootCount; r++)
            {
                float tb = r < rootCount ? roots[r] : 1f;
                if (tb - ta <= 1e-7f) continue;
                float tm = 0.5f * (ta + tb);
                V2 mid = cubic ? CubicAt(p0, c1, c2, p3, tm) : V2.Lerp(p0, p3, tm);
                if (a * mid.X + b * mid.Y + c >= 0f)
                {
                    V2 s, e, sc1 = default, sc2 = default;
                    if (cubic)
                    {
                        SubCubic(p0, c1, c2, p3, ta, tb, out s, out sc1, out sc2, out e);
                    }
                    else
                    {
                        s = V2.Lerp(p0, p3, ta);
                        e = V2.Lerp(p0, p3, tb);
                    }

                    if (!started)
                    {
                        Put(_alt, ref outN, KindMove, s, default, default);
                        started = true;
                    }
                    else if (!Near(pen, s))
                    {
                        Put(_alt, ref outN, KindLine, s, default, default);
                    }

                    Put(_alt, ref outN, cubic ? KindCubic : KindLine, e, sc1, sc2);
                    pen = e;
                }

                ta = tb;
            }
        }

        Span<float> t = _cur;
        _cur = _alt;
        _alt = t;
        _n = outN;
    }

    // ---------------------------------------------------------------- strokes

    /// <summary>Starts an open path to be stroked with <see cref="Stroke"/>.</summary>
    public void PathBegin(float x, float y)
    {
        _pathN = 0;
        PutPath(KindMove, new V2(x, y), default, default);
    }

    /// <summary>Line to, on the stroke path.</summary>
    public void PathL(float x, float y) => PutPath(KindLine, new V2(x, y), default, default);

    /// <summary>Cubic to, on the stroke path.</summary>
    public void PathC(float c1x, float c1y, float c2x, float c2y, float x, float y) =>
        PutPath(KindCubic, new V2(x, y), new V2(c1x, c1y), new V2(c2x, c2y));

    /// <summary>
    /// Strokes the open path with butt caps and emits the outline as one contour. The path's segments
    /// must join with continuous tangents (no joins are drawn); curves are offset with the
    /// Tiller–Hanson construction on quarter pieces.
    /// </summary>
    public void Stroke(float thickness, bool clipToCell = false)
    {
        float h = thickness * 0.5f;
        bool first = true;
        _n = 0;
        V2 pen = default;

        for (int i = 1; i < _pathN; i++)
        {
            GetPathSegment(i, out float kind, out V2 p0, out V2 c1, out V2 c2, out V2 p3);
            AppendOffset(kind, p0, c1, c2, p3, h, ref first, ref pen);
        }

        for (int i = _pathN - 1; i >= 1; i--)
        {
            GetPathSegment(i, out float kind, out V2 p0, out V2 c1, out V2 c2, out V2 p3);
            AppendOffset(kind, p3, c2, c1, p0, h, ref first, ref pen);
        }

        if (clipToCell) EndClipped();
        else End();
    }

    private readonly void GetPathSegment(int i, out float kind, out V2 p0, out V2 c1, out V2 c2, out V2 p3)
    {
        int prev = (i - 1) * E, o = i * E;
        kind = _path[o];
        p0 = new V2(_path[prev + 1], _path[prev + 2]);
        p3 = new V2(_path[o + 1], _path[o + 2]);
        c1 = new V2(_path[o + 3], _path[o + 4]);
        c2 = new V2(_path[o + 5], _path[o + 6]);
    }

    private void AppendOffset(float kind, V2 p0, V2 c1, V2 c2, V2 p3, float d, ref bool first, ref V2 pen)
    {
        if (kind == KindLine)
        {
            V2 n = V2.Normal(p3 - p0) * d;
            if (n.X == 0f && n.Y == 0f) return;
            V2 s = p0 + n, e = p3 + n;
            ConnectTo(s, ref first, ref pen);
            L(e.X, e.Y);
            pen = e;
            return;
        }

        // Quarter the cubic and offset each piece.
        V2 q0 = p0, q1 = c1, q2 = c2, q3 = p3;
        for (int piece = 0; piece < 4; piece++)
        {
            V2 a0, a1, a2, a3;
            if (piece < 3)
            {
                float t = 1f / (4 - piece);
                SplitCubic(q0, q1, q2, q3, t, out a0, out a1, out a2, out a3, out q0, out q1, out q2, out q3);
            }
            else
            {
                a0 = q0;
                a1 = q1;
                a2 = q2;
                a3 = q3;
            }

            OffsetCubic(a0, a1, a2, a3, d, out V2 r0, out V2 r1, out V2 r2, out V2 r3);
            ConnectTo(r0, ref first, ref pen);
            C(r1.X, r1.Y, r2.X, r2.Y, r3.X, r3.Y);
            pen = r3;
        }
    }

    private void ConnectTo(V2 s, ref bool first, ref V2 pen)
    {
        if (first)
        {
            Begin(s.X, s.Y);
            first = false;
        }
        else if (!Near(pen, s))
        {
            L(s.X, s.Y);
        }

        pen = s;
    }

    /// <summary>Tiller–Hanson offset of a cubic by <paramref name="d"/> along its normal.</summary>
    private static void OffsetCubic(V2 q0, V2 q1, V2 q2, V2 q3, float d, out V2 r0, out V2 r1, out V2 r2, out V2 r3)
    {
        const float eps = 1e-6f;
        bool startDegenerate = (q1 - q0).Length < eps;
        bool endDegenerate = (q3 - q2).Length < eps;
        V2 e0 = !startDegenerate ? q1 - q0 : (q2 - q0).Length >= eps ? q2 - q0 : q3 - q0;
        V2 e2 = !endDegenerate ? q3 - q2 : (q3 - q1).Length >= eps ? q3 - q1 : q3 - q0;
        V2 e1 = q2 - q1;
        V2 n0 = V2.Normal(e0) * d, n2 = V2.Normal(e2) * d;
        r0 = q0 + n0;
        r3 = q3 + n2;
        V2 fallback1 = q1 + n0, fallback2 = q2 + n2;
        if (e1.Length < eps)
        {
            r1 = startDegenerate ? r0 : fallback1;
            r2 = endDegenerate ? r3 : fallback2;
            return;
        }

        V2 n1 = V2.Normal(e1) * d;
        float limit = 2f * ((q1 - q0).Length + e1.Length + (q3 - q2).Length) + MathF.Abs(d);
        r1 = startDegenerate ? r0 : Intersect(r0, e0, q1 + n1, e1, fallback1, q1, limit);
        r2 = endDegenerate ? r3 : Intersect(q2 + n1, e1, r3, e2, fallback2, q2, limit);
    }

    private static V2 Intersect(V2 p, V2 u, V2 q, V2 v, V2 fallback, V2 near, float limit)
    {
        float cross = V2.Cross(u, v);
        if (MathF.Abs(cross) < 1e-6f * u.Length * v.Length) return fallback;
        float s = V2.Cross(q - p, v) / cross;
        V2 r = p + u * s;
        return (r - near).Length > limit ? fallback : r;
    }

    // ---------------------------------------------------------------- emission

    private void Emit(bool hole)
    {
        if (_n < 2) return;
        if (_layerFilter >= 0 && Layer != _layerFilter) return;

        float area = SignedArea();
        if (MathF.Abs(area) < 1e-9f) return;
        bool reverse = hole ? area > 0f : area < 0f;

        if (!reverse)
        {
            _sink.MoveTo(_cur[1], _cur[2]);
            for (int i = 1; i < _n; i++)
            {
                int o = i * E;
                if (_cur[o] == KindCubic) _sink.CubicTo(_cur[o + 3], _cur[o + 4], _cur[o + 5], _cur[o + 6], _cur[o + 1], _cur[o + 2]);
                else _sink.LineTo(_cur[o + 1], _cur[o + 2]);
            }
        }
        else
        {
            int last = (_n - 1) * E;
            _sink.MoveTo(_cur[last + 1], _cur[last + 2]);
            for (int i = _n - 1; i >= 1; i--)
            {
                int o = i * E, prev = (i - 1) * E;
                if (_cur[o] == KindCubic) _sink.CubicTo(_cur[o + 5], _cur[o + 6], _cur[o + 3], _cur[o + 4], _cur[prev + 1], _cur[prev + 2]);
                else _sink.LineTo(_cur[prev + 1], _cur[prev + 2]);
            }
        }

        _sink.Close();
        Contours++;
    }

    /// <summary>Shoelace area of the contour (curves sampled), positive when clockwise on screen.</summary>
    private readonly float SignedArea()
    {
        float sum = 0f;
        float px = _cur[1], py = _cur[2];
        for (int i = 1; i < _n; i++)
        {
            int o = i * E;
            float x = _cur[o + 1], y = _cur[o + 2];
            if (_cur[o] == KindCubic)
            {
                V2 p0 = new(px, py), c1 = new(_cur[o + 3], _cur[o + 4]), c2 = new(_cur[o + 5], _cur[o + 6]), p3 = new(x, y);
                float lx = px, ly = py;
                for (int k = 1; k <= 8; k++)
                {
                    V2 q = CubicAt(p0, c1, c2, p3, k / 8f);
                    sum += lx * q.Y - q.X * ly;
                    lx = q.X;
                    ly = q.Y;
                }
            }
            else
            {
                sum += px * y - x * py;
            }

            px = x;
            py = y;
        }

        sum += px * _cur[2] - _cur[1] * py;
        return sum * 0.5f;
    }

    // ---------------------------------------------------------------- storage

    private void Add(float kind, float x, float y, float c1x, float c1y, float c2x, float c2y)
    {
        if (_n >= MaxSegments) return;
        if (FlipX)
        {
            x = W - x;
            c1x = W - c1x;
            c2x = W - c2x;
        }

        int o = _n * E;
        _cur[o] = kind;
        _cur[o + 1] = x;
        _cur[o + 2] = y;
        _cur[o + 3] = c1x;
        _cur[o + 4] = c1y;
        _cur[o + 5] = c2x;
        _cur[o + 6] = c2y;
        _n++;
    }

    private static void Put(Span<float> buf, ref int n, float kind, V2 p, V2 c1, V2 c2)
    {
        if (n >= MaxSegments) return;
        int o = n * E;
        buf[o] = kind;
        buf[o + 1] = p.X;
        buf[o + 2] = p.Y;
        buf[o + 3] = c1.X;
        buf[o + 4] = c1.Y;
        buf[o + 5] = c2.X;
        buf[o + 6] = c2.Y;
        n++;
    }

    private void PutPath(float kind, V2 p, V2 c1, V2 c2) => Put(_path, ref _pathN, kind, p, c1, c2);

    // ---------------------------------------------------------------- curve math

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Classify(float f, ref bool allIn, ref bool allOut)
    {
        if (f < 0f) allIn = false;
        else allOut = false;
    }

    private static bool Near(V2 a, V2 b) => MathF.Abs(a.X - b.X) < 1e-5f && MathF.Abs(a.Y - b.Y) < 1e-5f;

    public static V2 CubicAt(V2 p0, V2 c1, V2 c2, V2 p3, float t)
    {
        float u = 1f - t;
        float b0 = u * u * u, b1 = 3f * u * u * t, b2 = 3f * u * t * t, b3 = t * t * t;
        return new V2(
            b0 * p0.X + b1 * c1.X + b2 * c2.X + b3 * p3.X,
            b0 * p0.Y + b1 * c1.Y + b2 * c2.Y + b3 * p3.Y);
    }

    private static void SplitCubic(
        V2 p0, V2 p1, V2 p2, V2 p3, float t,
        out V2 l0, out V2 l1, out V2 l2, out V2 l3,
        out V2 r0, out V2 r1, out V2 r2, out V2 r3)
    {
        V2 a = V2.Lerp(p0, p1, t), b = V2.Lerp(p1, p2, t), c = V2.Lerp(p2, p3, t);
        V2 d = V2.Lerp(a, b, t), e = V2.Lerp(b, c, t);
        V2 f = V2.Lerp(d, e, t);
        l0 = p0;
        l1 = a;
        l2 = d;
        l3 = f;
        r0 = f;
        r1 = e;
        r2 = c;
        r3 = p3;
    }

    private static void SubCubic(V2 p0, V2 p1, V2 p2, V2 p3, float ta, float tb, out V2 s, out V2 c1, out V2 c2, out V2 e)
    {
        // Keep [0, tb], then take [ta/tb, 1] of that.
        SplitCubic(p0, p1, p2, p3, tb, out V2 a0, out V2 a1, out V2 a2, out V2 a3, out _, out _, out _, out _);
        float t = tb <= 0f ? 0f : ta / tb;
        SplitCubic(a0, a1, a2, a3, t, out _, out _, out _, out _, out s, out c1, out c2, out e);
    }

    private static int LineRoots(V2 p0, V2 p1, float a, float b, float c, Span<float> roots)
    {
        float f0 = a * p0.X + b * p0.Y + c, f1 = a * p1.X + b * p1.Y + c;
        if ((f0 >= 0f) == (f1 >= 0f)) return 0;
        float t = f0 / (f0 - f1);
        if (t <= 0f || t >= 1f) return 0;
        roots[0] = t;
        return 1;
    }

    private static int CubicRoots(V2 p0, V2 c1, V2 c2, V2 p3, float a, float b, float c, Span<float> roots)
    {
        const int Samples = 24;
        int count = 0;
        float prevT = 0f;
        bool prevIn = a * p0.X + b * p0.Y + c >= 0f;
        for (int i = 1; i <= Samples && count < roots.Length; i++)
        {
            float t = (float)i / Samples;
            V2 q = CubicAt(p0, c1, c2, p3, t);
            bool inside = a * q.X + b * q.Y + c >= 0f;
            if (inside != prevIn)
            {
                float lo = prevT, hi = t;
                for (int it = 0; it < 40; it++)
                {
                    float mid = 0.5f * (lo + hi);
                    V2 m = CubicAt(p0, c1, c2, p3, mid);
                    if ((a * m.X + b * m.Y + c >= 0f) == prevIn) lo = mid;
                    else hi = mid;
                }

                roots[count++] = 0.5f * (lo + hi);
            }

            prevIn = inside;
            prevT = t;
        }

        return count;
    }
}
