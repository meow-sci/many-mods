using System;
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
