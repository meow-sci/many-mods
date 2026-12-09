using Brutal.Numerics;
using KSA;

namespace MeowSci.Influenced.Game;

/// <summary>
/// What a brand goes on: a vessel in flight, or the craft in the vehicle editor (not a vessel yet). Both are a part
/// tree placed in ego space by an assembly-to-ego matrix, so auto-branding, ray hits and composing run the same on
/// either.
/// </summary>
internal readonly struct BrandTarget
{
    private BrandTarget(Vehicle? vehicle, VehicleEditor? editor)
    {
        Vehicle = vehicle;
        Editor = editor;
    }

    public Vehicle? Vehicle { get; }
    public VehicleEditor? Editor { get; }

    public bool IsEditor => Editor != null;

    /// <summary>The vessel's id, or <see cref="BrandingLayer.EditorTargetId"/> for the editor's craft.</summary>
    public string Id => Vehicle?.Id ?? BrandingLayer.EditorTargetId;

    /// <summary>For messages: the vessel's id, or "the craft".</summary>
    public string Name => Vehicle?.Id ?? "the craft";

    /// <summary>The parts to brand; null when the editor has no craft.</summary>
    public PartTree? Parts => Vehicle != null ? Vehicle.Parts : Editor?.EditingSpace.Parts;

    public double4x4 MatrixAsmb2Ego(Camera camera)
        => Vehicle != null ? Vehicle.GetMatrixAsmb2Ego(camera) : Editor!.EditingSpace.GetMatrixAsmb2Ego(camera);

    public static BrandTarget Of(Vehicle vehicle) => new(vehicle, null);

    public static BrandTarget Of(VehicleEditor editor) => new(null, editor);
}
