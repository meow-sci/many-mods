using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics.Tests;

/// <summary>
/// The truth the contact search is held to (ruling of 2026-12-16, task-3b report section 1): the least way out of a
/// wheel's inner cylinder (with its rounding) from a shape (with its), by brute force in double. Over unit directions
/// <c>n</c> (from the shape toward the wheel) the depth along <c>n</c> is
/// <c>D(n) = wheel rounding + shape rounding + h_wheel(-n) + h_shape(n)</c> (support functions of the cores); the true
/// depth is its least value. Every direction gives an upper bound, so candidates are tried freely: a dense sphere, the
/// exact feature directions (face normals from every vertex triple, every edge across the axle, the axle, every vertex
/// straight off the axle) and then a pattern search on the sphere from the best few.
/// </summary>
internal sealed class LeastWayOut
{
    private readonly double _wheelRadius, _wheelHalf, _rounding;
    private readonly (double X, double Y, double Z)[] _vertices;     // core vertices of a polytope shape, world
    private readonly ShapeKind _kind;
    private readonly (double X, double Y, double Z) _p, _ex, _ey, _ez, _h;
    private List<(double X, double Y, double Z)> _fixed = [], _wide = [];
    private readonly List<(double X, double Y, double Z)> _last = [];
    private (double X, double Y, double Z) _hub, _axle;

    public LeastWayOut(WheelSpec wheel, ObstacleSet set, int index, Vector3 axle, int dense = 4000)
    {
        double m = MathF.Min(0.25f * wheel.Radius, 0.45f * wheel.Width);
        _wheelRadius = wheel.Radius - m;
        _wheelHalf = 0.5 * wheel.Width - m;
        var s = set[index];
        _kind = s.Kind;
        _p = D(s.Position);
        _ex = D(Vector3.Transform(Vector3.UnitX, s.Orientation));
        _ey = D(Vector3.Transform(Vector3.UnitY, s.Orientation));
        _ez = D(Vector3.Transform(Vector3.UnitZ, s.Orientation));
        _h = D(s.HalfSize);
        double shapeRounding = s.Kind is ShapeKind.Sphere or ShapeKind.Capsule ? s.HalfSize.X : 0;
        _rounding = m + shapeRounding;
        _axle = Unit(D(axle));
        if (s.Kind is ShapeKind.Hull or ShapeKind.Triangle)
        {
            _vertices = new (double, double, double)[s.VertexCount];
            for (int i = 0; i < _vertices.Length; i++) _vertices[i] = Add(_p, D(Vector3.Transform(set.VerticesOf(s)[i], s.Orientation)));
        }
        else if (s.Kind == ShapeKind.Box)
        {
            _vertices = new (double, double, double)[8];
            for (int i = 0; i < 8; i++)
                _vertices[i] = Add(_p, Add(Mul(_ex, (i & 1) != 0 ? _h.X : -_h.X), Add(Mul(_ey, (i & 2) != 0 ? _h.Y : -_h.Y), Mul(_ez, (i & 4) != 0 ? _h.Z : -_h.Z))));
        }
        else _vertices = [];

        // Directions that do not depend on where the hub is.
        double golden = Math.PI * (3 - Math.Sqrt(5));
        for (int i = 0; i < dense; i++)
        {
            double y = 1 - 2 * (i + 0.5) / dense, r = Math.Sqrt(1 - y * y), a = golden * i;
            _fixed.Add((r * Math.Cos(a), y, r * Math.Sin(a)));
        }
        AddBoth(_axle);
        var v = _vertices;
        for (int i = 0; i < v.Length; i++)
        for (int j = i + 1; j < v.Length; j++)
        {
            var e = Sub(v[j], v[i]);
            AddBoth(Cross(e, _axle));
            for (int k = j + 1; k < v.Length; k++) AddBoth(Cross(e, Sub(v[k], v[i])));
        }
        if (s.Kind is ShapeKind.Capsule or ShapeKind.Cylinder)
        {
            AddBoth(_ey);
            AddBoth(Cross(_ey, _axle));
        }
    }

    /// <summary>
    /// Keeps only the fixed directions that can still be least for a hub within <paramref name="travel"/> of
    /// <paramref name="hub"/>: each depth moves by at most the hub's move, so one more than twice that above the least
    /// can never become it.
    /// </summary>
    public void Prune(Vector3 hub, double travel)
    {
        _last.Clear();
        _hub = D(hub);
        double least = double.MaxValue;
        foreach (var n in _fixed) least = Math.Min(least, Depth(n));
        _fixed.RemoveAll(n => Depth(n) > least + 2 * travel + 1e-6);
        _wide = [.. _fixed];
    }

    /// <summary>
    /// For the next hubs, all within <paramref name="travel"/> of <paramref name="hub"/>: the fixed directions are those
    /// of the last <see cref="Prune"/> that can still be least there (the same sound bound).
    /// </summary>
    public void Narrow(Vector3 hub, double travel)
    {
        _hub = D(hub);
        double least = double.MaxValue;
        foreach (var n in _wide) least = Math.Min(least, Depth(n));
        _fixed = _wide.FindAll(n => Depth(n) <= least + 2 * travel + 1e-6);
        _follow = true;
        Array.Fill(_ridgeT, double.NaN);
    }

    /// <summary>The true least depth at this hub (positive: overlapping) and its direction.</summary>
    public (double Depth, Vector3 Direction) At(Vector3 hub)
    {
        _hub = D(hub);
        double best = double.MaxValue;
        var bestN = (0.0, 1.0, 0.0);
        const int K = 16;
        Span<(double, double, double)> top = stackalloc (double, double, double)[K];
        Span<double> topD = stackalloc double[K];
        topD.Fill(double.MaxValue);
        void Try((double, double, double) n, Span<(double, double, double)> top, Span<double> topD)
        {
            double d = Depth(n);
            for (int k = 0; k < K; k++)
            {
                if (d >= topD[k]) continue;
                for (int j = K - 1; j > k; j--) { topD[j] = topD[j - 1]; top[j] = top[j - 1]; }
                topD[k] = d;
                top[k] = n;
                break;
            }
        }
        // The last hub's least ways out, refined from close by: the hub moved little, so they moved little.
        Span<(double, double, double)> seeds = stackalloc (double, double, double)[_last.Count];
        for (int k = 0; k < seeds.Length; k++) seeds[k] = _last[k];
        _last.Clear();
        foreach (var seed in seeds)
        {
            var (n, d) = Refine(seed, Depth(seed), 1e-4);
            _last.Add(n);
            if (d < best) { best = d; bestN = n; }
        }
        foreach (var n in _fixed) Try(n, top, topD);
        // Vertices (and centres of round shapes) straight off the axle.
        foreach (var p in _vertices) OffAxle(p, top, topD, Try);
        if (_kind is ShapeKind.Sphere or ShapeKind.Cylinder) OffAxle(_p, top, topD, Try);
        if (_kind is ShapeKind.Capsule)
        {
            OffAxle(Add(_p, Mul(_ey, _h.Y)), top, topD, Try);
            OffAxle(Sub(_p, Mul(_ey, _h.Y)), top, topD, Try);
        }
        // A candidate refined from afar only where it may still beat them (a coarse direction is a little above its least).
        var refined = new List<(double, double, double)>(_last);
        for (int k = 0; k < K; k++)
        {
            // Smooth basins: a coarse direction (3 degrees apart) is at most about 2 mm above its least; kinked ones are
            // among the exact feature directions, and ridges are searched apart.
            if (topD[k] == double.MaxValue || seeds.Length > 0 && topD[k] > best + 0.002) continue;
            bool known = false;
            foreach (var seed in refined) known |= Dot(seed, top[k]) > 0.99;   // within 8 degrees: it falls to that one's least
            if (known || topD[k] > topD[0] + 0.02) continue;
            refined.Add(top[k]);
            var (n, d) = Refine(top[k], topD[k], 1e-2);
            if (_last.Count < 3) _last.Add(n);
            else
            {
                int worstSeed = 0;
                for (int j = 1; j < _last.Count; j++) if (Depth(_last[j]) > Depth(_last[worstSeed])) worstSeed = j;
                if (d < Depth(_last[worstSeed])) _last[worstSeed] = n;
            }
            if (d < best) { best = d; bestN = n; }
        }
        // Ridges: square to the wheel's axle, and to a round shape's axis.
        var (rn, rd) = Ridge(_axle, 0);
        if (rd < best) { best = rd; bestN = rn; }
        if (_kind is ShapeKind.Capsule or ShapeKind.Cylinder)
        {
            (rn, rd) = Ridge(_ey, 1);
            if (rd < best) { best = rd; bestN = rn; }
        }
        // And square to a box's or a triangle's edges: there two corners stand equally high, and a rim sweeping over
        // the edge puts the least on that ridge, which the search on the sphere stalls against.
        if (_kind is ShapeKind.Box or ShapeKind.Triangle)
            for (int e = 0; e < 3; e++)
            {
                var edge = _kind == ShapeKind.Box ? (e == 0 ? _ex : e == 1 ? _ey : _ez) : Sub(_vertices[(e + 1) % 3], _vertices[e]);
                (rn, rd) = Ridge(edge, 2 + e);
                if (rd < best) { best = rd; bestN = rn; }
            }
        // For a standalone separated hull, the sampled directions can miss the narrow minimum at a true edge.
        // Test the exact separating directions of all chords as well. Rock sweeps follow their last refined
        // directions instead, since rebuilding the edge candidates at every 10 um step is much more expensive.
        if (!_follow && _kind == ShapeKind.Hull)
        {
            if (best < _rounding) HullEdges(ref bestN, ref best);
            else HullRidges(ref bestN, ref best);
        }
        return (best, new Vector3((float)bestN.Item1, (float)bestN.Item2, (float)bestN.Item3));
    }

    private void HullEdges(ref (double, double, double) bestN, ref double best)
    {
        for (int i = 0; i < _vertices.Length; i++)
        for (int j = i + 1; j < _vertices.Length; j++)
        {
            var start = Sub(_vertices[i], _hub);
            var edge = Sub(_vertices[j], _vertices[i]);
            // Along a chord the squared distance to the wheel's convex core is convex. Its slope is
            // twice the chord direction dotted with the vector from the nearest wheel point to the chord.
            double lo = 0, hi = 1;
            for (int step = 0; step < 36; step++)
            {
                double t = (lo + hi) / 2;
                if (Dot(ToWheel(Add(start, Mul(edge, t))), edge) > 0) lo = t;
                else hi = t;
            }
            var gap = ToWheel(Add(start, Mul(edge, (lo + hi) / 2)));
            double length = Math.Sqrt(Dot(gap, gap));
            if (!(length > 0)) continue;
            var direction = Mul(gap, 1 / length);
            double depth = Depth(direction);
            if (depth < best) { best = depth; bestN = direction; }
            // Each chord point is itself in the hull. If the whole hull touches the chord's separating
            // plane, the pair attains the least depth and no other direction can be shallower.
            if (depth <= _rounding - length + 1e-10) return;
        }
    }

    private (double, double, double) ToWheel((double, double, double) p)
    {
        double along = Dot(p, _axle);
        var across = Sub(p, Mul(_axle, along));
        double radius = Math.Sqrt(Dot(across, across));
        return Add(Mul(_axle, Math.Clamp(along, -_wheelHalf, _wheelHalf) - along),
            Mul(across, radius > _wheelRadius ? _wheelRadius / radius - 1 : 0));
    }

    private void HullRidges(ref (double, double, double) bestN, ref double best)
    {
        var seed = bestN;
        for (int i = 0; i < _vertices.Length; i++)
        for (int j = i + 1; j < _vertices.Length; j++)
        {
            var edge = Sub(_vertices[j], _vertices[i]);
            if (Dot(edge, edge) < 1e-24) continue;
            var axis = Unit(edge);
            var on = Sub(seed, Mul(axis, Dot(axis, seed)));
            if (Dot(on, on) < 1e-24) continue;
            var u = Unit(on);
            var v = Cross(axis, u);
            double d = Depth(u);
            // The sphere search has already found the basin. Only nearby ridges can refine that result.
            if (Dot(seed, u) < 0.99 || d > best + 0.005) continue;
            double t = 0;
            for (double step = 1e-2; step > 1e-10; )
            {
                double a = Depth(At(t - step)), b = Depth(At(t + step));
                if (a < d && a <= b) { d = a; t -= step; }
                else if (b < d) { d = b; t += step; }
                else step *= 0.5;
            }
            if (d < best) { best = d; bestN = At(t); }

            (double, double, double) At(double angle) => Add(Mul(u, Math.Cos(angle)), Mul(v, Math.Sin(angle)));
        }
    }

    /// <summary>
    /// The least along the great circle of directions square to <paramref name="axis"/>: where a round edge (the wheel's
    /// rim, a capsule's or cylinder's side) sweeps along a straight one, the least lies on such a ridge, which a search
    /// over the sphere cannot follow. Dense in angle, then a shrinking search along the circle.
    /// </summary>
    private readonly double[] _ridgeT = [double.NaN, double.NaN, double.NaN, double.NaN, double.NaN];

    private ((double, double, double), double) Ridge((double X, double Y, double Z) axis, int which)
    {
        var (u, w) = Tangents(Unit(axis));
        (double X, double Y, double Z) At(double t) => Add(Mul(u, Math.Cos(t)), Mul(w, Math.Sin(t)));
        const int N = 720;
        double bestT = 0, best = double.MaxValue, first = 2 * Math.PI / N;
        if (double.IsNaN(_ridgeT[which]))
            for (int i = 0; i < N; i++)
            {
                double t = 2 * Math.PI * i / N, d = Depth(At(t));
                if (d < best) { best = d; bestT = t; }
            }
        else
        {
            // Followed from the last hub's (a full scan again at every Narrow).
            bestT = _ridgeT[which];
            best = Depth(At(bestT));
            first = 1e-3;
        }
        for (double step = first; step > 1e-11; )
        {
            double a = Depth(At(bestT - step)), b = Depth(At(bestT + step));
            if (a < best && a <= b) { best = a; bestT -= step; }
            else if (b < best) { best = b; bestT += step; }
            else step *= 0.5;
        }
        if (_follow) _ridgeT[which] = bestT;
        return (At(bestT), best);
    }

    private bool _follow;

    /// <summary>The depth along a given direction (an upper bound of the least).</summary>
    public double Along(Vector3 hub, Vector3 n)
    {
        _hub = D(hub);
        return Depth(Unit(D(n)));
    }

    private delegate void Trier((double, double, double) n, Span<(double, double, double)> top, Span<double> topD);

    private void OffAxle((double X, double Y, double Z) p, Span<(double, double, double)> top, Span<double> topD, Trier tryIt)
    {
        var r = Sub(_hub, p);
        var off = Sub(r, Mul(_axle, Dot(r, _axle)));
        if (Dot(off, off) > 1e-24) { tryIt(Unit(off), top, topD); tryIt(Unit(Mul(off, -1)), top, topD); }
    }

    private void AddBoth((double X, double Y, double Z) n)
    {
        if (Dot(n, n) < 1e-24) return;
        n = Unit(n);
        _fixed.Add(n);
        _fixed.Add(Mul(n, -1));
    }

    private ((double, double, double), double) Refine((double X, double Y, double Z) n, double d, double first)
    {
        for (double step = first; step > 1e-10; )
        {
            var (t1, t2) = Tangents(n);
            bool better = false;
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                var c = Unit(Add(n, Add(Mul(t1, step * Math.Cos(a)), Mul(t2, step * Math.Sin(a)))));
                double dc = Depth(c);
                if (dc < d) { d = dc; n = c; better = true; break; }
            }
            if (!better) step *= 0.5;
        }
        return (n, d);
    }

    private double Depth((double X, double Y, double Z) n) => _rounding + WheelH(Mul(n, -1)) + ShapeH(n);

    private double WheelH((double X, double Y, double Z) u)
    {
        double along = Dot(u, _axle);
        var across = Sub(u, Mul(_axle, along));
        return Dot(u, _hub) + _wheelRadius * Math.Sqrt(Math.Max(Dot(across, across), 0)) + _wheelHalf * Math.Abs(along);
    }

    private double ShapeH((double X, double Y, double Z) u)
    {
        switch (_kind)
        {
            case ShapeKind.Sphere: return Dot(u, _p);
            case ShapeKind.Capsule: return Dot(u, _p) + _h.Y * Math.Abs(Dot(u, _ey));
            case ShapeKind.Cylinder:
            {
                double along = Dot(u, _ey);
                var across = Sub(u, Mul(_ey, along));
                return Dot(u, _p) + _h.X * Math.Sqrt(Math.Max(Dot(across, across), 0)) + _h.Y * Math.Abs(along);
            }
            default:
            {
                double best = double.MinValue;
                foreach (var v in _vertices) best = Math.Max(best, Dot(u, v));
                return best;
            }
        }
    }

    private static ((double, double, double), (double, double, double)) Tangents((double X, double Y, double Z) n)
    {
        var a = Math.Abs(n.X) < 0.6 ? (1.0, 0.0, 0.0) : (0.0, 1.0, 0.0);
        var t1 = Unit(Cross(n, a));
        return (t1, Cross(n, t1));
    }

    private static (double X, double Y, double Z) D(Vector3 v) => (v.X, v.Y, v.Z);
    private static (double X, double Y, double Z) Add((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static (double X, double Y, double Z) Sub((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static (double X, double Y, double Z) Mul((double X, double Y, double Z) a, double s) => (a.X * s, a.Y * s, a.Z * s);
    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static (double X, double Y, double Z) Unit((double X, double Y, double Z) a) => Mul(a, 1 / Math.Sqrt(Dot(a, a)));
}
