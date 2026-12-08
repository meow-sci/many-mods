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
        var found = false;
        var best = maxDistance;
        var vehicleMatrix = vehicle.GetMatrixAsmb2Ego(camera);
        foreach (var part in vehicle.Parts.Parts)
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
            var hitPart = closestSubPart ?? part;
            var normalLocal = normalAsmb / normalLength;
            // The game reports the mesh's stored vertex normal in the sub-part's own (possibly scaled or mirrored)
            // frame; make it face back along the ray, out of the surface the ray met.
            if (DecalFrame.TryToEgo(positionAsmb, normalLocal, double3.Zero, hitPart.MatrixAsmb2Ego(in vehicleMatrix),
                    out _, out var normalEgo, out _) && double3.Dot(normalEgo, ray.Direction) > 0)
                normalLocal = -normalLocal;
            best = distance;
            found = true;
            hit = new PartHit(vehicle, hitPart, positionAsmb, normalLocal, distance);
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
