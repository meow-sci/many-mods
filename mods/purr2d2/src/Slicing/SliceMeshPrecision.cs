using Brutal.Numerics;
using Purr2D2.Core;
using Purr2D2.Cutting;

namespace Purr2D2.Slicing;

/// <summary>Prepare the exact float32 surfaces uploaded to KSA, before any native mutation.</summary>
internal static class SliceMeshPrecision
{
    internal static bool TryPrepare(SlicePiece piece, double4x4 transform, out SliceFace[][] solids,
        out double3 extents, out string reason, CancellationToken cancellation = default, SliceGeometryBudget? geometry = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        solids = []; extents = default;
        var sources = piece.ClosedSolids ?? [piece.Faces];
        var output = new SliceFace[sources.Length][]; var audits = new PlaneSlicer.SliceAudit[sources.Length];
        var failures = new string?[sources.Length]; int firstFailure = int.MaxValue;
        SliceWork.For(sources.Length, piece.Faces.Length, cancellation, i =>
        {
            if (i > Volatile.Read(ref firstFailure)) return; // The first failure in order is the one reported.
            var source = sources[i]; var converted = new SliceFace[source.Length];
            for (int f = 0; f < source.Length; f++)
                converted[f] = new(Convert(source[f].A), Convert(source[f].B), Convert(source[f].C), source[f].Material);
            if (ClosedMeshPreparation.TryNormalize(converted, out output[i], out var audit, out var failure, cancellation, float32Conversion: true, geometry: geometry))
            { audits[i] = audit!; return; }
            failures[i] = $"Float32 solid {i} ({source.Length} faces; cut={source.Any(f => f.Material == -1)}) cannot retain a closed surface: " + failure;
            SliceWork.Lower(ref firstFailure, i);
        });
        if (firstFailure != int.MaxValue) { reason = failures[firstFailure]!; return false; }
        var minimum = new double3(double.MaxValue); var maximum = new double3(double.MinValue);
        foreach (var audit in audits)
            foreach (var v in audit.Points!.Points.AsSpan(0, audit.Points.Count))
            {
                var p = new double3(v.X, v.Y, v.Z);
                minimum = double3.Min(minimum, p); maximum = double3.Max(maximum, p);
            }
        if (!geometry.AllowsFragment(output.Length, output.Sum(s => (long)s.Length)))
        { reason = $"Float32 fragment exceeds the geometry budget ({geometry.FragmentUsage(output.Length, output.Sum(s => (long)s.Length))}). {SliceGeometryBudget.SettingsHint}"; return false; }
        if (!PlaneSlicer.TryAuditCompound(output, out double volume, out _, out reason, geometry, audits)) return false;
        if (Math.Abs(volume - piece.Volume) > Math.Max(piece.Volume * .0002, 1e-10))
        { reason = "Float32 fragment volume changed beyond tolerance."; return false; }
        solids = output; extents = maximum - minimum; reason = ""; return true;

        SliceVertex Convert(SliceVertex v)
        {
            var p = double3.Transform(new(v.Position.X, v.Position.Y, v.Position.Z), transform);
            var n = double3.TransformNormal(new(v.Normal.X, v.Normal.Y, v.Normal.Z), transform);
            return new(new((float)p.X, (float)p.Y, (float)p.Z), new CutPoint(n.X, n.Y, n.Z).Normalized, v.U, v.V);
        }
    }

}
