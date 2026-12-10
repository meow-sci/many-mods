using System;
using System.Collections.Generic;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// Finds Floaty pods and loose tins among the current system's vehicles, and converts between a pod's own
/// assembly frame (the frame of <see cref="CabinLayout"/> and the colliders) and the world. Main thread only.
/// </summary>
internal static class Pods
{
    /// <summary>
    /// A loaded part template, or null. <c>ModLibrary.TryGet</c> has no case for part templates (it answers false for
    /// every id), so this asks <c>ModLibrary.Get</c>, which throws for an id that is not loaded.
    /// </summary>
    public static PartTemplate? Template(string id)
    {
        try { return ModLibrary.Get<PartTemplate>(id); }
        catch (NullReferenceException) { return null; }
    }

    /// <summary>The pod part of a vehicle that carries a Floaty pod, or null.</summary>
    public static Part? FindPod(Vehicle vehicle)
    {
        if (vehicle.IsDisposed)
            return null;
        var parts = vehicle.Parts.Parts;
        for (int i = 0; i < parts.Length; i++)
        {
            if (string.Equals(parts[i].Template.Id, CabinLayout.PodPartId, StringComparison.Ordinal))
                return parts[i];
        }
        return null;
    }

    /// <summary>Whether a part tree holds the Floaty interior (the cabin drawn from outside).</summary>
    public static bool HasInterior(PartTree tree)
    {
        var parts = tree.Parts;
        for (int i = 0; i < parts.Length; i++)
        {
            if (string.Equals(parts[i].Template.Id, CabinLayout.InteriorPartId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>Whether a vehicle is one loose tin (one part, a sardine template).</summary>
    public static bool IsSardine(Vehicle vehicle)
    {
        if (vehicle.IsDisposed)
            return false;
        var parts = vehicle.Parts.Parts;
        if (parts.Length != 1)
            return false;
        var id = parts[0].Template.Id;
        return string.Equals(id, CabinLayout.SardinePartIdA, StringComparison.Ordinal)
               || string.Equals(id, CabinLayout.SardinePartIdB, StringComparison.Ordinal);
    }

    /// <summary>Every vehicle of the current system carrying a Floaty pod, and every loose tin.</summary>
    public static void Collect(List<Vehicle> pods, List<Vehicle> sardines)
    {
        pods.Clear();
        sardines.Clear();
        if (Universe.CurrentSystem is not { } system)
            return;
        var all = system.All.AsSpan();
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is not Vehicle { IsDisposed: false } vehicle)
                continue;
            if (IsSardine(vehicle))
                sardines.Add(vehicle);
            else if (FindPod(vehicle) != null)
                pods.Add(vehicle);
        }
    }

    /// <summary>
    /// A point given in the pod part's assembly frame, as an offset from the vehicle's centre of mass in the
    /// vehicle's body frame (the vehicle's assembly axes; <see cref="Vehicle.Body2Cce"/> turns it to the world).
    /// </summary>
    public static double3 PodToBody(Vehicle vehicle, Part pod, double3 pointPod) =>
        pod.PositionVehicleAsmb + pointPod.Transform(pod.Asmb2VehicleAsmb) - vehicle.CenterOfMassAsmb;

    /// <summary>Where another vehicle's centre of mass is, in the pod part's assembly frame.</summary>
    public static double3 WorldToPod(Vehicle vehicle, Part pod, Vehicle other)
    {
        var offsetCce = other.GetPositionEcl() - vehicle.GetPositionEcl();
        var body = offsetCce.Transform(doubleQuat.Inverse(vehicle.Body2Cce));
        var vehicleAsmb = body + vehicle.CenterOfMassAsmb - pod.PositionVehicleAsmb;
        return vehicleAsmb.Transform(doubleQuat.Inverse(pod.Asmb2VehicleAsmb));
    }

    /// <summary>The pod vehicle nearest a tin, within <paramref name="maxDistance"/> metres, or null.</summary>
    public static Vehicle? NearestPod(Vehicle sardine, List<Vehicle> pods, double maxDistance)
    {
        Vehicle? best = null;
        var bestDistance = maxDistance;
        var position = sardine.GetPositionEcl();
        foreach (var pod in pods)
        {
            var distance = (pod.GetPositionEcl() - position).Length();
            if (distance < bestDistance)
            {
                best = pod;
                bestDistance = distance;
            }
        }
        return best;
    }
}
