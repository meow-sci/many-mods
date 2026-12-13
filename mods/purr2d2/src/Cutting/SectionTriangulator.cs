using System.Runtime.InteropServices;

namespace Purr2D2.Cutting;

/// <summary>
/// Fills one outer contour with holes by ear clipping. Every result has exactly the contours as its boundary,
/// whatever their shape: a contour that crosses itself is still filled, only with some overlapping triangles.
/// Nothing is refused and no point is added, so a cap always fits the cut sides vertex by vertex.
/// </summary>
internal sealed class SectionTriangulator
{
    private readonly List<double> _x = new(), _y = new();
    private readonly List<int> _id = new(), _previous = new(), _next = new();
    private readonly List<bool> _reflex = new();
    private int[] _cells = [], _nextInCell = [];
    private double _minX, _minY, _cellSize, _epsilon;
    private int _columns, _rows;

    /// <param name="outer">Counterclockwise points; <paramref name="holes"/> are clockwise.</param>
    /// <param name="triangles">Receives three point ids per counterclockwise triangle.</param>
    internal void Fill(ReadOnlySpan<int> outer, IReadOnlyList<int[]> holes, ReadOnlySpan<(double X, double Y)> points, List<int> triangles)
    {
        if (outer.Length < 3) return;
        if (outer.Length == 3 && holes.Count == 0) { triangles.AddRange(outer); return; }
        _x.Clear(); _y.Clear(); _id.Clear(); _previous.Clear(); _next.Clear();
        int start = Ring(outer, points), count = outer.Length;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        _minX = _minY = double.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            _minX = Math.Min(_minX, _x[i]); _minY = Math.Min(_minY, _y[i]);
            maxX = Math.Max(maxX, _x[i]); maxY = Math.Max(maxY, _y[i]);
        }
        double width = maxX - _minX, height = maxY - _minY, size = Math.Max(width, height);
        _epsilon = size * size * 1e-13;
        if (holes.Count > 0)
        {
            // Rightmost first: each hole then sees the outer contour or a hole that is already part of it.
            var order = new (double X, int Node)[holes.Count];
            for (int h = 0; h < holes.Count; h++)
            {
                int first = Ring(holes[h], points), right = first;
                for (int i = first; i < _x.Count; i++)
                    if (_x[i] > _x[right] || _x[i] == _x[right] && _y[i] < _y[right]) right = i;
                order[h] = (_x[right], right); count += holes[h].Length + 2;
            }
            Array.Sort(order, static (a, b) => a.X != b.X ? b.X.CompareTo(a.X) : a.Node.CompareTo(b.Node));
            foreach (var (_, node) in order) Join(start, node);
        }
        CollectionsMarshal.SetCount(_reflex, _x.Count);
        var reflex = CollectionsMarshal.AsSpan(_reflex);
        int bent = 0;
        for (int i = 0, node = start; i < count; i++, node = _next[node])
            if (reflex[node] = Turn(_previous[node], node, _next[node]) <= _epsilon) bent++;
        BuildGrid(width, height, bent, start, count);
        Clip(start, count, triangles);
    }

    private int Ring(ReadOnlySpan<int> ids, ReadOnlySpan<(double X, double Y)> points)
    {
        int first = _x.Count;
        for (int i = 0; i < ids.Length; i++)
        {
            _x.Add(points[ids[i]].X); _y.Add(points[ids[i]].Y); _id.Add(ids[i]);
            _previous.Add(first + (i + ids.Length - 1) % ids.Length); _next.Add(first + (i + 1) % ids.Length);
        }
        return first;
    }

    /// <summary>Opens a hole into the surrounding contour with a pair of opposite edges to a vertex it can see.</summary>
    private void Join(int start, int hole)
    {
        double hx = _x[hole], hy = _y[hole], best = double.PositiveInfinity, hitX = 0;
        int bridge = -1, node = start;
        do
        {
            int next = _next[node];
            // The outline has its inside on the left: to the hole's right, an upward edge closes it in.
            if (_y[node] <= hy && _y[next] >= hy && _y[next] != _y[node])
            {
                double at = _x[node] + (hy - _y[node]) * (_x[next] - _x[node]) / (_y[next] - _y[node]);
                if (at >= hx && at - hx < best)
                {
                    best = at - hx; hitX = at;
                    bridge = _y[node] == hy ? node : _y[next] == hy ? next : _x[node] > _x[next] ? node : next;
                }
            }
            node = next;
        } while (node != start);
        if (bridge < 0)
        {
            // Crossing contours can leave a hole outside: connect it to the nearest vertex.
            do
            {
                double dx = _x[node] - hx, dy = _y[node] - hy, d = dx * dx + dy * dy;
                if (d < best) { best = d; bridge = node; }
                node = _next[node];
            } while (node != start);
        }
        else if (_y[bridge] != hy)
        {
            // Of the vertices inside the triangle hole-hit-bridge, the one closest in angle is visible.
            double bx = _x[bridge], by = _y[bridge], flattest = double.PositiveInfinity; int candidate = bridge;
            double low = Math.Min(hy, by), high = Math.Max(hy, by); bool under = by < hy;
            do
            {
                double x = _x[node], y = _y[node];
                if (x > hx && x <= bx && y >= low && y <= high && (under
                    ? InsideTriangle(x, y, hx, hy, bx, by, hitX, hy) : InsideTriangle(x, y, hx, hy, hitX, hy, bx, by)))
                {
                    double slope = Math.Abs(hy - y) / (x - hx);
                    if ((slope < flattest || slope == flattest && x < _x[candidate]) && Inside(node, hole)) { candidate = node; flattest = slope; }
                }
                node = _next[node];
            } while (node != start);
            bridge = candidate;
        }
        if (!Inside(bridge, hole))
        {
            // The same point can occur several times after earlier bridges: use the occurrence that faces the hole.
            node = _next[bridge];
            while (node != bridge && !(_x[node] == _x[bridge] && _y[node] == _y[bridge] && Inside(node, hole))) node = _next[node];
            bridge = node;
        }
        int bridgeCopy = Copy(bridge), holeCopy = Copy(hole);
        int after = _next[bridge], before = _previous[hole];
        Link(bridge, hole); Link(before, holeCopy); Link(holeCopy, bridgeCopy); Link(bridgeCopy, after);

        int Copy(int source)
        {
            _x.Add(_x[source]); _y.Add(_y[source]); _id.Add(_id[source]); _previous.Add(0); _next.Add(0);
            return _x.Count - 1;
        }
    }

    private void Link(int a, int b) { _next[a] = b; _previous[b] = a; }

    /// <summary>Whether the direction from a contour vertex to another point starts inside the contour.</summary>
    private bool Inside(int node, int target)
    {
        int p = _previous[node], n = _next[node];
        return Turn(p, node, n) > 0 ? Turn(node, target, p) >= 0 && Turn(node, n, target) >= 0
            : Turn(node, target, n) <= 0 || Turn(node, p, target) <= 0;
    }

    private double Turn(int a, int b, int c) => (_x[b] - _x[a]) * (_y[c] - _y[a]) - (_y[b] - _y[a]) * (_x[c] - _x[a]);

    private static bool InsideTriangle(double px, double py, double ax, double ay, double bx, double by, double cx, double cy) =>
        (bx - ax) * (py - ay) - (by - ay) * (px - ax) >= 0 && (cx - bx) * (py - by) - (cy - by) * (px - bx) >= 0
        && (ax - cx) * (py - cy) - (ay - cy) * (px - cx) >= 0;

    // Only reflex vertices can lie inside an ear. A grid over them keeps the search short on long contours.
    private void BuildGrid(double width, double height, int bent, int start, int count)
    {
        _cellSize = Math.Max(Math.Sqrt(width * height / Math.Max(bent, 1)), Math.Max(width, height) / 512);
        if (!(_cellSize > 0)) _cellSize = 1;
        _columns = (int)(width / _cellSize) + 1; _rows = (int)(height / _cellSize) + 1;
        if (_cells.Length < _columns * _rows) _cells = new int[_columns * _rows];
        _cells.AsSpan(0, _columns * _rows).Fill(-1);
        if (_nextInCell.Length < _x.Count) _nextInCell = new int[_x.Count];
        for (int i = 0, node = start; i < count; i++, node = _next[node])
        {
            if (!_reflex[node]) continue;
            int cell = Column(_x[node]) + Row(_y[node]) * _columns;
            _nextInCell[node] = _cells[cell]; _cells[cell] = node;
        }
    }
    private int Column(double x) => Math.Clamp((int)((x - _minX) / _cellSize), 0, _columns - 1);
    private int Row(double y) => Math.Clamp((int)((y - _minY) / _cellSize), 0, _rows - 1);

    private bool Blocked(int a, int b, int c)
    {
        var x = CollectionsMarshal.AsSpan(_x); var y = CollectionsMarshal.AsSpan(_y); var reflex = CollectionsMarshal.AsSpan(_reflex);
        double ax = x[a], ay = y[a], bx = x[b], by = y[b], cx = x[c], cy = y[c];
        double lowX = Math.Min(ax, Math.Min(bx, cx)), highX = Math.Max(ax, Math.Max(bx, cx));
        double lowY = Math.Min(ay, Math.Min(by, cy)), highY = Math.Max(ay, Math.Max(by, cy));
        int left = Column(lowX), right = Column(highX), bottom = Row(lowY), top = Row(highY);
        for (int row = bottom; row <= top; row++)
            for (int column = left; column <= right; column++)
                for (int node = _cells[column + row * _columns]; node >= 0; node = _nextInCell[node])
                {
                    if (!reflex[node]) continue;
                    double px = x[node], py = y[node];
                    if (px < lowX || px > highX || py < lowY || py > highY || !InsideTriangle(px, py, ax, ay, bx, by, cx, cy)) continue;
                    // A corner's own position never blocks: bridges and touching contours repeat points.
                    if (px == ax && py == ay || px == bx && py == by || px == cx && py == cy) continue;
                    return true;
                }
        return false;
    }

    private void Clip(int node, int count, List<int> triangles)
    {
        int unchanged = 0; // Vertices looked at since the last ear.
        while (count > 3)
        {
            int previous = _previous[node], next = _next[node];
            if (Turn(previous, node, next) > _epsilon && !Blocked(previous, node, next))
            { Cut(node); node = _next[next]; unchanged = 0; continue; }
            node = next;
            if (++unchanged <= count) continue;
            // No proper ear is left: the contour touches or crosses itself. Take the least harmful vertex:
            // straight points first (they add nothing), then small convex corners, then anything.
            int best = node; double bestSize = double.PositiveInfinity;
            for (int i = 0; i < count; i++, node = _next[node])
            {
                double size = Turn(_previous[node], node, _next[node]);
                size = Math.Abs(size) <= _epsilon ? 0 : size > 0 ? size : 1e30 - size;
                if (size < bestSize) { bestSize = size; best = node; }
            }
            node = _next[best]; Cut(best); unchanged = 0;
        }
        Emit(_previous[node], node, _next[node]);

        void Cut(int ear)
        {
            int previous = _previous[ear], next = _next[ear];
            Emit(previous, ear, next); Link(previous, next); count--;
            _reflex[ear] = false; // Out of the contour: it can no longer block another ear.
            // Corners only open up; a vertex that was convex stays out of the grid.
            if (_reflex[previous]) _reflex[previous] = Turn(_previous[previous], previous, next) <= _epsilon;
            if (_reflex[next]) _reflex[next] = Turn(previous, next, _next[next]) <= _epsilon;
        }
        void Emit(int a, int b, int c)
        {
            // Between two corners at the same point there is nothing to fill, and leaving it out opens nothing.
            if (_id[a] == _id[b] || _id[b] == _id[c] || _id[a] == _id[c]) return;
            triangles.Add(_id[a]); triangles.Add(_id[b]); triangles.Add(_id[c]);
        }
    }
}
