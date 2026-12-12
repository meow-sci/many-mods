using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Purr2D2.Core;

namespace Purr2D2.Cutting;

/// <summary>
/// The same bounded closed-solid repair is used for copied generated inputs and
/// float32 export. It preserves corner attributes and never backs or fills a hole.
/// </summary>
internal static class ClosedMeshPreparation
{
    internal static bool TryNormalize(SliceFace[] source, out SliceFace[] accepted,
        out string reason, CancellationToken cancellation = default, bool float32Conversion = false, SliceGeometryBudget? geometry = null)
        => TryNormalize(source, out accepted, out _, out reason, cancellation, float32Conversion, geometry);

    /// <summary>Also returns the passing audit of the accepted faces.</summary>
    internal static bool TryNormalize(SliceFace[] source, out SliceFace[] accepted, out PlaneSlicer.SliceAudit? audit,
        out string reason, CancellationToken cancellation = default, bool float32Conversion = false, SliceGeometryBudget? geometry = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        accepted = []; audit = null; reason = "";
        if (source.Length < 4 || source.Length > geometry.OutputTriangles)
        { reason = $"Closed solid exceeds the normalization triangle budget ({source.Length:N0} / {geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}"; return false; }
        foreach (ref readonly var f in source.AsSpan())
            if (!Finite(f.A) || !Finite(f.B) || !Finite(f.C)) { reason = "Closed solid has invalid attributes."; return false; }
        cancellation.ThrowIfCancellationRequested();
        // Preserve already-valid surfaces, including their small triangles and
        // every corner attribute. Numerical cleanup is only a recovery stage.
        audit = PlaneSlicer.Audit(source, geometry);
        if (audit.Failure == null) { accepted = source; return true; }
        audit = null;
        // Never use repair to hide pre-existing duplicate shells/faces. Only faces
        // newly made coincident by a bounded positional collapse may cancel below.
        var exact = new HashSet<(CutPoint, CutPoint, CutPoint)>();
        for (int index = 0; !float32Conversion && index < source.Length; index++)
        {
            if ((index & 255) == 0) cancellation.ThrowIfCancellationRequested();
            var f = source[index];
            var p = new[] { f.A.Position, f.B.Position, f.C.Position }.OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).ToArray();
            if (p[0] != p[1] && p[1] != p[2] && !exact.Add((p[0], p[1], p[2])))
            { reason = "Closed solid contains duplicate input faces; repair cannot discard them."; return false; }
        }
        double sourceVolume = SignedVolume(source);
        if (!double.IsFinite(sourceVolume) || sourceVolume <= 1e-24)
        { reason = "Closed solid has nonpositive or nonfinite signed volume."; return false; }
        // Sorted before welding: material batching or triangle order cannot choose
        // a different first-seen representative for the same immutable positions.
        var points = SlicePoints.Sorted(source);
        double epsilon = PlaneSlicer.TopologyTolerance(points);
        double maximumRepair = Math.Min(2e-6, epsilon * 10_000);
        int attempt = 0;
        foreach (double tolerance in new[] { 0, 1e-8, 3e-8, 1e-7, 3e-7, 1e-6, 2e-6 }.Where(t => t <= maximumRepair))
        {
            cancellation.ThrowIfCancellationRequested(); attempt++;
            var welded = tolerance == 0 ? null : new SliceWeldedPoints(points, tolerance);
            CutPoint Canonical(int corner)
            {
                int point = points.Corners[corner];
                return welded?.AddedIds == null ? points.Points[point] : welded.Positions[welded.AddedIds[point]];
            }
            var faces = new List<SliceFace>(source.Length);
            for (int i = 0; i < source.Length; i++)
            {
                ref readonly var f = ref source[i];
                var a = Canonical(i * 3); var b = Canonical(i * 3 + 1); var c = Canonical(i * 3 + 2);
                if (a == b || a == c || b == c) continue;
                if (CutPoint.Cross(b - a, c - a).LengthSquared <= 1e-20) continue;
                faces.Add(new(f.A with { Position = a }, f.B with { Position = b }, f.C with { Position = c }, f.Material));
            }
            var ids = SlicePoints.FirstSeen(SlicePoints.Span(faces)).Corners;
            var unique = new Dictionary<(int, int, int), (int Face, int Winding)>(faces.Count);
            bool duplicate = false;
            for (int face = 0; face < faces.Count; face++)
            {
                int a = ids[face * 3], b = ids[face * 3 + 1], c = ids[face * 3 + 2];
                var key = SliceManifold.Sorted(a, b, c);
                int winding = (a < b ? 1 : -1) * (b < c ? 1 : -1) * (c < a ? 1 : -1);
                if (!unique.TryGetValue(key, out var old)) unique[key] = (face, winding);
                else if (old.Winding != winding) unique.Remove(key);
                else { duplicate = true; break; }
            }
            if (duplicate) { reason = "Repair creates duplicate same-winding faces."; continue; }
            var repaired = unique.Values.Select(x => faces[x.Face]).ToArray();
            if (Accept(repaired, out audit, out reason)) { accepted = repaired; return true; }
            var stitched = StitchCollapsedEdges(repaired, Math.Min(maximumRepair, Math.Max(3e-7, epsilon * 20)), float32Conversion, cancellation);
            if (stitched != null && Accept(stitched, out audit, out reason)) { accepted = stitched; return true; }
        }
        reason = $"Normalization failed after {attempt} bounded attempts (local topology tolerance {epsilon:R} m; max weld {maximumRepair:R} m): " + reason;
        return false;

        bool Accept(SliceFace[] candidate, out PlaneSlicer.SliceAudit? passed, out string failure)
        {
            passed = null;
            var checkedCandidate = PlaneSlicer.Audit(candidate, geometry); failure = checkedCandidate.Failure ?? "";
            if (checkedCandidate.Failure != null) return false;
            if (Math.Abs(checkedCandidate.Volume - sourceVolume) > Math.Max(sourceVolume * .0002, 1e-10))
            { failure = "Closed-solid repair changes volume beyond 0.02%."; return false; }
            passed = checkedCandidate; return true;
        }
    }

    private static bool Finite(SliceVertex v) => v.Position.Finite && v.Normal.Finite && double.IsFinite(v.U) && double.IsFinite(v.V);

    private static double SignedVolume(SliceFace[] faces)
    {
        var origin = faces[0].A.Position;
        return faces.Sum(f => CutPoint.Dot(f.A.Position - origin, CutPoint.Cross(f.B.Position - origin, f.C.Position - origin)) / 6);
    }

    // Float32 can flatten a narrow cap triangle into an edge without merging its
    // three vertices. Removing that triangle leaves a T-junction: split the longer
    // neighboring edge at its existing boundary vertices. Never fill an open hole.
    private static SliceFace[]? StitchCollapsedEdges(SliceFace[] faces, double tolerance, bool float32Conversion, CancellationToken cancellation)
    {
        // Directed uses cancel against earlier opposite ones; an edge left with one use is open.
        var points = SlicePoints.FirstSeen(faces);
        var edges = new Dictionary<long, int>(faces.Length * 3 / 2);
        for (int i = 0; i < points.Corners.Length; i += 3)
        {
            Add(points.Corners[i], points.Corners[i + 1]); Add(points.Corners[i + 1], points.Corners[i + 2]); Add(points.Corners[i + 2], points.Corners[i]);
        }
        void Add(int a, int b)
        {
            ref int opposite = ref CollectionsMarshal.GetValueRefOrNullRef(edges, (long)b << 32 | (uint)a);
            if (!Unsafe.IsNullRef(ref opposite)) opposite++;
            else CollectionsMarshal.GetValueRefOrAddDefault(edges, (long)a << 32 | (uint)b, out _)++;
        }
        var open = edges.Where(e => e.Value == 1).Select(e => (points.Points[(int)(e.Key >> 32)], points.Points[(int)e.Key])).ToArray();
        if (open.Length == 0 || open.Length > 2048) return null;
        var vertices = open.SelectMany(e => new[] { e.Item1, e.Item2 }).Distinct()
            .OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).ToArray();
        var splits = new Dictionary<(CutPoint, CutPoint), List<(double T, CutPoint P)>>();
        foreach (var (a, b) in open)
        {
            cancellation.ThrowIfCancellationRequested();
            var delta = b - a; double length2 = delta.LengthSquared;
            if (length2 < 1e-18) continue;
            foreach (var p in vertices)
            {
                if (p == a || p == b) continue;
                double t = CutPoint.Dot(p - a, delta) / length2;
                if (t <= 1e-7 || t >= 1 - 1e-7 || (p - (a + delta * t)).LengthSquared > tolerance * tolerance) continue;
                if (!splits.TryGetValue((a, b), out var list)) splits[(a, b)] = list = new();
                list.Add((t, p));
            }
        }
        if (splits.Count == 0) return null;
        var result = new List<SliceFace>(faces.Length + splits.Count * 2);
        var ends = new HashSet<CutPoint>(splits.Keys.Select(k => k.Item1));
        var perimeter = new List<SliceVertex>(6);
        foreach (var f in faces)
        {
            if ((result.Count & 255) == 0) cancellation.ThrowIfCancellationRequested();
            // Only a face that starts an edge at a split edge's start can contain it.
            if (!ends.Contains(f.A.Position) && !ends.Contains(f.B.Position) && !ends.Contains(f.C.Position)) { result.Add(f); continue; }
            perimeter.Clear();
            Edge(f.A, f.B); Edge(f.B, f.C); Edge(f.C, f.A);
            void Edge(SliceVertex a, SliceVertex b)
            {
                perimeter.Add(a);
                if (!splits.TryGetValue((a.Position, b.Position), out var points)) return;
                foreach (var (t, p) in points.OrderBy(v => v.T)) perimeter.Add(SliceVertex.Lerp(a, b, t) with { Position = p });
            }
            if (perimeter.Count == 3) { result.Add(f); continue; }
            var center = f.A.Position + ((f.B.Position - f.A.Position) + (f.C.Position - f.A.Position)) / 3;
            if (float32Conversion) center = new((float)center.X, (float)center.Y, (float)center.Z);
            var v = new SliceVertex(center,
                (f.A.Normal + f.B.Normal + f.C.Normal).Normalized, (f.A.U + f.B.U + f.C.U) / 3, (f.A.V + f.B.V + f.C.V) / 3);
            for (int i = 0; i < perimeter.Count; i++) result.Add(new(v, perimeter[i], perimeter[(i + 1) % perimeter.Count], f.Material));
        }
        return result.ToArray();
    }
}
