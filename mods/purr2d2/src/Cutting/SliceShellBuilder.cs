using System.Runtime.InteropServices;
using Purr2D2.Core;

namespace Purr2D2.Cutting;

/// <summary>
/// Stock hull art is often a collection of open sheets, not watertight solids.
/// Keep closed solids unchanged; give open authored panels a thin backing and
/// stitch their boundaries, preserving the exterior's positions, UVs and materials.
/// The regular clipper still audits every prepared shell and every resulting cap.
/// </summary>
internal static class SliceShellBuilder
{
    internal const double WallThickness = .004;

    internal static bool TryPrepare(IReadOnlyList<SliceFace[]> groups, out SliceFace[][] solids, out string reason, CancellationToken cancellation = default,
        bool generatedClosedGeometry = false, SliceGeometryBudget? geometry = null)
        => TryPrepare(groups, out solids, out _, out reason, cancellation, generatedClosedGeometry, geometry);

    /// <summary>Also returns the audit that accepted each prepared solid, so cutting does not repeat it.</summary>
    internal static bool TryPrepare(IReadOnlyList<SliceFace[]> groups, out SliceFace[][] solids, out PlaneSlicer.SliceAudit[] audits, out string reason,
        CancellationToken cancellation = default, bool generatedClosedGeometry = false, SliceGeometryBudget? geometry = null)
    {
        geometry ??= SliceGeometryBudget.Current;
        solids = []; audits = [];
        long sourceTriangles = groups.Sum(g => (long)g.Length);
        if (!geometry.AllowsSource(groups.Count, sourceTriangles))
        { reason = $"Source hull exceeds the shell geometry budget ({geometry.SourceUsage(groups.Count, sourceTriangles)}). {SliceGeometryBudget.SettingsHint}"; return false; }
        var prepared = new Prepared[groups.Count]; int firstFailure = int.MaxValue;
        SliceWork.For(groups.Count, sourceTriangles, cancellation, i =>
        {
            if (i > Volatile.Read(ref firstFailure)) return; // The first refusal in order is the one reported.
            prepared[i] = PrepareOne(groups[i], i, generatedClosedGeometry, geometry, cancellation);
            if (prepared[i].Failure != null) SliceWork.Lower(ref firstFailure, i);
        });
        var result = new List<SliceFace[]>(); var accepted = new List<PlaneSlicer.SliceAudit>();
        long triangles = 0; int solidCount = 0;
        foreach (var group in prepared)
        {
            foreach (var (faces, audit) in group.Solids)
            {
                result.Add(faces); accepted.Add(audit); triangles += faces.Length; solidCount += audit.SolidCount;
                if (geometry.AllowsSource(solidCount, triangles)) continue;
                reason = $"Prepared hull exceeds the shell geometry budget ({geometry.SourceUsage(solidCount, triangles)}). {SliceGeometryBudget.SettingsHint}";
                return false;
            }
            if (group.Failure is { } failure) { reason = failure; return false; }
        }
        solids = result.ToArray(); audits = accepted.ToArray(); reason = "";
        return solids.Length > 0;
    }

    private readonly record struct Prepared(List<(SliceFace[] Faces, PlaneSlicer.SliceAudit Audit)> Solids, string? Failure);

    private static Prepared PrepareOne(SliceFace[] group, int index, bool generatedClosedGeometry, SliceGeometryBudget geometry, CancellationToken cancellation)
    {
        var output = new List<(SliceFace[], PlaneSlicer.SliceAudit)>();
        var audit = PlaneSlicer.Audit(group, geometry);
        if (audit.Failure == null) { output.Add((group, audit)); return new(output, null); }
        if (generatedClosedGeometry)
        {
            if (!ClosedMeshPreparation.TryNormalize(group, out var repaired, out var repairedAudit, out var failure, cancellation, geometry: geometry))
                return new(output, $"Generated solid {index} cannot be repaired as closed geometry: " + failure);
            output.Add((repaired, repairedAudit!)); return new(output, null);
        }
        return PrepareGroup(group, output, geometry, cancellation, out var reason) ? new(output, null)
            : new(output, $"Hull group {index} ({group.Length} triangles): " + reason);
    }

    private static bool PrepareGroup(SliceFace[] source, List<(SliceFace[], PlaneSlicer.SliceAudit)> output,
        SliceGeometryBudget geometry, CancellationToken cancellation, out string reason)
    {
        reason = "";
        foreach (ref readonly var face in source.AsSpan())
            if (!face.A.Position.Finite || !face.B.Position.Finite || !face.C.Position.Finite)
            { reason = "Hull contains nonfinite vertices."; return false; }
        // Native meshes are float32. Rejoin duplicated seam vertices within ten microns.
        const double weld = .00001;
        var points = SlicePoints.FirstSeen(source);
        var crowded = SliceWeld.Crowded(points.Points.AsSpan(0, points.Count), weld);
        var positions = new List<CutPoint>(points.Count); var known = new int[points.Count]; // One-based ids.
        var neighborhood = new SliceWeld(weld); var neighborhoodIds = new List<int>();
        int Index(int corner)
        {
            int point = points.Corners[corner];
            if (crowded != null && crowded[point])
            {
                int before = neighborhood.Count, local = neighborhood.Add(points.Points[point]);
                if (local < before) return neighborhoodIds[local];
                neighborhoodIds.Add(positions.Count);
            }
            else if (known[point] != 0) return known[point] - 1;
            positions.Add(points.Points[point]); known[point] = positions.Count;
            return positions.Count - 1;
        }
        var kept = new List<int>(source.Length); var ids = new List<int>(source.Length * 3); var normals = new List<CutPoint>(source.Length);
        var duplicates = new HashSet<(int, int, int)>(source.Length);
        for (int f = 0; f < source.Length; f++)
        {
            int a = Index(f * 3), b = Index(f * 3 + 1), c = Index(f * 3 + 2);
            if (a == b || a == c || b == c) continue;
            if (!duplicates.Add(SliceManifold.Sorted(a, b, c))) continue;
            var cross = CutPoint.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            if (cross.LengthSquared < 1e-18) continue;
            kept.Add(f); ids.Add(a); ids.Add(b); ids.Add(c); normals.Add(cross.Normalized);
        }
        if (kept.Count == 0) return true; // Degenerate decorative faces contribute no surface.
        var corners = CollectionsMarshal.AsSpan(ids);
        var faceEdges = SliceManifold.Edges(corners, positions.Count, out var edges);
        var visited = new bool[kept.Count]; var reversed = new bool[kept.Count];
        var component = new List<int>();
        for (int seed = 0; seed < kept.Count; seed++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (visited[seed]) continue;
            component.Clear(); component.Add(seed); visited[seed] = true;
            for (int next = 0; next < component.Count; next++)
            {
                int current = component[next];
                for (int j = 0; j < 3; j++)
                {
                    ref readonly var edge = ref edges[faceEdges[current * 3 + j]];
                    if (edge.Count != 2) continue;
                    bool first = edge.First != current;
                    int other = first ? edge.First : edge.Second; bool otherForward = first ? edge.FirstForward : edge.SecondForward;
                    // Treat a folded sheet's sharp corners as separate backed
                    // panels. Averaging opposed normals can collapse the backing
                    // at a crease and produce a non-manifold vertical edge.
                    double facing = CutPoint.Dot(normals[current], normals[other]);
                    if (Math.Abs(facing) < .3 || facing < -.8) continue;
                    bool flip = reversed[current] ^ (corners[current * 3 + j] < corners[current * 3 + (j + 1) % 3] == otherForward);
                    if (visited[other])
                    {
                        if (reversed[other] != flip)
                        { reason = "Hull sheet has inconsistent winding that cannot be repaired."; return false; }
                    }
                    else { visited[other] = true; reversed[other] = flip; component.Add(other); }
                }
            }
            var patch = new SliceFace[component.Count];
            for (int i = 0; i < patch.Length; i++)
            {
                int f = component[i]; ref readonly var face = ref source[kept[f]];
                var welded = new SliceFace(face.A with { Position = positions[ids[f * 3]] }, face.B with { Position = positions[ids[f * 3 + 1]] },
                    face.C with { Position = positions[ids[f * 3 + 2]] }, face.Material);
                patch[i] = reversed[f] ? Reverse(welded) : welded;
            }
            // A closed authored island can be inside an otherwise open mesh.
            double signedVolume = 0;
            foreach (ref readonly var f in patch.AsSpan()) signedVolume += CutPoint.Dot(f.A.Position, CutPoint.Cross(f.B.Position, f.C.Position));
            var island = signedVolume < 0 ? Array.ConvertAll(patch, Reverse) : patch;
            var islandAudit = PlaneSlicer.Audit(island, geometry);
            if (islandAudit.Failure == null) { output.Add((island, islandAudit)); continue; }
            // Do not use a closed volume's signed-volume heuristic for open panels.
            var prepared = Back(SeparatePinchedVertices(patch), out int borders);
            var audit = PlaneSlicer.Audit(prepared, geometry);
            if (audit.Failure != null)
            { reason = $"Could not close an authored hull panel ({patch.Length} triangles, {borders} border edges): " + audit.Failure; return false; }
            output.Add((prepared, audit));
        }
        return true;
    }

    /// <summary>The panel, an offset reversed copy, and a wall along every border edge.</summary>
    private static SliceFace[] Back(SliceFace[] patch, out int borders)
    {
        var points = SlicePoints.FirstSeen(patch); var corners = points.Corners;
        var inward = new CutPoint[points.Count];
        // An interior edge is removed by its opposite twin; what remains is the border, in a repeatable order.
        var boundary = new Dictionary<long, int>();
        for (int i = 0; i < patch.Length; i++)
        {
            ref readonly var face = ref patch[i];
            var normal = CutPoint.Cross(face.B.Position - face.A.Position, face.C.Position - face.A.Position).Normalized;
            for (int j = 0; j < 3; j++) inward[corners[i * 3 + j]] += normal;
            for (int j = 0; j < 3; j++)
            {
                int corner = i * 3 + j, a = corners[corner], b = corners[i * 3 + (j + 1) % 3];
                if (!boundary.Remove((long)b << 32 | (uint)a)) boundary[(long)a << 32 | (uint)b] = corner;
            }
        }
        for (int i = 0; i < inward.Length; i++) inward[i] = inward[i].Normalized * WallThickness;
        borders = boundary.Count;
        var shell = new SliceFace[patch.Length * 2 + borders * 2]; int next = 0;
        for (int i = 0; i < patch.Length; i++)
        {
            ref readonly var face = ref patch[i];
            shell[next++] = face;
            shell[next++] = new(Inner(face.C, i * 3 + 2), Inner(face.B, i * 3 + 1), Inner(face.A, i * 3), face.Material);
        }
        foreach (int corner in boundary.Values)
        {
            ref readonly var face = ref patch[corner / 3]; int j = corner % 3;
            var a = j == 0 ? face.A : j == 1 ? face.B : face.C; var b = j == 0 ? face.B : j == 1 ? face.C : face.A;
            var ia = Inner(a, corner); var ib = Inner(b, j == 2 ? corner - 2 : corner + 1);
            var normal = CutPoint.Cross(ia.Position - a.Position, b.Position - a.Position).Normalized;
            shell[next++] = new(a with { Normal = normal }, ia with { Normal = normal }, b with { Normal = normal }, face.Material);
            shell[next++] = new(b with { Normal = normal }, ia with { Normal = normal }, ib with { Normal = normal }, face.Material);
        }
        return shell;
        SliceVertex Inner(SliceVertex v, int corner) => new(v.Position - inward[corners[corner]], v.Normal * -1, v.U, v.V);
    }

    private static SliceFace Reverse(SliceFace face) => new(
        face.C with { Normal = face.C.Normal * -1 }, face.B with { Normal = face.B.Normal * -1 },
        face.A with { Normal = face.A.Normal * -1 }, face.Material);

    private static SliceFace[] SeparatePinchedVertices(SliceFace[] faces)
    {
        // Some stock details touch only at one vertex. Extruding that shared
        // point creates an edge used by four walls. Separate disconnected fans
        // by 30 microns, below visible detail but above float32 mesh precision.
        if (!HasPinchedVertex(faces, out var pinched)) return faces;
        var incident = new Dictionary<CutPoint, List<int>>();
        for (int i = 0; i < faces.Length; i++)
            foreach (var v in new[] { faces[i].A, faces[i].B, faces[i].C })
            {
                if (!pinched.Contains(v.Position)) continue;
                if (!incident.TryGetValue(v.Position, out var list)) incident[v.Position] = list = new();
                list.Add(i);
            }
        var result = faces.ToArray();
        foreach (var (point, list) in incident)
        {
            var neighbors = new Dictionary<CutPoint, List<int>>();
            foreach (int index in list)
                foreach (var v in new[] { faces[index].A, faces[index].B, faces[index].C })
                    if (v.Position != point)
                    {
                        if (!neighbors.TryGetValue(v.Position, out var sharing)) neighbors[v.Position] = sharing = new();
                        sharing.Add(index);
                    }
            var visited = new HashSet<int>(); int fanNumber = 0;
            foreach (int seed in list)
            {
                if (!visited.Add(seed)) continue;
                var fan = new List<int>(); var pending = new Queue<int>(); pending.Enqueue(seed);
                while (pending.TryDequeue(out int index))
                {
                    fan.Add(index);
                    foreach (var v in new[] { faces[index].A, faces[index].B, faces[index].C })
                        if (v.Position != point && neighbors[v.Position].Count == 2)
                            foreach (int other in neighbors[v.Position]) if (visited.Add(other)) pending.Enqueue(other);
                }
                if (fanNumber++ == 0) continue;
                CutPoint inward = default;
                foreach (int index in fan)
                    inward += (faces[index].A.Position + faces[index].B.Position + faces[index].C.Position) / 3 - point;
                var separated = point + inward.Normalized * (.00003 * fanNumber);
                SliceVertex Move(SliceVertex v) => v.Position == point ? v with { Position = separated } : v;
                foreach (int index in fan)
                {
                    var f = result[index];
                    result[index] = new(Move(f.A), Move(f.B), Move(f.C), f.Material);
                }
            }
        }
        return result;
    }

    /// <summary>Vertices whose faces form more than one fan, joining faces across edges that exactly two of them share.</summary>
    private static bool HasPinchedVertex(SliceFace[] faces, out HashSet<CutPoint> pinched)
    {
        var points = SlicePoints.FirstSeen(faces); var corners = points.Corners;
        var faceEdges = SliceManifold.Edges(corners, points.Count, out var edges);
        // One group per face corner; every shared edge joins its faces' corners at both ends.
        var parent = new int[corners.Length]; var fans = new int[points.Count];
        for (int i = 0; i < parent.Length; i++) { parent[i] = i; fans[corners[i]]++; }
        for (int corner = 0; corner < corners.Length; corner++)
        {
            ref readonly var edge = ref edges[faceEdges[corner]]; int face = corner / 3;
            if (edge.Count != 2 || edge.First != face || edge.Second == face) continue;
            Join(corner, CornerOf(edge.Second, corners[corner]));
            int end = corner % 3 == 2 ? corner - 2 : corner + 1;
            Join(end, CornerOf(edge.Second, corners[end]));
        }
        pinched = [];
        for (int i = 0; i < fans.Length; i++) if (fans[i] > 1) pinched.Add(points.Points[i]);
        return pinched.Count != 0;

        int CornerOf(int face, int point) => corners[face * 3] == point ? face * 3 : corners[face * 3 + 1] == point ? face * 3 + 1 : face * 3 + 2;
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        void Join(int a, int b) { a = Root(a); b = Root(b); if (a == b) return; parent[a] = b; fans[corners[a]]--; }
    }
}
