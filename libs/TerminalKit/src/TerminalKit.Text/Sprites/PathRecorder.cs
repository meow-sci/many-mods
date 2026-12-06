namespace TerminalKit.Text.Sprites;

/// <summary>The kind of a recorded path command.</summary>
public enum PathVerb : byte
{
    /// <summary>Start a contour (1 point).</summary>
    MoveTo,

    /// <summary>Straight segment (1 point).</summary>
    LineTo,

    /// <summary>Quadratic Bézier (2 points: control, end).</summary>
    QuadTo,

    /// <summary>Cubic Bézier (3 points: control 1, control 2, end).</summary>
    CubicTo,

    /// <summary>Close the contour (no points).</summary>
    Close,
}

/// <summary>
/// Records path commands into reusable arrays so an outline can be inspected or replayed into another
/// sink later. Grows on demand and keeps its capacity across <see cref="Clear"/>.
/// </summary>
public sealed class PathRecorder : IPathSink
{
    private PathVerb[] _verbs = new PathVerb[64];
    private float[] _points = new float[256];
    private int _verbCount;
    private int _pointCount;

    /// <summary>Number of recorded commands.</summary>
    public int VerbCount => _verbCount;

    /// <summary>The recorded commands.</summary>
    public ReadOnlySpan<PathVerb> Verbs => _verbs.AsSpan(0, _verbCount);

    /// <summary>The recorded coordinates, x/y interleaved, in command order.</summary>
    public ReadOnlySpan<float> Points => _points.AsSpan(0, _pointCount);

    /// <summary>Number of <see cref="PathVerb.Close"/> commands, i.e. closed contours.</summary>
    public int ClosedContours
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _verbCount; i++)
            {
                if (_verbs[i] == PathVerb.Close) n++;
            }

            return n;
        }
    }

    /// <summary>Forgets the recorded path, keeping the storage.</summary>
    public void Clear()
    {
        _verbCount = 0;
        _pointCount = 0;
    }

    /// <summary>A struct sink forwarding to this recorder, for <see cref="SpriteFont.Draw{TSink}"/>.</summary>
    public Sink AsSink() => new(this);

    /// <summary>Bounding box of all recorded points (control points included). False when empty.</summary>
    public bool TryGetBounds(out float minX, out float minY, out float maxX, out float maxY)
    {
        minX = minY = float.PositiveInfinity;
        maxX = maxY = float.NegativeInfinity;
        for (int i = 0; i + 1 < _pointCount; i += 2)
        {
            minX = MathF.Min(minX, _points[i]);
            maxX = MathF.Max(maxX, _points[i]);
            minY = MathF.Min(minY, _points[i + 1]);
            maxY = MathF.Max(maxY, _points[i + 1]);
        }

        return _pointCount > 0;
    }

    /// <summary>Replays the recorded commands into <paramref name="sink"/>.</summary>
    public void Replay<TSink>(ref TSink sink) where TSink : struct, IPathSink
    {
        int p = 0;
        for (int i = 0; i < _verbCount; i++)
        {
            switch (_verbs[i])
            {
                case PathVerb.MoveTo:
                    sink.MoveTo(_points[p], _points[p + 1]);
                    p += 2;
                    break;
                case PathVerb.LineTo:
                    sink.LineTo(_points[p], _points[p + 1]);
                    p += 2;
                    break;
                case PathVerb.QuadTo:
                    sink.QuadTo(_points[p], _points[p + 1], _points[p + 2], _points[p + 3]);
                    p += 4;
                    break;
                case PathVerb.CubicTo:
                    sink.CubicTo(_points[p], _points[p + 1], _points[p + 2], _points[p + 3], _points[p + 4], _points[p + 5]);
                    p += 6;
                    break;
                default:
                    sink.Close();
                    break;
            }
        }
    }

    /// <inheritdoc />
    public void MoveTo(float x, float y)
    {
        Verb(PathVerb.MoveTo);
        Point(x, y);
    }

    /// <inheritdoc />
    public void LineTo(float x, float y)
    {
        Verb(PathVerb.LineTo);
        Point(x, y);
    }

    /// <inheritdoc />
    public void QuadTo(float cx, float cy, float x, float y)
    {
        Verb(PathVerb.QuadTo);
        Point(cx, cy);
        Point(x, y);
    }

    /// <inheritdoc />
    public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        Verb(PathVerb.CubicTo);
        Point(c1x, c1y);
        Point(c2x, c2y);
        Point(x, y);
    }

    /// <inheritdoc />
    public void Close() => Verb(PathVerb.Close);

    private void Verb(PathVerb v)
    {
        if (_verbCount == _verbs.Length) Array.Resize(ref _verbs, _verbs.Length * 2);
        _verbs[_verbCount++] = v;
    }

    private void Point(float x, float y)
    {
        if (_pointCount + 2 > _points.Length) Array.Resize(ref _points, _points.Length * 2);
        _points[_pointCount++] = x;
        _points[_pointCount++] = y;
    }

    /// <summary>A struct <see cref="IPathSink"/> forwarding to a <see cref="PathRecorder"/>.</summary>
    public readonly struct Sink : IPathSink
    {
        private readonly PathRecorder _r;

        public Sink(PathRecorder recorder)
        {
            ArgumentNullException.ThrowIfNull(recorder);
            _r = recorder;
        }

        public void MoveTo(float x, float y) => _r.MoveTo(x, y);

        public void LineTo(float x, float y) => _r.LineTo(x, y);

        public void QuadTo(float cx, float cy, float x, float y) => _r.QuadTo(cx, cy, x, y);

        public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y) => _r.CubicTo(c1x, c1y, c2x, c2y, x, y);

        public void Close() => _r.Close();
    }
}
