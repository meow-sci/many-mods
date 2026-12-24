using System.Collections.Concurrent;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Home2.Game;

/// <summary>Where the drum part sits in the vehicle that holds it.</summary>
/// <param name="CentreBody">The drum's centre from the vehicle's centre of mass, in the vehicle's body frame.</param>
/// <param name="Drum2Body">The drum's axes in the vehicle's body frame.</param>
internal sealed record DrumInfo(Part Part, double3 CentreBody, doubleQuat Drum2Body);

/// <summary>
/// The vehicles that hold a drum part, whatever is docked to it. Refreshed on the main thread at the simulation point,
/// when no solver runs; the physics patches only read it.
/// </summary>
internal static class DrumIndex
{
    private static readonly ConcurrentDictionary<Vehicle, DrumInfo> Drums = new();

    public static bool IsEmpty => Drums.IsEmpty;

    public static ICollection<Vehicle> Vehicles => Drums.Keys;

    public static bool TryGet(Vehicle vehicle, out DrumInfo info) => Drums.TryGetValue(vehicle, out info!);

    public static void Clear() => Drums.Clear();

    public static void Refresh()
    {
        if (Universe.CurrentSystem is not { } system || Mod.Dims is not { } dims)
        {
            Drums.Clear();
            return;
        }
        foreach (Vehicle known in Drums.Keys)
            if (known.IsDisposed || !ReferenceEquals(known.System, system)) Drums.TryRemove(known, out _);
        foreach (Astronomical body in system.All.AsSpan())
        {
            if (body is not Vehicle { IsDisposed: false } vehicle) continue;
            if (Find(vehicle, dims.PartId) is not { } part)
            {
                Drums.TryRemove(vehicle, out _);
                continue;
            }
            var info = new DrumInfo(part, part.PositionVehicleAsmb - vehicle.CenterOfMassAsmb, part.Asmb2VehicleAsmb);
            if (!Drums.TryGetValue(vehicle, out DrumInfo? old) || old != info) Drums[vehicle] = info;
        }
    }

    private static Part? Find(Vehicle vehicle, string partId)
    {
        foreach (Part part in vehicle.Parts.Parts)
            if (part.Template.Id == partId) return part;
        return null;
    }
}
