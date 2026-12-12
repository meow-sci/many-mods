using Purr2D2.Core;

namespace Purr2D2.Cutting;

/// <summary>Bounded, repeatable variation followed by broad sections along the part's own axes.</summary>
internal static class AssistedSliceGeometry
{
    internal static IEnumerable<SlicePlane> Candidates(SliceFace[][] source, IReadOnlyList<CutPoint> axes, uint seed = 0)
        => Candidates(Positions(source), axes, seed);

    /// <summary>Every distinct position of each solid, which spans the same range as its corners.</summary>
    internal static CutPoint[] Positions(SliceFace[][] source)
    {
        var all = new List<CutPoint>();
        foreach (var solid in source)
        {
            var points = SlicePoints.FirstSeen(solid);
            all.AddRange(points.Points.AsSpan(0, points.Count));
        }
        return all.ToArray();
    }

    internal static (double Low, double High) Range(CutPoint[] positions, CutPoint axis)
    {
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (var p in positions) { double d = CutPoint.Dot(p, axis); low = Math.Min(low, d); high = Math.Max(high, d); }
        return (low, high);
    }

    internal static IEnumerable<SlicePlane> Candidates(CutPoint[] vertices, IReadOnlyList<CutPoint> axes, uint seed)
    {
        if (vertices.Length == 0) yield break;
        var sections = axes.Select(a => a.Normalized).Where(a => a.Length > .9).Select(axis =>
        {
            var (low, high) = Range(vertices, axis);
            return (axis, low, span: high - low);
        }).Where(s => double.IsFinite(s.span) && s.span > .01).OrderByDescending(s => s.span).ToArray();
        var random = new SliceRandom(seed);
        // Start near the broadest section, with enough tilt and offset to make successive
        // cuts visibly distinct without deliberately creating tiny fragments.
        foreach (var section in sections)
        {
            Basis(section.axis, out var u, out var v);
            for (int i = 0; i < 2; i++)
            {
                var normal = (section.axis + u * random.Signed(.12, .32) + v * random.Signed(.08, .26)).Normalized;
                var (low, high) = Range(vertices, normal);
                yield return new(normal, low + (high - low) * (.39 + random.Next() * .22));
            }
        }
        // Authored compound trim can defeat particular oblique contours; keep a bounded
        // axis-aligned fallback set as well, especially for already cut thin fragments.
        foreach (var section in sections)
            foreach (double fraction in new[] { .43, .57, .5 })
                yield return new(section.axis, section.low + section.span * fraction);
    }

    internal static void Basis(CutPoint normal, out CutPoint u, out CutPoint v)
    {
        var helper = Math.Abs(normal.X) < .75 ? new CutPoint(1, 0, 0) : new CutPoint(0, 1, 0);
        u = CutPoint.Cross(normal, helper).Normalized; v = CutPoint.Cross(normal, u).Normalized;
    }

    internal struct SliceRandom(uint seed)
    {
        private uint _state = seed ^ 0xa511e9b3u;
        internal double Next()
        {
            _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
            return _state / 4294967296.0;
        }
        internal double Signed(double low, double high) => (Next() < .5 ? -1 : 1) * (low + (high - low) * Next());
    }
}

/// <summary>
/// A coarse zig-zag section, represented by an invertible piecewise-linear shear.
/// Split at the bends before either mapping so every surface and both complementary
/// caps share the same actual facets. The exterior is restored by the inverse map;
/// its interpolated texture coordinates remain attached to the original triangles.
/// </summary>
internal static class FacetedSliceGeometry
{
    private sealed class Profile(CutPoint normal, CutPoint across, double[] knots, double[] heights)
    {
        internal readonly CutPoint Normal = normal, Across = across;
        internal readonly double[] Knots = knots;
        internal (double Height, double Slope) At(double x)
        {
            int segment = 0;
            while (segment < Knots.Length - 2 && x > Knots[segment + 1]) segment++;
            double slope = (heights[segment + 1] - heights[segment]) / (Knots[segment + 1] - Knots[segment]);
            return (heights[segment] + (x - Knots[segment]) * slope, slope);
        }
    }

    internal static bool TrySlice(SliceFace[][] source, SlicePlane plane, uint seed,
        out PlaneSliceResult? result, out string reason, CancellationToken cancel = default, SliceGeometryBudget? geometry = null)
        => TrySlice(new Source(source), plane, seed, out result, out reason, cancel, geometry);

    /// <summary>Seam-welded source solids and their extent, shared by every faceted attempt.</summary>
    internal sealed class Source(SliceFace[][] solids, CutPoint[]? positions = null, IReadOnlyList<PlaneSlicer.SliceAudit>? audits = null)
    {
        internal readonly SliceFace[][] Solids = solids;
        internal readonly CutPoint[] Positions = positions ?? AssistedSliceGeometry.Positions(solids);
        internal readonly double Volume = solids.Sum(s => PlaneSlicer.Properties(s).Volume);
        private readonly (SliceFace[] Faces, double Epsilon)?[] _canonical = new (SliceFace[], double)?[solids.Length];
        internal (SliceFace[] Faces, double Epsilon) Canonical(int solid)
        {
            if (_canonical[solid] is { } known) return known;
            SliceFace[] faces;
            if (audits?[solid] is { Points: { } points, Welded: { } welded })
            {
                faces = PlaneSlicer.Canonical(Solids[solid], points, welded);
                if (ReferenceEquals(faces, Solids[solid])) { _canonical[solid] = (faces, audits[solid].Epsilon); return (faces, audits[solid].Epsilon); }
            }
            else faces = PlaneSlicer.CanonicalPositions(Solids[solid]);
            var result = (faces, PlaneSlicer.TopologyTolerance(faces));
            _canonical[solid] = result; return result;
        }
    }

    internal static bool TrySlice(Source prepared, SlicePlane plane, uint seed,
        out PlaneSliceResult? result, out string reason, CancellationToken cancel = default, SliceGeometryBudget? geometry = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        result = null;
        try
        {
            var source = prepared.Solids; var points = prepared.Positions;
            long triangles = source.Sum(s => (long)s.Length);
            if (!geometry.AllowsSource(source.Length, triangles))
            { reason = $"Faceted source exceeds the geometry budget ({geometry.SourceUsage(source.Length, triangles)}). {SliceGeometryBudget.SettingsHint}"; return false; }
            if (points.Length == 0) { reason = "No geometry for a faceted section."; return false; }
            var normal = plane.Normal.Normalized;
            AssistedSliceGeometry.Basis(normal, out var u, out var v);
            var random = new AssistedSliceGeometry.SliceRandom(seed ^ 0x738a472du);
            double rotation = random.Next() * Math.PI;
            var across = u * Math.Cos(rotation) + v * Math.Sin(rotation);
            var (low, high) = AssistedSliceGeometry.Range(points, across);
            var (near, far) = AssistedSliceGeometry.Range(points, normal);
            double depth = far - near, span = high - low;
            if (span < .01 || depth < .01) { reason = "Section is too small for coarse bends."; return false; }
            // Four broad facets, with three irregularly spaced bends. Amplitude scales
            // down with the remaining fragment so third-generation cuts stay practical.
            double amplitude = Math.Min(span * .065, depth * .095) * (.8 + random.Next() * .4);
            double[] knots = [low, low + span * (.19 + random.Next() * .08), low + span * (.45 + random.Next() * .1), low + span * (.72 + random.Next() * .08), high];
            double sign = random.Next() < .5 ? -1 : 1;
            double[] heights = [0, amplitude * sign, -amplitude * sign * (.65 + random.Next() * .35), amplitude * sign * (.65 + random.Next() * .35), 0];
            var profile = new Profile(normal, across, knots, heights);
            var warped = new SliceFace[source.Length][]; var audits = new PlaneSlicer.SliceAudit[source.Length];
            int refused = int.MaxValue; var errors = new InvalidDataException?[source.Length];
            SliceWork.For(source.Length, triangles, cancel, i =>
            {
                if (i > Volatile.Read(ref refused)) return; // The first refusal in order decides.
                try
                {
                    var (faces, epsilon) = prepared.Canonical(i);
                    warped[i] = Map(Split(faces, epsilon, profile, cancel, geometry), profile, inverse: false);
                    audits[i] = PlaneSlicer.Audit(warped[i], geometry);
                    if (audits[i].Failure != null) SliceWork.Lower(ref refused, i);
                }
                catch (InvalidDataException error) { errors[i] = error; SliceWork.Lower(ref refused, i); }
            });
            long warpedTriangles = 0;
            for (int i = 0; i < warped.Length; i++)
            {
                if (errors[i] is { } error) throw error;
                if (audits[i].Failure is { } failure) { reason = "Faceted forward map: " + failure; return false; }
                warpedTriangles += warped[i].Length;
                if (!geometry.AllowsSource(i + 1, warpedTriangles))
                    throw new InvalidDataException($"Faceted source exceeds the subdivision budget ({geometry.SourceUsage(i + 1, warpedTriangles)}). {SliceGeometryBudget.SettingsHint}");
            }
            if (!new PlaneSlicer.Compound(warped, geometry, audits).TrySlice(plane, out var clipped, out reason, cancellation: cancel)) { reason = "Faceted clipping: " + reason; return false; }
            var pieces = new List<SlicePiece>(); long outputTriangles = 0;
            foreach (var piece in clipped!.Pieces)
            {
                var solids = piece.ClosedSolids ?? [piece.Faces];
                var restored = new SliceFace[solids.Length][]; var problems = new string?[solids.Length];
                refused = int.MaxValue; errors = new InvalidDataException?[solids.Length];
                SliceWork.For(solids.Length, piece.Faces.Length, cancel, i =>
                {
                    if (i > Volatile.Read(ref refused)) return;
                    try
                    {
                        var canonical = PlaneSlicer.CanonicalPositions(solids[i], out double epsilon);
                        var inverseSplit = Split(canonical, epsilon, profile, cancel, geometry);
                        if (PlaneSlicer.Audit(inverseSplit, geometry).Failure is { } split) problems[i] = "Faceted inverse subdivision: " + split;
                        else
                        {
                            restored[i] = Map(inverseSplit, profile, inverse: true);
                            if (PlaneSlicer.Audit(restored[i], geometry).Failure is { } mapped) problems[i] = "Faceted inverse map: " + mapped;
                        }
                        if (problems[i] != null) SliceWork.Lower(ref refused, i);
                    }
                    catch (InvalidDataException error) { errors[i] = error; SliceWork.Lower(ref refused, i); }
                });
                for (int i = 0; i < solids.Length; i++)
                {
                    if (errors[i] is { } error) throw error;
                    if (problems[i] is { } problem) { reason = problem; return false; }
                }
                var all = PlaneSlicer.Join(restored, restored.Sum(s => (long)s.Length));
                if (!geometry.AllowsFragment(restored.Length, all.Length))
                    throw new InvalidDataException($"Faceted output exceeds the subdivision budget ({geometry.FragmentUsage(restored.Length, all.Length)}). {SliceGeometryBudget.SettingsHint}");
                var properties = PlaneSlicer.Properties(all);
                pieces.Add(new(all, properties.Volume, properties.Centroid, properties.Inertia, piece.PositiveSide) { ClosedSolids = restored });
                outputTriangles += all.Length;
                if (outputTriangles > geometry.OutputTriangles)
                    throw new InvalidDataException($"Faceted output exceeds the combined triangle budget ({outputTriangles:N0} / {geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            }
            if (Math.Abs(pieces.Sum(p => p.Volume) - prepared.Volume) > Math.Max(1e-10, prepared.Volume * 2e-6))
            { reason = "Faceted section failed volume conservation."; return false; }
            result = new(pieces.ToArray(), clipped.EffectivePlane, prepared.Volume, clipped.ContourCount, clipped.HoleCount);
            reason = ""; return true;
        }
        catch (InvalidDataException error) { reason = error.Message; return false; }
    }

    private static SliceFace[] Map(SliceFace[] source, Profile profile, bool inverse)
    {
        var result = new SliceFace[source.Length];
        double direction = inverse ? 1 : -1;
        for (int i = 0; i < source.Length; i++)
        {
            ref readonly var f = ref source[i];
            double slope = profile.At(CutPoint.Dot((f.A.Position + f.B.Position + f.C.Position) / 3, profile.Across)).Slope;
            result[i] = new(Convert(f.A, slope), Convert(f.B, slope), Convert(f.C, slope), f.Material);
        }
        return result;
        SliceVertex Convert(SliceVertex vertex, double slope)
        {
            double height = profile.At(CutPoint.Dot(vertex.Position, profile.Across)).Height;
            var p = vertex.Position + profile.Normal * (height * direction);
            var n = (vertex.Normal - profile.Across * (direction * slope * CutPoint.Dot(vertex.Normal, profile.Normal))).Normalized;
            return new(p, n, vertex.U, vertex.V);
        }
    }

    /// <summary>Subdivide seam-welded faces at the profile's bends. Returns the source itself when no bend touches it.</summary>
    private static SliceFace[] Split(SliceFace[] source, double epsilon, Profile profile, CancellationToken cancel, SliceGeometryBudget geometry)
    {
        var current = source;
        // One shared intersection position per geometric edge, including UV seams.
        foreach (double knot in profile.Knots.Skip(1).SkipLast(1))
        {
            if (!Touches(current, knot)) continue;
            var output = new List<SliceFace>(current.Length + current.Length / 8 + 256);
            var intersections = new Dictionary<(CutPoint, CutPoint), CutPoint>();
            var vertices = new SliceVertex[3]; var distance = new double[3];
            var polygon = new List<SliceVertex>(4);
            SliceVertex Snap(SliceVertex vertex)
            {
                double d = CutPoint.Dot(vertex.Position, profile.Across) - knot;
                return Math.Abs(d) <= epsilon * 2 ? vertex with { Position = vertex.Position - profile.Across * d } : vertex;
            }
            for (int i = 0; i < current.Length; i++)
            {
                if ((i & 255) == 0) cancel.ThrowIfCancellationRequested();
                var f = current[i];
                vertices[0] = Snap(f.A); vertices[1] = Snap(f.B); vertices[2] = Snap(f.C);
                f = new(vertices[0], vertices[1], vertices[2], f.Material);
                double minimum = double.PositiveInfinity, maximum = double.NegativeInfinity;
                for (int j = 0; j < 3; j++)
                {
                    double d = CutPoint.Dot(vertices[j].Position, profile.Across) - knot;
                    distance[j] = Math.Abs(d) < epsilon ? 0 : d;
                    minimum = Math.Min(minimum, distance[j]); maximum = Math.Max(maximum, distance[j]);
                }
                if (minimum >= 0 || maximum <= 0) { output.Add(f); continue; }
                Emit(true); Emit(false);
                void Emit(bool positive)
                {
                    polygon.Clear();
                    for (int edge = 0; edge < 3; edge++)
                    {
                        int next = (edge + 1) % 3;
                        var a = vertices[edge]; var b = vertices[next];
                        double da = distance[edge], db = distance[next];
                        bool inside = positive ? da >= 0 : da <= 0;
                        bool otherInside = positive ? db >= 0 : db <= 0;
                        if (inside) polygon.Add(a);
                        if (inside == otherInside) continue;
                        double t = da / (da - db);
                        if (da == 0 || db == 0) continue;
                        var key = Before(a.Position, b.Position) ? (a.Position, b.Position) : (b.Position, a.Position);
                        if (!intersections.TryGetValue(key, out var position))
                        {
                            var delta = key.Item2 - key.Item1;
                            position = key.Item1 + delta * ((knot - CutPoint.Dot(key.Item1, profile.Across)) / CutPoint.Dot(delta, profile.Across));
                            intersections[key] = position;
                        }
                        polygon.Add(SliceVertex.Lerp(a, b, t) with { Position = position });
                    }
                    if (polygon.Count < 3) return;
                    // A triangle/quad created by clipping has no extra collinear boundary
                    // vertices, so a simple fan adds at most two triangles per side.
                    for (int j = 1; j < polygon.Count - 1; j++)
                        if (CutPoint.Cross(polygon[j].Position - polygon[0].Position, polygon[j + 1].Position - polygon[0].Position).LengthSquared > 1e-24)
                            output.Add(new(polygon[0], polygon[j], polygon[j + 1], f.Material));
                }
                if (output.Count > geometry.OutputTriangles)
                    throw new InvalidDataException($"Faceted subdivision exceeds the triangle budget ({output.Count:N0} / {geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            }
            current = output.ToArray();
        }
        return current;
        // Most solids of a compound lie between two bends. Nothing there is snapped or divided.
        bool Touches(SliceFace[] faces, double knot)
        {
            bool above = false, below = false;
            foreach (ref readonly var f in faces.AsSpan())
            {
                double a = CutPoint.Dot(f.A.Position, profile.Across) - knot, b = CutPoint.Dot(f.B.Position, profile.Across) - knot,
                    c = CutPoint.Dot(f.C.Position, profile.Across) - knot;
                if (Math.Abs(a) <= epsilon * 2 || Math.Abs(b) <= epsilon * 2 || Math.Abs(c) <= epsilon * 2) return true;
                above |= a > 0 || b > 0 || c > 0; below |= a < 0 || b < 0 || c < 0;
                if (above && below) return true;
            }
            return false;
        }
        static bool Before(CutPoint a, CutPoint b) => a.X != b.X ? a.X < b.X : a.Y != b.Y ? a.Y < b.Y : a.Z < b.Z;
    }
}
