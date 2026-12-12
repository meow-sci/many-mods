using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Force;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Detection;
using Purr2D2.Slicing.Planes;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    // Kitten-relative (CCI axes). The click's clutter check can run frames later, after the part search: an absolute
    // CCI origin would by then be left behind by the planet's rotation (hundreds of metres a second at the surface).
    private Ray? SnapshotClutterSliceRay(Ray egoRay)
    {
        if (_owner == null || !ForceTargeting.TrySnapshotRay(_owner, egoRay, out var snapshot)) return null;
        return snapshot.OwnerRelativeCci;
    }

    // A completed query can confirm absence; inability to query or capture is a
    // blocker, never authorization to cut a previously selected surface behind it.
    private AssistedClutterResult TryBeginAssistedClutterSlice(Ray ownerRelativeRay,
        double maximumRayDistance = double.PositiveInfinity, Part? selectedPart = null)
    {
        if (_owner == null || double.IsNaN(maximumRayDistance) || !SaberHeldForActions || _sliceSequence.Active
            || _slicer.Busy || _cuts.Count != 0)
            return BlockAssistedClutter("The saber or its previous cut is unavailable.");
        if (!TrySliceReach(out var baseBody, out double reach, out string reason)) return BlockAssistedClutter(reason);
        var ray = new Ray(ownerRelativeRay.Origin + _owner.GetPositionCci(), ownerRelativeRay.Direction);
        var snapshot = new ForcePickRay(_owner.System, _owner.Parent, ownerRelativeRay);
        // Reuse the unified native picker for nearest-surface and terrain
        // occlusion, with zero aim tolerance so this remains a physical hit.
        if (!ForceTargeting.TryPick(_owner, snapshot, out var picked, out reason, clutterTolerance: 0) || picked == null)
            return BlockAssistedClutter(reason.Length > 0 ? reason : "The nearest surface could not be confirmed.");
        var contact = picked.HitCci;
        double distance = double3.Dot(contact - ray.Origin, ray.Direction.NormalizeOrZero());
        if (!double.IsFinite(distance) || distance < 0) return BlockAssistedClutter("The nearest surface has an invalid distance.");
        if (picked.Clutter is not { } target)
        {
            // Native picker meshes and rendered triangles can differ slightly on
            // one structural part. A different clearly nearer vessel remains an
            // occluder to a stale/background selection.
            bool samePart = selectedPart != null && ReferenceEquals(picked.Part?.StructuralPart, selectedPart.StructuralPart);
            double tolerance = Math.Max(.001, Math.Abs(maximumRayDistance) * 1e-8);
            if (!samePart && (!double.IsFinite(maximumRayDistance) || distance < maximumRayDistance - tolerance))
                return BlockAssistedClutter("Another vessel surface is in front of the selected part.");
            return AssistedClutterResult.Absent;
        }
        if (distance >= maximumRayDistance) return AssistedClutterResult.Absent;
        var rotation = _owner.GetBody2Cci();
        var emitter = _owner.GetPositionCci() + baseBody.Transform(rotation);
        if ((contact - emitter).Length() > reach)
            return BlockAssistedClutter("The foreground ground object is beyond saber reach.");
        // The saber reaches from the hilt to the clicked point and sweeps level with the ground.
        var blade = contact - emitter;
        var motion = double3.Cross(blade, _owner.GetPositionCci().NormalizeOrZero());
        if (motion.LengthSquared() < 1e-12) motion = double3.Cross(blade, double3.UnitX);
        if (!BeginGroundCut(target, contact, blade, motion, 0))
            return BlockAssistedClutter("The foreground ground object cannot be sliced safely.");
        _selectingSlice = false; _sliceHover = null;
        return AssistedClutterResult.Started;
    }
}
