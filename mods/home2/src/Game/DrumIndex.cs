using System.Collections.Concurrent;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>Where the drum part sits in the vehicle that holds it.</summary>
/// <param name="CentreBody">The drum's centre from the vehicle's centre of mass, in the vehicle's body frame.</param>
/// <param name="Drum2Body">The drum's axes in the vehicle's body frame.</param>
/// <param name="PartCount">Parts of the vehicle: another number means that something docked, left or broke off.</param>
/// <param name="Docked">Balls round whatever is docked at its ports, in the drum's frame. The same list while the parts are the same.</param>
internal sealed record DrumInfo(Part Part, double3 CentreBody, doubleQuat Drum2Body, int PartCount, IReadOnlyList<DockedBall> Docked)
{
    /// <summary>From the drum's frame to a camera's: where a view draws what stands still in the drum.</summary>
    public double4x4 ToEgo(Vehicle drum, Camera camera)
        => double4x4.CreateFromQuaternion(Drum2Body) * double4x4.CreateTranslation(Part.PositionVehicleAsmb) * drum.GetMatrixAsmb2Ego(camera);
}

/// <summary>A ball in the drum's frame that holds everything docked at one of its ports.</summary>
internal readonly record struct DockedBall(Vec3 Centre, double Radius);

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
            Drums.TryGetValue(vehicle, out DrumInfo? old);
            int count = vehicle.Parts.Parts.Length;
            var info = new DrumInfo(part, part.PositionVehicleAsmb - vehicle.CenterOfMassAsmb, part.Asmb2VehicleAsmb, count,
                old != null && old.PartCount == count ? old.Docked : FindDocked(part));
            if (old != info) Drums[vehicle] = info;
        }
    }

    private static List<DockedBall> FindDocked(Part drum)
    {
        var balls = new List<DockedBall>();
        foreach (Part port in drum.TreeChildren)
            // A locked sled counts with its ship; of a fixed port only what is docked to it does.
            foreach (Part ship in port.Template.Id == Mod.Dims?.Sleds.PartId ? [port] : port.TreeChildren)
            {
                double3 low = new(double.MaxValue), high = new(double.MinValue);
                Reach(ship, ref low, ref high);
                double3 centre = ((low + high) / 2.0 - drum.PositionVehicleAsmb).Transform(drum.Asmb2VehicleAsmb.Inverse());
                balls.Add(new DockedBall(centre.ToVec3(), (high - low).Length() / 2.0));
            }
        return balls;

        static void Reach(Part part, ref double3 low, ref double3 high)
        {
            (double3 min, double3 max) = part.BoundingBoxVehicleAsmb;
            low = double3.Min(low, min);
            high = double3.Max(high, max);
            foreach (Part child in part.TreeChildren) Reach(child, ref low, ref high);
        }
    }

    private static Part? Find(Vehicle vehicle, string partId)
    {
        foreach (Part part in vehicle.Parts.Parts)
            if (part.Template.Id == partId) return part;
        return null;
    }
}
