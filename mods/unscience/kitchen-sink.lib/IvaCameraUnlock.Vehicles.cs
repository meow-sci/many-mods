using KSA;

namespace MeowSci.KsaAbstractions;

// The shared IVA camera (shared/IvaCamera) asks each consumer how to find a vehicle by id.
public static partial class IvaCameraUnlock
{
    private static partial Vehicle? FindVehicle(string vehicleId) => VehicleProvider.FindVehicle(vehicleId);
}
