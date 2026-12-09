using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.ProjectedDecals;

/// <summary>
/// Mesh-precise ray hits on vehicle parts, the anchor a projected decal sticks to. Uses KSA's own
/// watertight triangle raycast (<c>Part.RayCastEgo</c>, the call flight-mode hover picking makes), so
/// the hit is on the rendered surface, not on a collider. Game thread only.
/// </summary>
/// <remarks>
/// <c>Part.RayCastEgo</c> walks the part's <c>SubParts</c> and returns position and normal in the
/// local frame of <c>closestSubPart</c>, not of the part it was called on, so a hit is stored against
/// that sub-part (<see cref="PartHit.Part"/>), and the same sub-part's <c>MatrixAsmb2Ego</c>
/// re-derives the frame every frame. The normal is the mesh's stored normal at the vertex nearest the hit, in that
/// sub-part's frame (which carries its scale: compose with <see cref="DecalFrame.TryComposeOnScaledSurface"/>),
/// turned to face back along the ray.
/// </remarks>
internal static class PartRaycast
{
    /// <summary>A hit on one (sub-)part, in that part's local (asmb) frame.</summary>
    internal readonly record struct PartHit(Vehicle Vehicle, Part Part, double3 PositionLocal,
        double3 NormalLocal, double Distance);

    /// <summary>The nearest part hit of <paramref name="ray"/> (ego space) on any vehicle except EVA kittens.</summary>
    internal static bool TryHitAny(Camera camera, Ray ray, double maxDistance, out PartHit hit)
    {
        hit = default;
        var found = false;
        var best = maxDistance;
        if (Universe.CurrentSystem?.All.UnsafeAsList() is not { } all)
            return false;
        foreach (var astronomical in all)
        {
            // Debris included: the pick hits whatever is visible under the cursor.
            if (astronomical is not Vehicle vehicle || vehicle is KittenEva || vehicle.IsDisposed)
                continue;
            var centre = camera.GetPositionEgo(vehicle);
            if (centre.Length() - vehicle.BoundingSphereRadiusBody > best)
                continue;
            if (TryHit(vehicle, camera, ray, best, out var candidate))
            {
                best = candidate.Distance;
                hit = candidate;
                found = true;
            }
        }
        return found;
    }

    /// <summary>The nearest part hit of <paramref name="ray"/> (ego space) on one vehicle.</summary>
    internal static bool TryHit(Vehicle vehicle, Camera camera, Ray ray, double maxDistance, out PartHit hit)
    {
        hit = default;
        var vehicleMatrix = vehicle.GetMatrixAsmb2Ego(camera);
        if (!TryHitParts(vehicle.Parts.Parts, in vehicleMatrix, ray, maxDistance, out var part, out var position,
                out var normal, out var distance))
            return false;
        hit = new PartHit(vehicle, part, position, normal, distance);
        return true;
    }

    /// <summary>
    /// The nearest hit of <paramref name="ray"/> (ego space) on <paramref name="parts"/>, placed in ego space by
    /// <paramref name="matrixAsmb2Ego"/>: what <see cref="TryHit"/> does for a vehicle, for any craft (the vehicle
    /// editor's, with <c>VehicleEditingSpace.GetMatrixAsmb2Ego</c>). Position and normal are in the hit (sub-)part's
    /// local frame.
    /// </summary>
    internal static bool TryHitParts(ReadOnlySpan<Part> parts, in double4x4 matrixAsmb2Ego, Ray ray, double maxDistance,
        out Part hitPart, out double3 positionLocal, out double3 normalLocal, out double hitDistance)
    {
        hitPart = null!;
        positionLocal = normalLocal = default;
        hitDistance = 0;
        var found = false;
        var best = maxDistance;
        var vehicleMatrix = matrixAsmb2Ego;
        foreach (var part in parts)
        {
            if (!part.RayCastEgo(in vehicleMatrix, ray, out var distance, out _,
                    out var positionAsmb, out var normalAsmb, out _, out _,
                    out var closestSubPart, out _))
                continue;
            if (!(distance >= 0) || !(distance < best))
                continue;
            var normalLength = normalAsmb.Length();
            if (!double.IsFinite(normalLength) || normalLength <= 0)
                continue;
            var candidate = closestSubPart ?? part;
            var normal = normalAsmb / normalLength;
            // The game reports the mesh's stored vertex normal in the sub-part's own (possibly scaled or mirrored)
            // frame; make it face back along the ray, out of the surface the ray met.
            if (DecalFrame.TryToEgo(positionAsmb, normal, double3.Zero, candidate.MatrixAsmb2Ego(in vehicleMatrix),
                    out _, out var normalEgo, out _) && double3.Dot(normalEgo, ray.Direction) > 0)
                normal = -normal;
            best = distance;
            found = true;
            hitPart = candidate;
            positionLocal = positionAsmb;
            normalLocal = normal;
            hitDistance = distance;
        }
        return found;
    }

    /// <summary>Finds a part or sub-part of <paramref name="vehicle"/> by its runtime instance id; null once it is gone.</summary>
    internal static Part? FindPart(Vehicle vehicle, uint instanceId)
    {
        foreach (var part in vehicle.Parts.Parts)
            if (FindSubpart(part, instanceId) is { } found)
                return found;
        return null;
    }

    private static Part? FindSubpart(Part part, uint instanceId)
    {
        if (part.InstanceId == instanceId)
            return part;
        foreach (var child in part.SubParts)
            if (FindSubpart(child, instanceId) is { } found)
                return found;
        return null;
    }
}
