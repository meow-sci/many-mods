using Purr2D2.Cutting;

namespace Purr2D2.Slicing.Planes;

/// <summary>
/// The one plane of a cut: through the point that was hit, along the blade and the way it goes. There is always an
/// answer: a blade that does not move still cuts along itself.
/// </summary>
internal static class CutPlane
{
    internal static SlicePlane Through(CutPoint anchor, CutPoint blade, CutPoint motion)
    {
        if (!anchor.Finite) throw new InvalidDataException("The cut has no position.");
        var along = Unit(blade) ?? Unit(motion) ?? new CutPoint(0, 1, 0);
        var normal = Unit(motion) is { } way && CutPoint.Cross(along, way) is var cross && cross.Length > 1e-4 ? cross / cross.Length : Perpendicular(along);
        return new(normal, CutPoint.Dot(normal, anchor));
    }

    private static CutPoint Perpendicular(CutPoint blade) { SliceSection.Basis(blade, out var u, out _); return u; }

    private static CutPoint? Unit(CutPoint value)
    {
        double length = value.Length;
        return value.Finite && double.IsFinite(length) && length > 1e-12 ? value / length : null;
    }
}
