using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Rendering;

namespace Purr2D2.Slicing;

// Worker inputs contain copied values only: never Part, Vehicle, MeshReference or a native material.
internal sealed record SliceMaterialData(string Id, bool Glass, uint ClutterColor = 0, uint ClutterLuminosity = 0,
    bool Foliage = false, bool DoubleSided = false, bool KeepBackfaceNormals = false);

/// <param name="Groups">The surfaces of each subpart, in the same coordinates as the plane.</param>
internal sealed record SliceInput(SliceSource[] Groups, SlicePlane Plane,
    IReadOnlyDictionary<int, SliceMaterialData> Materials, float MassKg)
{
    /// <summary>Finer detail than fits in this many source triangles is merged.</summary>
    internal int TriangleLimit { get; init; } = SliceGeometryBudget.SourceTriangles;
    internal bool SolidWood { get; init; }
    internal SliceCutKind CutKind { get; init; }
    /// <summary>Open visual cards. They are cut too, but have no mass and no collision.</summary>
    internal SliceSource? Foliage { get; init; }
    internal int FaceCount => Groups.Sum(g => g.FaceCount) + (Foliage?.FaceCount ?? 0);
    internal long Bytes => Groups.Sum(g => g.Bytes) + (Foliage?.Bytes ?? 0);
}
internal sealed record SlicePlan(SlicePlane Plane);
/// <param name="Plane">The plane that was cut, with a unit normal.</param>
internal sealed record CpuSlice(SlicePlane Plane, CpuFragmentAsset[] Fragments)
{
    /// <summary>How far the plane moved along its normal to leave something on both sides: zero for nearly every cut.</summary>
    internal double MovedMetres { get; init; }
}

/// <summary>
/// The whole calculation of one cut: exactly one plane, two fragments, no retries. Every step accepts whatever the
/// previous one can produce, so the only input without a result is one without any surface.
/// </summary>
internal static class SliceGeometryWork
{
    // A plane that only grazes the part still takes this share of its length off.
    internal const double MinimumSlice = .005;

    internal static CpuSlice Calculate(SliceInput input, CancellationToken cancel, Action<SlicePlan> publish)
    {
        cancel.ThrowIfCancellationRequested();
        var normal = input.Plane.Normal; double length = normal.Length;
        if (!(length > 0) || !double.IsFinite(length) || !double.IsFinite(input.Plane.Offset))
            throw new InvalidDataException("The cut has no direction.");
        var plane = new SlicePlane(normal / length, input.Plane.Offset / length);

        long faces = input.Groups.Sum(g => (long)g.FaceCount);
        double kept = faces > input.TriangleLimit ? (double)input.TriangleLimit / faces : 1;
        var bodies = new SliceBody[input.Groups.Length];
        SliceWork.For(bodies.Length, faces, cancel, i =>
        {
            var group = input.Groups[i];
            int limit = kept < 1 ? Math.Max(64, (int)(group.FaceCount * kept)) : int.MaxValue;
            bodies[i] = SliceBody.Prepare(group.Load(), input.SolidWood, limit, cancel);
        });
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        var min = new CutPoint(low, low, low); var max = min * -1;
        foreach (var body in bodies)
            foreach (int corner in body.Corners)
            {
                var point = body.Points[body.PointOf[corner]]; double along = CutPoint.Dot(plane.Normal, point);
                low = Math.Min(low, along); high = Math.Max(high, along); min = CutPoint.Min(min, point); max = CutPoint.Max(max, point);
            }
        if (!(high > low)) throw new InvalidDataException("This has no surface that can be cut.");
        double margin = (high - low) * MinimumSlice, offset = Math.Clamp(plane.Offset, low + margin, high - margin);
        double moved = Math.Abs(offset - plane.Offset); plane = plane with { Offset = offset };

        var origin = (min + max) / 2; var sections = new SliceSection[bodies.Length]; SliceSection? leaves = null;
        SliceWork.For(bodies.Length + 1, faces, cancel, i =>
        {
            if (i < bodies.Length) sections[i] = SliceSection.Cut(bodies[i], plane, origin, input.CutKind, cancel);
            else if (input.Foliage != null) leaves = SliceSection.CutCards(input.Foliage.Load(), plane);
        });
        publish(new(plane));

        var aboveVolume = new SliceVolume(origin); var belowVolume = new SliceVolume(origin);
        foreach (var section in sections) { aboveVolume.Add(section.AboveVolume); belowVolume.Add(section.BelowVolume); }
        var above = new FragmentSource(Chunks(s => s.Above), leaves?.Above, aboveVolume.Properties(), true, input.CutKind);
        var below = new FragmentSource(Chunks(s => s.Below), leaves?.Below, belowVolume.Properties(), false, input.CutKind);
        // Surfaces that turn inside out or overlap can leave a side without a meaningful volume: use its bounding box.
        if (!above.Plausible || !below.Plausible) { above = above.AsBox(); below = below.AsBox(); }
        double share = above.Mass.Volume / (above.Mass.Volume + below.Mass.Volume);
        // The game needs some mass in every vehicle.
        double least = Math.Min(.5, Math.Max(1e-4, 2e-4 / input.MassKg));
        share = double.IsFinite(share) ? Math.Clamp(share, least, 1 - least) : .5;
        FragmentSource[] sides = [above with { MassKg = (float)(input.MassKg * share) }, below with { MassKg = (float)(input.MassKg * (1 - share)) }];
        var assets = new CpuFragmentAsset[2];
        SliceWork.For(2, faces, cancel, i => assets[i] = FragmentAssetWriter.Build(sides[i], input.Materials, cancel));
        return new(plane, assets) { MovedMetres = moved };

        SliceChunk[] Chunks(Func<SliceSection, SliceChunk?> side) => sections.Select(side).OfType<SliceChunk>().ToArray();
    }
}

/// <summary>One side of a cut, ready for export.</summary>
/// <param name="Mass">Of the side at density one.</param>
internal sealed record FragmentSource(SliceChunk[] Solids, SliceChunk? Foliage, SliceMassProperties Mass, bool PositiveSide, SliceCutKind CutKind)
{
    internal float MassKg { get; init; }

    internal bool Plausible
    {
        get
        {
            var c = Mass.Centroid; var inertia = Mass.Inertia;
            if (!(Mass.Volume > 0) || !double.IsFinite(Mass.Volume) || !c.Finite) return false;
            Bounds(out var min, out var max);
            return c.X >= min.X && c.Y >= min.Y && c.Z >= min.Z && c.X <= max.X && c.Y <= max.Y && c.Z <= max.Z
                && inertia.XX > 0 && inertia.YY > 0 && inertia.ZZ > 0 && double.IsFinite(inertia.XX + inertia.YY + inertia.ZZ);
        }
    }

    internal FragmentSource AsBox()
    {
        Bounds(out var min, out var max); var size = max - min;
        double least = Math.Max(1e-6, size.Length * 1e-3), x = Math.Max(size.X, least), y = Math.Max(size.Y, least), z = Math.Max(size.Z, least);
        double volume = x * y * z;
        return this with { Mass = new(volume, (min + max) / 2, new(volume * (y * y + z * z) / 12, volume * (x * x + z * z) / 12, volume * (x * x + y * y) / 12, 0, 0, 0)) };
    }

    private void Bounds(out CutPoint min, out CutPoint max)
    {
        min = new(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity); max = min * -1;
        foreach (var chunk in Solids)
            foreach (int corner in chunk.Corners)
            { var p = chunk.Points[chunk.PointOf[corner]]; min = CutPoint.Min(min, p); max = CutPoint.Max(max, p); }
    }
}
