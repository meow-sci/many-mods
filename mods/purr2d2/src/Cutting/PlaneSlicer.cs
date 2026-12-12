using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Purr2D2.Core;

namespace Purr2D2.Cutting;

internal readonly record struct SliceVertex(CutPoint Position, CutPoint Normal, double U, double V)
{
    public static SliceVertex Lerp(SliceVertex a, SliceVertex b, double t) => new(
        a.Position + (b.Position - a.Position) * t,
        (a.Normal + (b.Normal - a.Normal) * t).Normalized,
        a.U + (b.U - a.U) * t, a.V + (b.V - a.V) * t);
}
internal readonly record struct SliceFace(SliceVertex A, SliceVertex B, SliceVertex C, int Material);
internal readonly record struct SlicePlane(CutPoint Normal, double Offset);
internal enum SliceCutKind { Metal, Wood }
internal readonly record struct SliceInertia(double XX, double YY, double ZZ, double XY, double XZ, double YZ);
internal sealed record SlicePiece(SliceFace[] Faces, double Volume, CutPoint Centroid, SliceInertia Inertia, bool PositiveSide)
{
    // In Faces order: preserves validated closed-solid provenance across float32 export.
    public SliceFace[][]? ClosedSolids { get; init; }
}
internal sealed record PlaneSliceResult(SlicePiece[] Pieces, SlicePlane EffectivePlane, double SourceVolume,
    int ContourCount, int HoleCount);

/// <summary>
/// Plane clipping of consistently wound, closed triangle solids. It never edits the source.
/// Caps use an even/odd trapezoidal subdivision, preserving holes and disconnected regions.
/// Side and cap edges share every introduced subdivision point; output must pass a welded,
/// oriented manifold audit and volume-conservation check before a result is published.
/// </summary>
internal static class PlaneSlicer
{
    // Contour complexity and cap work are independent of source triangle/solid admission.
    private const int MaximumContourVertices = 2_048;
    private const int MaximumCapCells = 30_000;

    public static bool TrySlice(IReadOnlyList<SliceFace> source, SlicePlane plane,
        out PlaneSliceResult? result, out string failure, int capMaterial = -1, SliceGeometryBudget? geometry = null)
    {
        result = null;
        geometry ??= SliceGeometryBudget.Current;
        try
        {
            result = new Operation(new PreparedSolid(SlicePoints.Span(source), geometry), plane, capMaterial, geometry).Run();
            failure = "";
            return true;
        }
        catch (SliceRejected error) { failure = error.Message; return false; }
    }

    /// <summary>
    /// A native rigid part may contain overlapping closed authored solids (rods, bolts, plates),
    /// rather than a Boolean-unioned surface. Validate each authored group, slice its closed
    /// solids independently, then retain the original aggregate rigidity on each side. Volumes
    /// are additive exactly as in the authored compound; this is deliberately not mesh union.
    /// </summary>
    public static bool TrySliceCompound(IReadOnlyList<SliceFace[]> authoredGroups, SlicePlane plane,
        out PlaneSliceResult? result, out string failure, int capMaterial = -1, CancellationToken cancellation = default,
        SliceGeometryBudget? geometry = null)
        => new Compound(authoredGroups, geometry ?? SliceGeometryBudget.Current).TrySlice(plane, out result, out failure, capMaterial, cancellation);

    /// <summary>
    /// Everything about a source compound that does not depend on the cutting plane: audits, welded
    /// positions, closed solids and their volumes. Trying another plane reuses all of it.
    /// </summary>
    internal sealed class Compound(IReadOnlyList<SliceFace[]> groups, SliceGeometryBudget geometry, IReadOnlyList<SliceAudit>? audits = null)
    {
        private sealed class Solid(SliceFace[] faces)
        {
            internal readonly SliceFace[] Faces = faces;
            private PreparedSolid? _prepared;
            // Only solids that a plane crosses need the full clipping preparation.
            internal PreparedSolid Prepare(SliceGeometryBudget geometry) => _prepared ??= new(Faces, geometry);
        }

        private bool _prepared;
        private string? _failure;
        // A problem found while collecting solids is reported only after the solids before it were cut.
        private string? _solidFailure;
        private readonly List<Solid> _solids = new();
        private readonly List<CutPoint[]> _points = new();
        private double _diagonal, _epsilon, _sourceVolume;

        internal bool TrySlice(SlicePlane plane, out PlaneSliceResult? result, out string failure, int capMaterial = -1,
            CancellationToken cancellation = default)
        {
            result = null;
            try
            {
                if (!_prepared) Prepare(cancellation);
                Require(_failure == null, _failure!);
                result = Slice(plane, capMaterial, cancellation);
                failure = ""; return true;
            }
            catch (SliceRejected error) { failure = error.Message; return false; }
        }

        private void Prepare(CancellationToken cancellation)
        {
            try
            {
                long triangleCount = groups.Sum(x => (long)x.Length);
                Require(groups.Count > 0 && triangleCount >= 4 && geometry.AllowsSource(groups.Count, triangleCount),
                    $"Compound source exceeds the geometry budget ({geometry.SourceUsage(groups.Count, triangleCount)}). {SliceGeometryBudget.SettingsHint}");
                // Audit once with each group's own topology policy. Canonical seams
                // before choosing the one common plane, including carried-through solids.
                var checkedGroups = new SliceAudit[groups.Count];
                SliceWork.For(groups.Count, audits == null ? triangleCount : 0, cancellation, i => checkedGroups[i] = audits?[i] ?? Audit(groups[i], geometry));
                var min = new CutPoint(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
                var max = new CutPoint(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
                for (int i = 0; i < checkedGroups.Length; i++)
                {
                    var audit = checkedGroups[i];
                    Require(audit.Failure == null, $"Compound input group {i} is not a valid solid: {audit.Failure}");
                    var welded = audit.Welded!;
                    var positions = welded.Positions.AsSpan(0, welded.Count);
                    foreach (var point in positions) { min = CutPoint.Min(min, point); max = CutPoint.Max(max, point); }
                    _points.Add(positions.Length == welded.Positions.Length ? welded.Positions : positions.ToArray());
                    _epsilon = Math.Max(_epsilon, audit.Epsilon);
                }
                _diagonal = (max - min).Length;
                Require(double.IsFinite(_diagonal) && _diagonal > 1e-7 && _diagonal < 1e7, "Compound bounds are outside supported precision.");
                _epsilon = Math.Max(Math.Max(1e-9, _diagonal * 1e-8), _epsilon);
                try { for (int i = 0; i < checkedGroups.Length; i++) CollectSolids(groups[i], checkedGroups[i]); }
                catch (SliceRejected error) { _solidFailure = error.Message; }
            }
            catch (SliceRejected error) { _failure = error.Message; }
            _prepared = true;
        }

        private void CollectSolids(SliceFace[] source, SliceAudit audit)
        {
            var group = Canonical(source, audit.Points!, audit.Welded!);
            var components = audit.Components;
            double minimumVolume = audit.Epsilon * audit.Epsilon * audit.Epsilon * 100;
            var volumes = new double[components.Count];
            for (int i = 0; i < volumes.Length; i++) volumes[i] = Volume(group, components[i]);
            var outer = new List<(int Shell, List<int> Cavities)>(); var cavities = new List<int>();
            for (int i = 0; i < volumes.Length; i++)
            {
                Require(Math.Abs(volumes[i]) > minimumVolume, "Compound contains a zero-volume shell.");
                if (volumes[i] > 0) outer.Add((i, [])); else cavities.Add(i);
            }
            foreach (int cavity in cavities)
            {
                int enclosing = FindEnclosing(group, components, volumes, outer, group[components[cavity][0]].A.Position);
                Require(enclosing >= 0, "Compound inward shell has no enclosing solid.");
                outer[enclosing].Cavities.Add(cavity);
            }
            foreach (var solid in outer)
            {
                Require(_solids.Count + 1 <= geometry.Solids,
                    $"Compound exceeds the closed-solid limit ({_solids.Count + 1:N0} / {geometry.Solids:N0}). {SliceGeometryBudget.SettingsHint}");
                var faces = Select(group, components, solid);
                double volume = Volume(faces);
                Require(volume > minimumVolume, "Compound solid has nonpositive material volume.");
                _sourceVolume += volume; _solids.Add(new(faces));
            }
        }

        private PlaneSliceResult Slice(SlicePlane requested, int capMaterial, CancellationToken cancellation)
        {
            var plane = StablePlane(_points, requested, _epsilon);
            var sides = new int[_solids.Count]; var crossing = new List<int>(); long crossingTriangles = 0;
            for (int i = 0; i < sides.Length; i++)
            {
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                foreach (ref readonly var face in _solids[i].Faces.AsSpan())
                {
                    double a = CutPoint.Dot(plane.Normal, face.A.Position) - plane.Offset;
                    double b = CutPoint.Dot(plane.Normal, face.B.Position) - plane.Offset;
                    double c = CutPoint.Dot(plane.Normal, face.C.Position) - plane.Offset;
                    lo = Math.Min(lo, Math.Min(a, Math.Min(b, c))); hi = Math.Max(hi, Math.Max(a, Math.Max(b, c)));
                }
                sides[i] = lo > 0 ? 1 : hi < 0 ? -1 : 0;
                if (sides[i] == 0) { crossing.Add(i); crossingTriangles += _solids[i].Faces.Length; }
            }
            var cuts = new PlaneSliceResult?[sides.Length]; var failures = new string?[sides.Length];
            int firstFailure = int.MaxValue;
            SliceWork.For(crossing.Count, crossingTriangles, cancellation, i =>
            {
                int solid = crossing[i];
                // Only the first failure in authored order is reported; later solids need no work.
                if (solid > Volatile.Read(ref firstFailure)) return;
                try { cuts[solid] = new Operation(_solids[solid].Prepare(geometry), plane, capMaterial, geometry, fixedPlane: true).Run(); }
                catch (SliceRejected error)
                {
                    failures[solid] = error.Message;
                    SliceWork.Lower(ref firstFailure, solid);
                }
            });
            var positive = new List<SliceFace[]>(); var negative = new List<SliceFace[]>();
            long positiveTriangles = 0, negativeTriangles = 0; int contours = 0, holes = 0;
            for (int i = 0; i < sides.Length; i++)
            {
                if (sides[i] != 0) Add(_solids[i].Faces, sides[i] > 0);
                else
                {
                    Require(failures[i] == null, $"Closed compound solid cannot be sliced: {failures[i]}");
                    var sliced = cuts[i]!;
                    foreach (var piece in sliced.Pieces) Add(piece.Faces, piece.PositiveSide);
                    contours += sliced.ContourCount; holes += sliced.HoleCount;
                }
                Require(positiveTriangles + negativeTriangles <= geometry.OutputTriangles,
                    $"Compound slice exceeds the output triangle budget ({positiveTriangles + negativeTriangles:N0} / {geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            }
            Require(_solidFailure == null, _solidFailure!);
            Require(contours > 0 && positiveTriangles > 0 && negativeTriangles > 0, "Plane does not cut material in this rigid compound.");
            var positiveFaces = Join(positive, positiveTriangles); var negativeFaces = Join(negative, negativeTriangles);
            var positiveProps = Measure(positiveFaces); var negativeProps = Measure(negativeFaces);
            Require(positiveProps.Volume > _sourceVolume * 1e-9 && negativeProps.Volume > _sourceVolume * 1e-9, "Compound slice creates a microscopic rigid half.");
            Require(Math.Abs(positiveProps.Volume + negativeProps.Volume - _sourceVolume) <= Math.Max(_sourceVolume * 2e-6, _epsilon * _diagonal * _diagonal * 8),
                "Compound slice failed additive volume conservation.");
            return new(new[] { new SlicePiece(positiveFaces, positiveProps.Volume, positiveProps.Centroid, positiveProps.Inertia, true) { ClosedSolids = positive.ToArray() },
                new SlicePiece(negativeFaces, negativeProps.Volume, negativeProps.Centroid, negativeProps.Inertia, false) { ClosedSolids = negative.ToArray() } },
                plane, _sourceVolume, contours, holes);

            void Add(SliceFace[] faces, bool side)
            {
                if (side) { positive.Add(faces); positiveTriangles += faces.Length; }
                else { negative.Add(faces); negativeTriangles += faces.Length; }
            }
        }
    }

    internal static SliceFace[] Join(IReadOnlyList<SliceFace[]> solids, long triangles)
    {
        if (solids.Count == 1) return solids[0];
        var all = new SliceFace[triangles]; int next = 0;
        foreach (var solid in solids) { solid.CopyTo(all, next); next += solid.Length; }
        return all;
    }

    /// <summary>The smallest outer solid around an inward shell's point, or -1.</summary>
    private static int FindEnclosing(ReadOnlySpan<SliceFace> faces, SliceComponents components, double[] volumes,
        List<(int Shell, List<int> Cavities)> solids, CutPoint point)
    {
        int enclosing = -1; double best = double.PositiveInfinity;
        for (int i = 0; i < solids.Count; i++)
        {
            if (!(volumes[solids[i].Shell] < best)) continue;
            double winding = Winding(faces, components[solids[i].Shell], point, 0);
            foreach (int cavity in solids[i].Cavities) winding = Winding(faces, components[cavity], point, winding);
            if (Math.Abs(winding) > Math.PI * 2) { enclosing = i; best = volumes[solids[i].Shell]; }
        }
        return enclosing;
    }

    /// <summary>An outer shell's faces followed by those of its cavities.</summary>
    private static SliceFace[] Select(ReadOnlySpan<SliceFace> faces, SliceComponents components, (int Shell, List<int> Cavities) solid)
    {
        int length = components[solid.Shell].Length;
        foreach (int cavity in solid.Cavities) length += components[cavity].Length;
        var selected = new SliceFace[length]; int next = 0;
        foreach (int face in components[solid.Shell]) selected[next++] = faces[face];
        foreach (int cavity in solid.Cavities) foreach (int face in components[cavity]) selected[next++] = faces[face];
        return selected;
    }

    /// <summary>Revalidate generated/float-quantized geometry before exposing it to native physics.</summary>
    public static bool TryAudit(IReadOnlyList<SliceFace> faces, out string failure, SliceGeometryBudget? geometry = null)
        => TryAudit(faces, out _, out failure, geometry);
    public static bool TryAuditCompound(IReadOnlyList<SliceFace[]> solids, out double volume, out string failure,
        SliceGeometryBudget? geometry = null)
        => TryAuditCompound(solids, out volume, out _, out failure, geometry);

    internal static bool TryAuditCompound(IReadOnlyList<SliceFace[]> solids, out double volume, out int solidCount,
        out string failure, SliceGeometryBudget? geometry = null, IReadOnlyList<SliceAudit>? audits = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        volume = 0; solidCount = 0;
        long triangles = solids.Sum(s => (long)s.Length);
        if (solids.Count == 0 || solids.Count > geometry.Solids || triangles > geometry.OutputTriangles)
        { failure = $"Generated closed-solid compound exceeds the audit budget ({solids.Count:N0} / {geometry.Solids:N0} solids; {triangles:N0} / {geometry.OutputTriangles:N0} output triangles). {SliceGeometryBudget.SettingsHint}"; return false; }
        for (int i = 0; i < solids.Count; i++)
        {
            var audit = audits?[i] ?? Audit(solids[i], geometry);
            if (audit.Failure != null) { failure = audit.Failure; return false; }
            solidCount += audit.SolidCount;
            if (solidCount > geometry.Solids)
            { failure = $"Generated compound exceeds the closed-solid limit ({solidCount:N0} / {geometry.Solids:N0}). {SliceGeometryBudget.SettingsHint}"; return false; }
            volume += audit.Volume;
        }
        failure = ""; return double.IsFinite(volume) && volume > 0;
    }
    public static bool TryAudit(IReadOnlyList<SliceFace> faces, out double volume, out string failure, SliceGeometryBudget? geometry = null)
        => TryAuditSolids(faces, out volume, out _, out failure, geometry);

    internal static bool TryAuditSolids(IReadOnlyList<SliceFace> faces, out double volume, out int solidCount, out string failure,
        SliceGeometryBudget? geometry = null)
    {
        var audit = Audit(faces, geometry ?? SliceGeometryBudget.Current);
        volume = audit.Volume; solidCount = audit.SolidCount; failure = audit.Failure ?? "";
        return audit.Failure == null;
    }

    /// <summary>One audit's verdict with the welded topology it established, for callers that go on to use it.</summary>
    internal sealed class SliceAudit
    {
        internal string? Failure { get; init; }
        internal double Volume { get; init; }
        internal int SolidCount { get; init; }
        internal double Epsilon { get; init; }
        internal SlicePoints? Points { get; init; }
        internal SliceWeldedPoints? Welded { get; init; }
        internal SliceComponents Components { get; init; }
    }

    internal static SliceAudit Audit(IReadOnlyList<SliceFace> source, SliceGeometryBudget geometry)
    {
        int solidCount = 0;
        try
        {
            var faces = SlicePoints.Span(source);
            Require(faces.Length >= 4 && faces.Length <= geometry.OutputTriangles,
                $"Generated mesh triangle count is outside the audit budget ({faces.Length:N0} / {geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            double diagonal = MeasureDiagonal(faces, "Generated mesh has nonfinite attributes.");
            Require(double.IsFinite(diagonal) && diagonal > 1e-7 && diagonal < 1e7, "Generated bounds are degenerate or outside supported precision.");
            var points = SlicePoints.Sorted(faces);
            double epsilon = TopologyTolerance(points);
            foreach (ref readonly var face in faces)
                Require(CutPoint.Cross(face.B.Position - face.A.Position, face.C.Position - face.A.Position).Length > epsilon * epsilon,
                    "Generated mesh contains degenerate triangles.");
            var welded = Weld(points, epsilon);
            var components = Components(faces, WeldedCorners(points, welded), welded, epsilon);
            var properties = Measure(faces);
            Require(properties.Volume > epsilon * epsilon * epsilon * 100, "Generated mesh has nonpositive solid volume.");
            Require(properties.Inertia.XX > 0 && properties.Inertia.YY > 0 && properties.Inertia.ZZ > 0
                && double.IsFinite(properties.Inertia.XX + properties.Inertia.YY + properties.Inertia.ZZ), "Generated mesh has invalid inertia.");
            var volumes = new double[components.Count];
            for (int i = 0; i < volumes.Length; i++) volumes[i] = Volume(faces, components[i]);
            foreach (double shell in volumes) if (shell > 0) solidCount++;
            Require(solidCount <= geometry.Solids,
                $"Generated mesh exceeds the closed-solid limit ({solidCount:N0} / {geometry.Solids:N0}). {SliceGeometryBudget.SettingsHint}");
            for (int i = 0; i < volumes.Length; i++)
            {
                Require(Math.Abs(volumes[i]) > epsilon * epsilon * epsilon * 100, "Generated mesh has a zero-volume shell.");
                if (volumes[i] >= 0) continue;
                bool enclosed = false; var point = faces[components[i][0]].A.Position;
                for (int j = 0; j < volumes.Length && !enclosed; j++)
                    enclosed = volumes[j] > 0 && Math.Abs(Winding(faces, components[j], point, 0)) > Math.PI * 2;
                Require(enclosed, "Generated inward shell has no enclosing solid.");
            }
            return new() { Volume = properties.Volume, SolidCount = solidCount, Epsilon = epsilon, Points = points, Welded = welded, Components = components };
        }
        catch (SliceRejected error) { return new() { Failure = error.Message, SolidCount = solidCount }; }
    }

    private static double MeasureDiagonal(ReadOnlySpan<SliceFace> faces, string nonfinite)
    {
        var min = new CutPoint(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new CutPoint(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        foreach (ref readonly var face in faces)
        {
            Require(Finite(face.A) && Finite(face.B) && Finite(face.C), nonfinite);
            min = CutPoint.Min(CutPoint.Min(min, face.A.Position), CutPoint.Min(face.B.Position, face.C.Position));
            max = CutPoint.Max(CutPoint.Max(max, face.A.Position), CutPoint.Max(face.B.Position, face.C.Position));
        }
        return (max - min).Length;
        static bool Finite(in SliceVertex v) => v.Position.Finite && v.Normal.Finite && double.IsFinite(v.U) && double.IsFinite(v.V);
    }

    internal static double TopologyTolerance(IReadOnlyList<SliceFace> faces) => TopologyTolerance(SlicePoints.Sorted(SlicePoints.Span(faces)));

    internal static double TopologyTolerance(SlicePoints sorted)
    {
        // Radius around the vertex mean is invariant under rotation. Unique,
        // sorted points also remove tessellation weighting and face-order drift.
        var points = sorted.Points.AsSpan(0, sorted.Count);
        if (points.Length == 0) return 1e-9;
        var origin = points[0]; var sum = default(CutPoint);
        foreach (var point in points) sum += point - origin;
        var center = origin + sum / points.Length;
        double radius = 0;
        foreach (var point in points) radius = Math.Max(radius, (point - center).Length);
        return Math.Max(1e-9, radius * 2e-8);
    }

    /// <summary>Give accepted epsilon-welded seams one exact position before further subdivision.</summary>
    internal static SliceFace[] CanonicalPositions(IReadOnlyList<SliceFace> faces) => CanonicalPositions(faces, out _);

    /// <summary>Also measures the topology tolerance of the returned faces.</summary>
    internal static SliceFace[] CanonicalPositions(IReadOnlyList<SliceFace> faces, out double epsilon)
    {
        var source = faces as SliceFace[] ?? faces.ToArray();
        var points = SlicePoints.Sorted(source);
        epsilon = TopologyTolerance(points);
        var canonical = Canonical(source, points, Weld(points, epsilon));
        if (!ReferenceEquals(canonical, source)) epsilon = TopologyTolerance(canonical);
        return canonical;
    }

    /// <summary>The same array when welding changes no position; otherwise a copy.</summary>
    internal static SliceFace[] Canonical(SliceFace[] faces, SlicePoints points, SliceWeldedPoints welded)
    {
        if (welded.Ids == null && points.BitExact) return faces;
        var result = new SliceFace[faces.Length];
        for (int i = 0, c = 0; i < faces.Length; i++, c += 3)
        {
            ref readonly var f = ref faces[i];
            result[i] = new(f.A with { Position = welded.Positions[welded.Id(points.Corners[c])] },
                f.B with { Position = welded.Positions[welded.Id(points.Corners[c + 1])] },
                f.C with { Position = welded.Positions[welded.Id(points.Corners[c + 2])] }, f.Material);
        }
        return result;
    }

    private static SliceWeldedPoints Weld(SlicePoints points, double epsilon)
    {
        foreach (var p in points.Points.AsSpan(0, points.Count))
        {
            Require(p.Finite, "Mesh has nonfinite positions.");
            Require(Math.Abs(Math.Floor(p.X / epsilon)) < long.MaxValue - 2.0 && Math.Abs(Math.Floor(p.Y / epsilon)) < long.MaxValue - 2.0
                && Math.Abs(Math.Floor(p.Z / epsilon)) < long.MaxValue - 2.0, "Mesh coordinates exceed welding precision.");
        }
        return new(points, epsilon);
    }

    private static int[] WeldedCorners(SlicePoints points, SliceWeldedPoints welded)
    {
        if (welded.Ids == null) return points.Corners;
        var corners = new int[points.Corners.Length];
        for (int i = 0; i < corners.Length; i++) corners[i] = welded.Ids[points.Corners[i]];
        return corners;
    }

    private sealed class SliceRejected(string message) : Exception(message);
    private static void Require(bool condition, string message) { if (!condition) throw new SliceRejected(message); }
    // These checks run per triangle and per point. Format their diagnostics only for an actual refusal.
    private static void Require(bool condition, [InterpolatedStringHandlerArgument(nameof(condition))] ref RefusalMessage message)
    { if (!condition) throw new SliceRejected(message.Text()); }

    [InterpolatedStringHandler]
    private ref struct RefusalMessage
    {
        private DefaultInterpolatedStringHandler _text;
        public RefusalMessage(int literalLength, int formattedCount, bool condition, out bool enabled)
        { enabled = !condition; _text = enabled ? new(literalLength, formattedCount) : default; }
        public void AppendLiteral(string value) => _text.AppendLiteral(value);
        public void AppendFormatted<T>(T value) => _text.AppendFormatted(value);
        public void AppendFormatted<T>(T value, string? format) => _text.AppendFormatted(value, format);
        internal string Text() => _text.ToStringAndClear();
    }

    private readonly record struct ClipVertex(SliceVertex Vertex, int CutId);
    private readonly record struct Point2(double X, double Y)
    {
        public static Point2 operator -(Point2 a, Point2 b) => new(a.X - b.X, a.Y - b.Y);
        public static double Cross(Point2 a, Point2 b) => a.X * b.Y - a.Y * b.X;
    }
    private readonly record struct ContourEdge(int A, int B);

    /// <summary>One source solid, welded and audited. Independent of the plane, so every attempt shares it.</summary>
    private sealed class PreparedSolid
    {
        internal readonly SliceFace[] Faces;
        internal readonly int[] Corners;
        internal readonly CutPoint[] Positions;
        internal readonly int PositionCount;
        internal readonly double Epsilon, Diagonal, Volume;

        internal PreparedSolid(ReadOnlySpan<SliceFace> input, SliceGeometryBudget geometry)
        {
            Require(input.Length >= 4 && input.Length <= geometry.SourceTriangles,
                $"Source triangle count is outside the slicing budget ({input.Length:N0} / {geometry.SourceTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            Diagonal = MeasureDiagonal(input, "Source has nonfinite attributes.");
            Require(double.IsFinite(Diagonal) && Diagonal > 1e-7 && Diagonal < 1e7, "Source bounds are degenerate or outside supported precision.");
            var points = SlicePoints.Sorted(input);
            Epsilon = TopologyTolerance(points);
            var welded = Weld(points, Epsilon);
            Corners = WeldedCorners(points, welded); Positions = welded.Positions; PositionCount = welded.Count;
            Faces = new SliceFace[input.Length];
            for (int i = 0, corner = 0; i < input.Length; i++, corner += 3)
            {
                int a = Corners[corner], b = Corners[corner + 1], c = Corners[corner + 2];
                Require(a != b && b != c && a != c, "Source has collapsed triangles after seam welding.");
                var normal = CutPoint.Cross(Positions[b] - Positions[a], Positions[c] - Positions[a]);
                Require(normal.Length > Epsilon * Epsilon, "Source has a degenerate triangle.");
                ref readonly var face = ref input[i];
                Faces[i] = new(Canonical(face.A, a, normal), Canonical(face.B, b, normal), Canonical(face.C, c, normal), face.Material);
            }
            SliceComponents components;
            try { components = Components(Faces, Corners, welded, Epsilon); }
            catch (SliceRejected error) { throw new SliceRejected("Canonical source: " + error.Message); }
            int solidCount = 0;
            for (int i = 0; i < components.Count; i++) if (PlaneSlicer.Volume(Faces, components[i]) > 0) solidCount++;
            Require(solidCount <= geometry.Solids,
                $"Source exceeds the closed-solid limit ({solidCount:N0} / {geometry.Solids:N0}). {SliceGeometryBudget.SettingsHint}");
            Volume = PlaneSlicer.Volume(Faces);
            Require(Volume > Epsilon * Epsilon * Epsilon * 100, "Source has nonpositive signed solid volume; check winding.");

            SliceVertex Canonical(in SliceVertex vertex, int id, CutPoint fallback) => new(Positions[id],
                vertex.Normal.Length > 1e-12 ? vertex.Normal.Normalized : fallback.Normalized, vertex.U, vertex.V);
        }
    }

    private sealed class Operation
    {
        private readonly PreparedSolid _source;
        private readonly SlicePlane _requested;
        private readonly int _capMaterial;
        private readonly bool _fixedPlane;
        private readonly SliceGeometryBudget _geometry;
        private readonly double _epsilon;
        private readonly Dictionary<long, int> _intersectionByEdge = new();
        private readonly List<CutPoint> _cutPoints = new();
        private readonly List<Point2> _projected = new();
        private readonly List<ContourEdge> _contourEdges = new();
        private readonly Dictionary<long, int> _contourEdgeIds = new();
        // Each side in source order: an untouched source face, or ~index of a clipped polygon.
        private readonly List<int> _positive = new(), _negative = new();
        private readonly List<(ClipVertex[] Vertices, int Material)> _polygons = new();
        private readonly List<int[]> _loops = new();
        private readonly List<double> _levels = new();
        private int[] _pointLevel = [];
        // Contour edge e is subdivided at _edgeLevels[e] levels from _edgeFirst[e]; its points start at _edgeStart[e].
        private int[] _edgeFirst = [], _edgeLevels = [], _edgeStart = [];
        private CutPoint[] _edgePoints = [];
        private (double U, CutPoint Position)[][] _levelPoints = [];
        private CutPoint _u, _v;
        private SlicePlane _plane;

        public Operation(PreparedSolid source, SlicePlane plane, int capMaterial, SliceGeometryBudget geometry, bool fixedPlane = false)
        { _source = source; _requested = plane; _capMaterial = capMaterial; _geometry = geometry; _fixedPlane = fixedPlane; _epsilon = source.Epsilon; }

        public PlaneSliceResult Run()
        {
            Require(_requested.Normal.Finite && _requested.Normal.Length > 1e-12 && double.IsFinite(_requested.Offset), "Slice plane is invalid.");
            ChoosePlane();
            Clip();
            Require(_contourEdges.Count >= 3 && _positive.Count > 0 && _negative.Count > 0, "Plane does not divide the solid.");
            Require(_cutPoints.Count <= MaximumContourVertices, "Cut contour exceeds the runtime budget.");
            BuildContours();
            int holes = CheckContours();
            BuildLevels();
            var positiveFaces = EmitSides(_positive);
            var negativeFaces = EmitSides(_negative);
            AddCaps(positiveFaces, negativeFaces);
            Require(positiveFaces.Count + negativeFaces.Count <= _geometry.OutputTriangles,
                $"Sliced geometry exceeds the output budget ({positiveFaces.Count + negativeFaces.Count:N0} / {_geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            SliceComponents positiveComponents, negativeComponents;
            try { positiveComponents = Components(SlicePoints.Span(positiveFaces), _epsilon); negativeComponents = Components(SlicePoints.Span(negativeFaces), _epsilon); }
            catch (SliceRejected error) { throw new SliceRejected("Clipped output: " + error.Message); }
            var pieces = new List<SlicePiece>();
            AddPieces(SlicePoints.Span(positiveFaces), positiveComponents, true, pieces);
            AddPieces(SlicePoints.Span(negativeFaces), negativeComponents, false, pieces);
            double totalVolume = pieces.Sum(x => x.Volume);
            Require(Math.Abs(totalVolume - _source.Volume) <= Math.Max(_source.Volume * 2e-6, _epsilon * _source.Diagonal * _source.Diagonal * 8),
                "Slicing failed volume conservation; source remains unchanged.");
            return new(pieces.ToArray(), _plane, _source.Volume, _loops.Count, holes);
        }

        private void AddPieces(ReadOnlySpan<SliceFace> faces, SliceComponents components, bool positive, List<SlicePiece> pieces)
        {
            Require(components.Count <= 64, "Slice creates too many separate boundary components.");
            var volumes = new double[components.Count];
            for (int i = 0; i < volumes.Length; i++) volumes[i] = Volume(faces, components[i]);
            var solids = new List<(int Shell, List<int> Cavities)>(); var cavities = new List<int>();
            for (int i = 0; i < volumes.Length; i++)
            {
                Require(Math.Abs(volumes[i]) > _source.Volume * 1e-9, "Slice creates a microscopic boundary component.");
                if (volumes[i] > 0) solids.Add((i, [])); else cavities.Add(i);
            }
            // A sealed internal cavity has its own inward-wound boundary component, but
            // belongs to the surrounding solid rather than becoming negative-mass debris.
            foreach (int cavity in cavities)
            {
                int parent = FindEnclosing(faces, components, volumes, solids, faces[components[cavity][0]].A.Position);
                Require(parent >= 0, "Inward boundary has no enclosing solid; source winding is ambiguous.");
                solids[parent].Cavities.Add(cavity);
            }
            foreach (var solid in solids)
            {
                var selected = Select(faces, components, solid);
                var properties = Measure(selected);
                Require(properties.Volume > _source.Volume * 1e-9, "Slice creates a zero-volume or microscopic component.");
                Require(properties.Inertia.XX > 0 && properties.Inertia.YY > 0 && properties.Inertia.ZZ > 0,
                    "Slice creates invalid component inertia.");
                pieces.Add(new(selected, properties.Volume, properties.Centroid, properties.Inertia, positive) { ClosedSolids = new[] { selected } });
            }
        }

        private void ChoosePlane()
        {
            _plane = _fixedPlane ? _requested : StablePlane([_source.Positions.AsSpan(0, _source.PositionCount).ToArray()], _requested, _epsilon);
            var normal = _plane.Normal;
            var reference = Math.Abs(normal.X) < .8 ? new CutPoint(1, 0, 0) : new CutPoint(0, 1, 0);
            _u = CutPoint.Cross(reference, normal).Normalized;
            _v = CutPoint.Cross(normal, _u).Normalized;
        }

        private static long EdgeKey(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;

        private void Clip()
        {
            var distance = new double[_source.PositionCount];
            for (int i = 0; i < distance.Length; i++) distance[i] = CutPoint.Dot(_plane.Normal, _source.Positions[i]) - _plane.Offset;
            var corners = _source.Corners;
            var polygon = new List<ClipVertex>(4); var cutIds = new List<int>(2);
            for (int face = 0; face < _source.Faces.Length; face++)
            {
                double a = distance[corners[face * 3]], b = distance[corners[face * 3 + 1]], c = distance[corners[face * 3 + 2]];
                if (!(a > 0 || b > 0 || c > 0)) { _negative.Add(face); continue; }
                if (!(a < 0 || b < 0 || c < 0)) { _positive.Add(face); continue; }
                cutIds.Clear();
                ClipSide(face, true, polygon, cutIds, distance); _positive.Add(~_polygons.Count);
                _polygons.Add((polygon.ToArray(), _source.Faces[face].Material));
                ClipSide(face, false, polygon, cutIds, distance); _negative.Add(~_polygons.Count);
                _polygons.Add((polygon.ToArray(), _source.Faces[face].Material));
                Require(cutIds.Count == 2 && cutIds[0] != cutIds[1], "Ambiguous triangle-plane intersection.");
                Require(_contourEdgeIds.TryAdd(EdgeKey(cutIds[0], cutIds[1]), _contourEdges.Count), "Overlapping cut contours from duplicate surfaces.");
                _contourEdges.Add(new(cutIds[0], cutIds[1]));
            }
        }

        private void ClipSide(int face, bool positive, List<ClipVertex> output, List<int> cutIds, double[] distance)
        {
            output.Clear();
            ref readonly var source = ref _source.Faces[face];
            for (int i = 0; i < 3; i++)
            {
                int next = (i + 1) % 3;
                int from = _source.Corners[face * 3 + i], to = _source.Corners[face * 3 + next];
                double d = distance[from], e = distance[to];
                bool inside = positive ? d > 0 : d < 0;
                bool nextInside = positive ? e > 0 : e < 0;
                var current = i == 0 ? source.A : i == 1 ? source.B : source.C;
                if (inside) output.Add(new(current, -1));
                if (inside == nextInside) continue;
                var vertex = SliceVertex.Lerp(current, next == 0 ? source.A : next == 1 ? source.B : source.C, d / (d - e));
                long edge = EdgeKey(from, to);
                if (!_intersectionByEdge.TryGetValue(edge, out int id))
                {
                    id = _cutPoints.Count;
                    var point = vertex.Position - _plane.Normal * (CutPoint.Dot(_plane.Normal, vertex.Position) - _plane.Offset);
                    _intersectionByEdge.Add(edge, id); _cutPoints.Add(point);
                    _projected.Add(new(CutPoint.Dot(point, _u), CutPoint.Dot(point, _v)));
                }
                output.Add(new(vertex with { Position = _cutPoints[id] }, id));
                if (positive) cutIds.Add(id);
            }
        }

        private void BuildContours()
        {
            int count = _cutPoints.Count; var adjacent = new int[count * 2]; var degree = new int[count];
            foreach (var edge in _contourEdges) { Link(edge.A, edge.B); Link(edge.B, edge.A); }
            foreach (int links in degree) Require(links == 2, "Cut contour is open, touching, or nonmanifold.");
            var visited = new bool[count]; var loop = new List<int>();
            for (int seed = 0; seed < count; seed++)
            {
                if (visited[seed]) continue;
                loop.Clear(); int previous = -1, current = seed;
                do
                {
                    Require(!visited[current], "Cut contours intersect at a welded vertex.");
                    visited[current] = true; loop.Add(current);
                    int chosen = adjacent[current * 2] == previous ? adjacent[current * 2 + 1] : adjacent[current * 2];
                    previous = current; current = chosen;
                } while (current != seed);
                Require(loop.Count >= 3, "Cut contour is degenerate."); _loops.Add(loop.ToArray());
            }
            void Link(int from, int to) { if (degree[from] < 2) adjacent[from * 2 + degree[from]] = to; degree[from]++; }
        }

        private int CheckContours()
        {
            // Sweep along U: only edges whose U ranges meet can touch. The exact test is symmetric.
            int count = _contourEdges.Count;
            var low = new double[count]; var order = new int[count];
            for (int i = 0; i < count; i++)
            { low[i] = Math.Min(_projected[_contourEdges[i].A].X, _projected[_contourEdges[i].B].X); order[i] = i; }
            Array.Sort(low, order);
            for (int i = 0; i < count; i++)
            {
                var a = _contourEdges[order[i]]; var a0 = _projected[a.A]; var a1 = _projected[a.B];
                double high = Math.Max(a0.X, a1.X), bottom = Math.Min(a0.Y, a1.Y), top = Math.Max(a0.Y, a1.Y);
                for (int j = i + 1; j < count && !(high < low[j] - _epsilon); j++)
                {
                    var b = _contourEdges[order[j]]; var b0 = _projected[b.A]; var b1 = _projected[b.B];
                    if (top < Math.Min(b0.Y, b1.Y) - _epsilon || Math.Max(b0.Y, b1.Y) < bottom - _epsilon) continue;
                    if (a.A == b.A || a.A == b.B || a.B == b.A || a.B == b.B) continue;
                    Require(!SegmentsTouch(a0, a1, b0, b1, _epsilon),
                        "Projected cut contours cross or touch; source may self-intersect.");
                }
            }
            int holes = 0;
            foreach (var loop in _loops)
            {
                var point = _projected[loop[0]]; int nesting = 0;
                foreach (var other in _loops) if (!ReferenceEquals(other, loop) && Contains(other, point)) nesting++;
                if (nesting % 2 == 1) holes++;
            }
            return holes;
        }

        private bool Contains(int[] loop, Point2 p)
        {
            bool inside = false;
            for (int i = 0, j = loop.Length - 1; i < loop.Length; j = i++)
            {
                var a = _projected[loop[i]]; var b = _projected[loop[j]];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        private void BuildLevels()
        {
            var heights = new double[_projected.Count];
            for (int i = 0; i < heights.Length; i++) heights[i] = _projected[i].Y;
            Array.Sort(heights);
            foreach (double y in heights)
                if (_levels.Count == 0 || y - _levels[^1] > _epsilon) _levels.Add(y);
            Require(_levels.Count >= 2, "Cut contour has no planar area.");
            // Native float meshes have almost-equal symmetry coordinates. Canonicalize actual
            // contour heights as well as levels, avoiding tiny edges inside merged slabs.
            _pointLevel = new int[_projected.Count];
            for (int i = 0; i < _projected.Count; i++)
            {
                double y = _projected[i].Y;
                int level = _levels.BinarySearch(y);
                if (level < 0) level = Math.Max(0, ~level - 1);
                double snapped = _levels[level];
                Require(Math.Abs(snapped - y) <= _epsilon * 1.000001, "Contour level canonicalization exceeded tolerance.");
                _cutPoints[i] += _v * (snapped - y);
                _projected[i] = _projected[i] with { Y = snapped };
                _pointLevel[i] = level;
            }
            CheckContours();
            // A contour edge meets one contiguous range of levels. Walking those ranges in edge order
            // visits the same level/edge pairs as testing every edge against every level.
            int edges = _contourEdges.Count, total = 0;
            _edgeFirst = new int[edges]; _edgeLevels = new int[edges]; _edgeStart = new int[edges];
            var flatLevels = new int[edges]; var levelSizes = new int[_levels.Count];
            for (int i = 0; i < edges; i++)
            {
                var edge = _contourEdges[i]; var a = _projected[edge.A]; var b = _projected[edge.B];
                double low = Math.Min(a.Y, b.Y) - _epsilon, high = Math.Max(a.Y, b.Y) + _epsilon;
                int first = Math.Min(_pointLevel[edge.A], _pointLevel[edge.B]), last = Math.Max(_pointLevel[edge.A], _pointLevel[edge.B]);
                while (first > 0 && !(_levels[first - 1] < low)) first--;
                while (last + 1 < _levels.Count && !(_levels[last + 1] > high)) last++;
                // Flat edges contribute their ends to the cap rows, but are never subdivided.
                bool flat = Math.Abs(a.Y - b.Y) <= _epsilon;
                for (int level = first; level <= last; level++) levelSizes[level] += flat ? 2 : 1;
                _edgeFirst[i] = first; _edgeStart[i] = total;
                if (flat) flatLevels[i] = last - first + 1;
                else { _edgeLevels[i] = last - first + 1; total += last - first + 1; }
                Require(total <= 100_000, "Shared cap subdivision exceeds the runtime budget.");
            }
            _edgePoints = new CutPoint[total];
            _levelPoints = new (double, CutPoint)[_levels.Count][];
            for (int level = 0; level < levelSizes.Length; level++) _levelPoints[level] = new (double, CutPoint)[levelSizes[level]];
            Array.Clear(levelSizes);
            for (int i = 0; i < edges; i++)
            {
                var edge = _contourEdges[i]; var a = _projected[edge.A]; var b = _projected[edge.B];
                var from = _cutPoints[edge.A]; var to = _cutPoints[edge.B];
                for (int k = 0; k < flatLevels[i]; k++) { Place(_edgeFirst[i] + k, from); Place(_edgeFirst[i] + k, to); }
                for (int k = 0; k < _edgeLevels[i]; k++)
                {
                    int level = _edgeFirst[i] + k;
                    double t = Math.Clamp((_levels[level] - a.Y) / (b.Y - a.Y), 0, 1);
                    var point = from + (to - from) * t;
                    if (t < 1e-12) point = from;
                    else if (t > 1 - 1e-12) point = to;
                    Place(level, point); _edgePoints[_edgeStart[i] + k] = point;
                }
            }
            for (int level = 0; level < _levelPoints.Length; level++)
            {
                var points = _levelPoints[level];
                points.AsSpan().Sort((a, b) => a.U.CompareTo(b.U));
                int unique = 0;
                foreach (var point in points)
                    if (unique == 0 || (point.Position - points[unique - 1].Position).Length > _epsilon) points[unique++] = point;
                _levelPoints[level] = points.AsSpan(0, unique).ToArray();
            }
            void Place(int level, CutPoint point) => _levelPoints[level][levelSizes[level]++] = (CutPoint.Dot(point, _u), point);
        }

        private List<SliceFace> EmitSides(List<int> side)
        {
            var output = new List<SliceFace>(side.Count + side.Count / 4 + 64);
            var refined = new List<SliceVertex>(); var inserted = new List<(double T, CutPoint Position)>();
            foreach (int index in side)
            {
                if (index >= 0)
                {
                    ref readonly var face = ref _source.Faces[index];
                    if (CutPoint.Cross(face.B.Position - face.A.Position, face.C.Position - face.A.Position).Length > _epsilon * _epsilon)
                        output.Add(face);
                }
                else
                {
                    var (vertices, material) = _polygons[~index];
                    refined.Clear();
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        var a = vertices[i]; var b = vertices[(i + 1) % vertices.Length];
                        if (a.CutId >= 0) a = a with { Vertex = a.Vertex with { Position = _cutPoints[a.CutId] } };
                        if (b.CutId >= 0) b = b with { Vertex = b.Vertex with { Position = _cutPoints[b.CutId] } };
                        refined.Add(a.Vertex);
                        if (a.CutId < 0 || b.CutId < 0) continue;
                        int edge = _contourEdgeIds[EdgeKey(a.CutId, b.CutId)];
                        var pa = _projected[a.CutId]; var pb = _projected[b.CutId];
                        if (Math.Abs(pa.Y - pb.Y) <= _epsilon) continue;
                        inserted.Clear();
                        double margin = _epsilon / (b.Vertex.Position - a.Vertex.Position).Length;
                        for (int k = 0; k < _edgeLevels[edge]; k++)
                        {
                            double t = (_levels[_edgeFirst[edge] + k] - pa.Y) / (pb.Y - pa.Y);
                            if (t > margin && t < 1 - margin) inserted.Add((t, _edgePoints[_edgeStart[edge] + k]));
                        }
                        // Levels ascend, so T runs one way: forward, or backward along a falling edge.
                        if (pb.Y < pa.Y) inserted.Reverse();
                        foreach (var item in inserted)
                            refined.Add(SliceVertex.Lerp(a.Vertex, b.Vertex, item.T) with { Position = item.Position });
                    }
                    Fan(refined, material, output);
                }
                Require(output.Count <= _geometry.OutputTriangles,
                    $"Side subdivision exceeds the output budget ({output.Count:N0} / {_geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
            }
            return output;
        }

        private void AddCaps(List<SliceFace> positive, List<SliceFace> negative)
        {
            int cells = 0, slabs = _levels.Count - 1;
            // Contour edges by the slabs between their end levels, each slab in edge order.
            var starts = new int[slabs + 1];
            for (int i = 0; i < _contourEdges.Count; i++) { var (low, high) = Slabs(i); for (int s = low; s < high; s++) starts[s + 1]++; }
            for (int s = 0; s < slabs; s++) starts[s + 1] += starts[s];
            var bySlab = new int[starts[slabs]]; var filled = new int[slabs];
            for (int i = 0; i < _contourEdges.Count; i++) { var (low, high) = Slabs(i); for (int s = low; s < high; s++) bySlab[starts[s] + filled[s]++] = i; }
            var active = new List<(int Edge, double X)>(); var points = new List<CutPoint>(); var row = new List<CutPoint>();
            var minus = new List<SliceVertex>(); var plus = new List<SliceVertex>();
            for (int slab = 0; slab < slabs; slab++)
            {
                double midpoint = (_levels[slab] + _levels[slab + 1]) * .5;
                active.Clear();
                for (int i = starts[slab]; i < starts[slab + 1]; i++)
                {
                    var edge = _contourEdges[bySlab[i]]; var a = _projected[edge.A]; var b = _projected[edge.B];
                    if (!(midpoint > Math.Min(a.Y, b.Y) && midpoint < Math.Max(a.Y, b.Y))) continue;
                    double t = (midpoint - a.Y) / (b.Y - a.Y);
                    active.Add((bySlab[i], a.X + (b.X - a.X) * t));
                }
                active.Sort((a, b) => a.X.CompareTo(b.X));
                Require(active.Count % 2 == 0, "Odd contour crossing count in cap slab.");
                for (int i = 0; i < active.Count; i += 2)
                {
                    Require(++cells <= MaximumCapCells, "Cap decomposition exceeds the runtime budget.");
                    Require(active[i + 1].X - active[i].X > _epsilon, "Cap slab collapses between touching contours.");
                    var leftLow = At(active[i].Edge, slab); var leftHigh = At(active[i].Edge, slab + 1);
                    var rightLow = At(active[i + 1].Edge, slab); var rightHigh = At(active[i + 1].Edge, slab + 1);
                    points.Clear();
                    AddRow(slab, leftLow, rightLow, false);
                    AddRow(slab + 1, leftHigh, rightHigh, true);
                    RemoveDuplicates(points);
                    Require(points.Count >= 3, "Cap cell has no area.");
                    minus.Clear(); plus.Clear();
                    foreach (var p in points) minus.Add(new(p, _plane.Normal, CutPoint.Dot(p, _u), CutPoint.Dot(p, _v)));
                    Fan(minus, _capMaterial, negative);
                    for (int k = minus.Count - 1; k >= 0; k--) plus.Add(minus[k] with { Normal = _plane.Normal * -1 });
                    Fan(plus, _capMaterial, positive);
                    Require(positive.Count + negative.Count <= _geometry.OutputTriangles,
                        $"Cap triangulation exceeds the output budget ({positive.Count + negative.Count:N0} / {_geometry.OutputTriangles:N0}). {SliceGeometryBudget.SettingsHint}");
                }
            }
            (int Low, int High) Slabs(int edge)
            {
                int a = _pointLevel[_contourEdges[edge].A], b = _pointLevel[_contourEdges[edge].B];
                return a < b ? (a, b) : (b, a);
            }
            CutPoint At(int edge, int level)
            {
                int index = level - _edgeFirst[edge];
                Require((uint)index < (uint)_edgeLevels[edge], "Missing shared cap boundary vertex.");
                return _edgePoints[_edgeStart[edge] + index];
            }
            void AddRow(int level, CutPoint left, CutPoint right, bool reverse)
            {
                double lo = CutPoint.Dot(left, _u) + _epsilon, hi = CutPoint.Dot(right, _u) - _epsilon;
                row.Clear(); row.Add(left);
                var candidates = _levelPoints[level];
                int from = 0, to = candidates.Length;
                while (from < to) { int middle = (from + to) >> 1; if (candidates[middle].U > lo) to = middle; else from = middle + 1; }
                for (; from < candidates.Length && candidates[from].U < hi; from++) row.Add(candidates[from].Position);
                row.Add(right);
                if (reverse) row.Reverse();
                points.AddRange(row);
            }
        }

        private void RemoveDuplicates(List<CutPoint> points)
        {
            for (int i = points.Count - 1; i > 0; i--) if ((points[i] - points[i - 1]).Length <= _epsilon) points.RemoveAt(i);
            if (points.Count > 1 && (points[0] - points[^1]).Length <= _epsilon) points.RemoveAt(points.Count - 1);
        }

        private void Fan(List<SliceVertex> polygon, int material, List<SliceFace> destination)
        {
            // Most source triangles do not intersect this cut. Reusing them avoids
            // tripling every untouched surface at each generation of wreckage slicing.
            if (polygon.Count == 3)
            {
                if (CutPoint.Cross(polygon[1].Position - polygon[0].Position, polygon[2].Position - polygon[0].Position).Length > _epsilon * _epsilon)
                    destination.Add(new(polygon[0], polygon[1], polygon[2], material));
                return;
            }
            var position = default(CutPoint); var normal = default(CutPoint); double u = 0, v = 0;
            foreach (var point in polygon) { position += point.Position; normal += point.Normal; u += point.U; v += point.V; }
            var center = new SliceVertex(position / polygon.Count, normal.Normalized, u / polygon.Count, v / polygon.Count);
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i]; var b = polygon[(i + 1) % polygon.Count];
                if (CutPoint.Cross(a.Position - center.Position, b.Position - center.Position).Length <= _epsilon * _epsilon) continue;
                destination.Add(new(center, a, b, material));
            }
        }
    }

    private static SlicePlane StablePlane(IReadOnlyList<CutPoint[]> positions, SlicePlane requested, double epsilon)
    {
        Require(requested.Normal.Finite && requested.Normal.Length > 1e-12 && double.IsFinite(requested.Offset), "Slice plane is invalid.");
        double length = requested.Normal.Length; var normal = requested.Normal / length; double offset = requested.Offset / length;
        // One globally chosen microscopic offset keeps shared compound cut faces coplanar.
        for (int attempt = 0; attempt < 33; attempt++)
        {
            double shift = attempt == 0 ? 0 : ((attempt + 1) / 2) * epsilon * 4 * (attempt % 2 == 1 ? 1 : -1);
            double candidate = offset + shift;
            if (Clear(candidate)) return new(normal, candidate);
        }
        throw new SliceRejected("Plane grazes too many coincident vertices; choose a nearby slice.");
        bool Clear(double candidate)
        {
            foreach (var group in positions)
                foreach (var p in group) if (!(Math.Abs(CutPoint.Dot(normal, p) - candidate) > epsilon)) return false;
            return true;
        }
    }

    private static SliceComponents Components(ReadOnlySpan<SliceFace> faces, double epsilon)
    {
        var points = SlicePoints.Sorted(faces);
        var welded = Weld(points, epsilon);
        return Components(faces, WeldedCorners(points, welded), welded, epsilon);
    }

    /// <summary>Requires a welded, closed, consistently oriented 2-manifold and returns its boundary components.</summary>
    private static SliceComponents Components(ReadOnlySpan<SliceFace> faces, int[] corners, SliceWeldedPoints welded, double epsilon)
    {
        for (int i = 0, c = 0; i < faces.Length; i++, c += 3)
            if (corners[c] == corners[c + 1] || corners[c] == corners[c + 2] || corners[c + 1] == corners[c + 2])
            {
                var f = faces[i];
                throw new SliceRejected($"Mesh contains welded degenerate triangles (face {i}, tolerance {epsilon:R} m, shortest edge {Math.Min((f.A.Position - f.B.Position).Length, Math.Min((f.B.Position - f.C.Position).Length, (f.C.Position - f.A.Position).Length)):R} m).");
            }
        if (SliceManifold.TryComponents(corners, welded.Count, out var components, out var edge)) return components;
        throw new SliceRejected($"Mesh is not a closed consistently oriented 2-manifold (edge {welded.Positions[edge.A]} to {welded.Positions[edge.B]}, uses {edge.Count}, winding {edge.Direction}).");
    }

    internal static (double Volume, CutPoint Centroid, SliceInertia Inertia) Properties(IReadOnlyList<SliceFace> source)
        => Measure(SlicePoints.Span(source));

    private static (double Volume, CutPoint Centroid, SliceInertia Inertia) Measure(ReadOnlySpan<SliceFace> faces)
    {
        var origin = faces[0].A.Position;
        double volume = 0, xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
        var moment = default(CutPoint);
        foreach (ref readonly var face in faces)
        {
            var a = face.A.Position - origin; var b = face.B.Position - origin; var c = face.C.Position - origin;
            double v = CutPoint.Dot(a, CutPoint.Cross(b, c)) / 6;
            volume += v; moment += (a + b + c) * (v / 4);
            xx += Square(a.X, b.X, c.X) * v / 10; yy += Square(a.Y, b.Y, c.Y) * v / 10; zz += Square(a.Z, b.Z, c.Z) * v / 10;
            xy += Product(a.X, b.X, c.X, a.Y, b.Y, c.Y) * v / 20;
            xz += Product(a.X, b.X, c.X, a.Z, b.Z, c.Z) * v / 20;
            yz += Product(a.Y, b.Y, c.Y, a.Z, b.Z, c.Z) * v / 20;
        }
        CheckVolume(volume);
        var center = moment / volume;
        var inertia = new SliceInertia(yy + zz - volume * (center.Y * center.Y + center.Z * center.Z),
            xx + zz - volume * (center.X * center.X + center.Z * center.Z),
            xx + yy - volume * (center.X * center.X + center.Y * center.Y),
            -xy + volume * center.X * center.Y, -xz + volume * center.X * center.Z, -yz + volume * center.Y * center.Z);
        return (volume, center + origin, inertia);
        static double Square(double a, double b, double c) => a * a + b * b + c * c + a * b + a * c + b * c;
        static double Product(double a, double b, double c, double d, double e, double f) => 2 * (a * d + b * e + c * f) + a * e + a * f + b * d + b * f + c * d + c * e;
    }

    // The same sum as Properties, for callers that need nothing else.
    private static double Volume(ReadOnlySpan<SliceFace> faces)
    {
        var origin = faces[0].A.Position; double volume = 0;
        foreach (ref readonly var face in faces) volume += Tetrahedron(in face, origin);
        return CheckVolume(volume);
    }

    private static double Volume(ReadOnlySpan<SliceFace> faces, ReadOnlySpan<int> selected)
    {
        var origin = faces[selected[0]].A.Position; double volume = 0;
        foreach (int index in selected) volume += Tetrahedron(in faces[index], origin);
        return CheckVolume(volume);
    }

    private static double Tetrahedron(in SliceFace face, CutPoint origin) => CutPoint.Dot(face.A.Position - origin,
        CutPoint.Cross(face.B.Position - origin, face.C.Position - origin)) / 6;

    private static double CheckVolume(double volume)
    {
        Require(double.IsFinite(volume) && Math.Abs(volume) > 1e-24, "Mesh volume is zero or nonfinite.");
        return volume;
    }

    // Adds the selected faces' solid angle at the point; a closed outward surface around it totals 4 pi.
    private static double Winding(ReadOnlySpan<SliceFace> faces, ReadOnlySpan<int> selected, CutPoint point, double winding)
    {
        foreach (int index in selected)
        {
            ref readonly var face = ref faces[index];
            var a = face.A.Position - point; var b = face.B.Position - point; var c = face.C.Position - point;
            double denominator = a.Length * b.Length * c.Length + CutPoint.Dot(a, b) * c.Length
                + CutPoint.Dot(b, c) * a.Length + CutPoint.Dot(c, a) * b.Length;
            winding += 2 * Math.Atan2(CutPoint.Dot(a, CutPoint.Cross(b, c)), denominator);
        }
        return winding;
    }

    private static bool SegmentsTouch(Point2 a, Point2 b, Point2 c, Point2 d, double epsilon)
    {
        if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) - epsilon || Math.Max(c.X, d.X) < Math.Min(a.X, b.X) - epsilon
            || Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) - epsilon || Math.Max(c.Y, d.Y) < Math.Min(a.Y, b.Y) - epsilon) return false;
        double abC = Point2.Cross(b - a, c - a), abD = Point2.Cross(b - a, d - a);
        double cdA = Point2.Cross(d - c, a - c), cdB = Point2.Cross(d - c, b - c);
        if ((abC > 0 && abD < 0 || abC < 0 && abD > 0)
            && (cdA > 0 && cdB < 0 || cdA < 0 && cdB > 0)) return true;
        // Use a distance in metres for near contact. A shared cross-product
        // tolerance scaled by both lengths lets a long edge inflate the allowed
        // distance from a tiny edge, falsely rejecting thin, nonintersecting details.
        return Near(a, b, c) || Near(a, b, d) || Near(c, d, a) || Near(c, d, b);
        bool Near(Point2 p, Point2 q, Point2 r)
        {
            var edge = q - p; var delta = r - p;
            double lengthSquared = edge.X * edge.X + edge.Y * edge.Y;
            double t = lengthSquared > 0 ? Math.Clamp((delta.X * edge.X + delta.Y * edge.Y) / lengthSquared, 0, 1) : 0;
            double x = delta.X - edge.X * t, y = delta.Y - edge.Y * t;
            return x * x + y * y <= epsilon * epsilon;
        }
    }
}
