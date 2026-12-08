using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Influenced.Game;

/// <summary>A vessel measured as a cylinder round its longest axis, in its assembly (asmb) frame.</summary>
/// <param name="Centre">Centre of the bounding box.</param>
/// <param name="LongAxis">Unit vector of the longest box axis (+X, +Y or +Z of asmb).</param>
/// <param name="CrossA">First axis across the long one.</param>
/// <param name="CrossB">Second axis across the long one.</param>
/// <param name="Length">Extent along <paramref name="LongAxis"/>, metres.</param>
/// <param name="Radius">Half the larger cross extent, metres.</param>
internal readonly record struct VesselAxes(double3 Centre, double3 LongAxis, double3 CrossA, double3 CrossB,
    double Length, double Radius);

/// <summary>Vessel-frame helpers shared by auto-branding and hand placement. Game thread only.</summary>
internal static class VesselGeometry
{
    /// <summary>A vessel's "up" in its assembly frame: KSA stands craft on the pad along +X (the bottom face of the spawn box is its min X).</summary>
    public static readonly double3 VesselUp = double3.UnitX;

    public static bool TryMeasure(Vehicle vehicle, out VesselAxes axes)
    {
        axes = default;
        var (min, max) = vehicle.Parts.ComputeSpawnBoundingBoxAsmb();
        var extent = max - min;
        if (!double.IsFinite(extent.X) || !double.IsFinite(extent.Y) || !double.IsFinite(extent.Z))
            return false;
        var centre = (min + max) * 0.5;
        // Ties go to +X (vessel up), the usual long axis of a rocket.
        if (extent.X >= extent.Y && extent.X >= extent.Z)
            axes = new VesselAxes(centre, double3.UnitX, double3.UnitY, double3.UnitZ, extent.X,
                0.5 * Math.Max(extent.Y, extent.Z));
        else if (extent.Y >= extent.Z)
            axes = new VesselAxes(centre, double3.UnitY, double3.UnitZ, double3.UnitX, extent.Y,
                0.5 * Math.Max(extent.Z, extent.X));
        else
            axes = new VesselAxes(centre, double3.UnitZ, double3.UnitX, double3.UnitY, extent.Z,
                0.5 * Math.Max(extent.X, extent.Y));
        return axes.Length > 0 && axes.Radius > 0;
    }

    /// <summary>A direction in the vessel's assembly frame, expressed in <paramref name="part"/>'s local frame (unit length).</summary>
    public static bool TryDirectionInPart(in double4x4 vehicleMatrix, Part part, double3 directionAsmb,
        out double3 directionLocal)
    {
        directionLocal = default;
        var partMatrix = part.MatrixAsmb2Ego(in vehicleMatrix);
        if (!double4x4.Invert(partMatrix, out var egoToPart))
            return false;
        var a = double3.Transform(double3.Zero, vehicleMatrix);
        var b = double3.Transform(directionAsmb, vehicleMatrix);
        var local = double3.Transform(b, egoToPart) - double3.Transform(a, egoToPart);
        var length = local.Length();
        if (!double.IsFinite(length) || length <= 1e-12)
            return false;
        directionLocal = local / length;
        return true;
    }

    /// <summary>A point of the vessel's assembly frame in ego space.</summary>
    public static double3 ToEgo(in double4x4 vehicleMatrix, double3 pointAsmb) => double3.Transform(pointAsmb, vehicleMatrix);
}
