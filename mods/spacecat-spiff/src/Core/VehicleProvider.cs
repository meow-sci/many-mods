using System.Collections.Generic;
using System.Linq;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>The vehicles in the current system (this mod's own copy; mods share no code).</summary>
internal static class VehicleProvider
{
    /// <summary>Every vehicle in the current system, debris included when asked (KSA 5402 sheds part fragments as
    /// real vehicles).</summary>
    public static List<Vehicle> GetAllVehicles(bool includeDebris = false) =>
        Universe.CurrentSystem?.All.UnsafeAsList()
            .OfType<Vehicle>()
            .Where(v => includeDebris || !v.IsDebris)
            .ToList() ?? new List<Vehicle>();
}
