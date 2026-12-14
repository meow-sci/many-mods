using System.Numerics;
using SkyFawkes.Geometry;

namespace SkyFawkes.Gpu;

/// <summary>
/// Where a craft's box of gas lies: cubic cells aligned with the airflow, <see cref="Cells"/> across and twice as many
/// along, in assembly axes. Cells are numbered from the upstream corner, +z downstream.
/// </summary>
public readonly record struct GasPlacement(int Cells, float CellSize, Vector3 Origin, Vector3 AxisX, Vector3 AxisY, Vector3 Flow, float BackStation)
{
    /// <summary>Width of the box over the craft's, with room for the shock beside it.</summary>
    public const float WidthOverCraft = 2.6f;

    /// <summary>Free air ahead of the craft over its half-width, and in cells on top of that.</summary>
    public const float AheadOverCraft = 0.3f;

    public const float AheadCells = 4f;

    public int Length => 2 * Cells;

    /// <summary>The box round a craft that fills a box of its own (centre and half extents, assembly axes).</summary>
    /// <param name="before">The box it had before, whose axes turn with the airflow to the new ones; default for none.</param>
    public static GasPlacement Around(Vector3 centre, Vector3 half, Vector3 flow, int cells, in GasPlacement before = default)
    {
        before.Axes(flow, out Vector3 e1, out Vector3 e2);
        Vector3 f = Vector3.Cross(e1, e2);
        float across = MathF.Max(Reach(e1, half), Reach(e2, half)), along = Reach(f, half);
        // At least as much wake as craft behind a slender one.
        float ahead = AheadOverCraft * across;
        float size = MathF.Max(WidthOverCraft * across / cells, (ahead + 3f * along) / (2 * cells));
        size = MathF.Max(size, 1e-4f);
        return At(centre, e1, e2, f, cells, size, along + ahead + AheadCells * size, 2f * along + ahead + AheadCells * size);
    }

    /// <summary>The same box turned to another airflow about the middle it was solved round: what is drawn while the gas
    /// is not being solved, for turns too small to solve again.</summary>
    public GasPlacement Turned(Vector3 centre, Vector3 flow)
    {
        Axes(flow, out Vector3 e1, out Vector3 e2);
        Vector3 f = Vector3.Cross(e1, e2);
        Vector3 middle = Origin + (AxisX + AxisY) * (0.5f * Cells * CellSize);
        return At(centre, e1, e2, f, Cells, CellSize, Vector3.Dot(centre - middle, Flow), BackStation * CellSize);
    }

    /// <summary>The axes across another airflow, from this box's.</summary>
    private void Axes(Vector3 flow, out Vector3 e1, out Vector3 e2)
    {
        if (Cells == 0) FlowFrame.Compute(flow, out e1, out e2);
        else FlowFrame.Follow(Flow, AxisX, flow, out e1, out e2);
    }

    private static GasPlacement At(Vector3 centre, Vector3 e1, Vector3 e2, Vector3 f, int cells, float size, float upstream, float back) =>
        new(cells, size, centre - (e1 + e2) * (0.5f * cells * size) - f * upstream, e1, e2, f, back / size);

    /// <summary>A place in assembly axes, in cells.</summary>
    public Vector3 ToCells(Vector3 at) => new Vector3(Vector3.Dot(at - Origin, AxisX), Vector3.Dot(at - Origin, AxisY), Vector3.Dot(at - Origin, Flow)) / CellSize;

    /// <summary>The row of assembly axes -> cells for one axis of the box.</summary>
    public Vector4 CellRow(Vector3 axis) => new(axis / CellSize, -Vector3.Dot(Origin, axis) / CellSize);

    /// <summary>How far a box of these half extents reaches along an axis.</summary>
    public static float Reach(Vector3 axis, Vector3 half) => Vector3.Dot(Vector3.Abs(axis), half);
}
