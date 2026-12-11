using System;
using Brutal.Numerics;
using KSA;

namespace MeowSci.KsaAbstractions;

// The shared IVA camera (shared/IvaCamera) asks each consumer how to find a vehicle by id.
public static partial class IvaCameraUnlock
{
    /// <summary>The vehicle with this id, debris included, or null when none or more than one has it.</summary>
    private static partial Vehicle? FindVehicle(string vehicleId)
    {
        if (Universe.CurrentSystem is not { } system)
            return null;
        Vehicle? match = null;
        var all = system.All.AsSpan();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is not Vehicle vehicle || !string.Equals(vehicle.Id, vehicleId, StringComparison.Ordinal))
                continue;
            if (match != null)
                return null;
            match = vehicle;
        }
        return match;
    }
}

// Floaty's own addition to its copy of the shared IVA camera: put the unlocked camera at a point of a cabin.
public static partial class IvaCameraUnlock
{
    /// <summary>Moves the unlocked camera to <paramref name="point"/> of <paramref name="cabin"/>'s assembly frame,
    /// looking at <paramref name="target"/> with <paramref name="up"/> up. False when the camera is not unlocked
    /// on the cabin's vessel.</summary>
    public static bool PlaceInCabin(Part cabin, (double X, double Y, double Z) point,
        (double X, double Y, double Z) target, (double X, double Y, double Z) up)
    {
        if (_active is not { } active || !ReferenceEquals(cabin.Tree, active.Vehicle.Parts))
            return false;
        var vehicle = active.Vehicle;
        var position = new double3(point.X, point.Y, point.Z);
        var cabin2Cce = vehicle.Asmb2Cce * cabin.Asmb2VehicleAsmb;
        var forward = double3.Transform(new double3(target.X, target.Y, target.Z) - position, cabin2Cce);
        var upCce = double3.Transform(new double3(up.X, up.Y, up.Z), cabin2Cce);
        var camera = active.Camera;
        camera.PositionCce = double3.Transform(vehicle.PosAsmbToBody(cabin.PositionVehicleAsmbOffset(position)),
            vehicle.Body2Cce);
        var rotation = KSA.Camera.LookAtRotation(forward.Normalized(), upCce.Normalized());
        active.RestorePose(camera.LocalPosition, doubleQuat.Inverse(vehicle.Body2Cce) * rotation);
        return true;
    }
}
