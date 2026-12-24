using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>Someone in a cabin under way: how it stood on the cabin's first floor. Read by the bubble's thread.</summary>
/// <param name="Standing">Its attitude in the drum's frame as it would be on that floor.</param>
internal sealed record Rider(ElevatorCabin Cabin, SledPath Path, CabinPoint Place, doubleQuat Standing);

/// <summary>A cabin as the window and tests see it.</summary>
/// <param name="FloorM">From the axis to its first floor.</param>
internal readonly record struct CabinView(ElevatorCabin Cabin, double FloorM, bool IsMoving, bool GoesUp, double SecondsLeft, int Riders);

/// <summary>
/// The elevators along the spokes of the docking end. The cabins are a picture without contacts; who stands in one when it sets off is
/// carried by the bubble's thread as a sled is, and let go where it arrives.
/// </summary>
internal static class ElevatorControl
{
    /// <summary>What is bigger does not ride along.</summary>
    private const double LargestRiderM = 1.5;

    private sealed class State(DrumDims dims)
    {
        public readonly ElevatorCabin[] Cabins = ElevatorCabin.All(dims);
        public readonly SledPath[] Paths = [.. ElevatorCabin.All(dims).Select(c => SledPath.Standing(new SledPose(dims.FloorRadiusM, c.AngleDeg)))];
    }

    private static readonly ConditionalWeakTable<Part, State> States = [];
    private static readonly ConcurrentDictionary<Vehicle, Rider> Riders = new();

    public static void Reset()
    {
        States.Clear();
        Riders.Clear();
    }

    /// <summary>From the axis to the corner of a cabin, where it is drawn.</summary>
    public static double CornerM(DrumInfo info, int cabin, double now) => Of(info).Paths[cabin].At(now).RadiusM;

    public static IEnumerable<CabinView> Views(Vehicle drum)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) return [];
        double now = Universe.GetElapsedSeconds();
        State state = Of(info);
        return state.Cabins.Select(c =>
        {
            SledPath path = state.Paths[c.Index];
            return new CabinView(c, path.At(now).RadiusM, path.EndTime > now, path.End.RadiusM < Mod.Dims!.FloorRadiusM / 2.0,
                Math.Max(0.0, path.EndTime - now), Riders.Values.Count(r => r.Path == path));
        }).ToArray();
    }

    /// <summary>At the simulation point: sends a cabin up to the deck or down to the floor with all who stand in it.</summary>
    /// <returns>How many ride along.</returns>
    public static int Send(Vehicle drum, int cabin, bool up)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info) || Mod.Dims is not { } dims) throw new ArgumentException($"{drum.Id} holds no drum");
        State state = Of(info);
        if (cabin < 0 || cabin >= state.Cabins.Length) throw new ArgumentException($"there is no cabin {cabin}");
        double now = Universe.GetElapsedSeconds();
        ElevatorCabin at = state.Cabins[cabin];
        SledPath old = state.Paths[cabin];
        SledPose start = old.At(now), to = start with { RadiusM = up ? dims.Elevators.TopRadiusM : dims.FloorRadiusM };
        SledPath path = state.Paths[cabin] = SledPath.Plan(start, to, now, dims.Elevators.SpeedMps, 1.0);
        int count = 0;
        foreach (Vehicle body in Around(drum))
        {
            // One who is on the way already keeps its place, found anew it would drift.
            if (Riders.TryGetValue(body, out Rider? rides))
            {
                if (rides.Path != old) continue;
                Riders[body] = rides with { Path = path };
                count++;
                continue;
            }
            if (body.BoundingSphereRadiusBody > LargestRiderM || !TryPlace(drum, info, body, out Vec3 place, out doubleQuat body2Drum)) continue;
            CabinPoint found = CabinPoint.Of(dims, place, at.AngleDeg, start.RadiusM);
            if (!ElevatorRide.IsInside(dims.Elevators, found, at.Side)) continue;
            double turned = ElevatorRide.Turned(dims.Elevators, start.RadiusM);
            Riders[body] = new Rider(at, path, ElevatorRide.Unshift(found, turned), doubleQuat.Concatenate(body2Drum, TurnOver(at, -turned)));
            count++;
        }
        return count;
    }

    /// <summary>Once a frame at the simulation point: who has arrived is on its own feet again.</summary>
    public static void Frame()
    {
        if (Riders.IsEmpty) return;
        double now = Universe.GetElapsedSeconds();
        // A moment longer, so that the last thing the bubble's thread does is to put it exactly at the end.
        foreach (var (body, rider) in Riders)
            if (body.IsDisposed || now > rider.Path.EndTime + 0.2) Riders.TryRemove(body, out _);
    }

    // ---- the bubble's thread ------------------------------------------------------------------------

    public static Rider? RiderOf(VehicleUpdateState body) => Riders.IsEmpty ? null : Riders.GetValueOrDefault(body.ReadOnlyVehicle);

    /// <summary>Which way is up for a rider, in the drum's frame.</summary>
    public static Vec3 UpOf(Rider rider, double time)
    {
        double turn = ElevatorRide.Turned(Mod.Dims!.Elevators, rider.Path.At(time).RadiusM) * Math.PI / 2.0, a = rider.Cabin.AngleDeg * Math.PI / 180.0;
        return new Vec3(-Math.Sin(turn), -Math.Cos(turn) * Math.Cos(a), -Math.Cos(turn) * Math.Sin(a));
    }

    /// <summary>Freezes a rider to the drum where the cabin has it at this time.</summary>
    public static void Place(ParkEntry entry, Rider rider, DrumInfo info, double time)
    {
        DrumDims dims = Mod.Dims!;
        double corner = rider.Path.At(time).RadiusM, turned = ElevatorRide.Turned(dims.Elevators, corner);
        double3 centre = ElevatorRide.Shift(rider.Place, turned).InDrum(dims, rider.Cabin.AngleDeg, corner).ToDouble3();
        entry.Offset = info.CentreBody + centre.Transform(info.Drum2Body);
        entry.Body2Drum = doubleQuat.Concatenate(doubleQuat.Concatenate(rider.Standing, TurnOver(rider.Cabin, turned)), info.Drum2Body);
    }

    /// <summary>About the edge between the floors, from "up is to the axis" to "up is out of the end".</summary>
    private static doubleQuat TurnOver(ElevatorCabin cabin, double turned)
    {
        double a = cabin.AngleDeg * Math.PI / 180.0;
        // (0, -cos, -sin) to (-1, 0, 0) about their cross product.
        return doubleQuat.CreateFromAxisAngle(new double3(0, Math.Sin(a), -Math.Cos(a)), turned * Math.PI / 2.0);
    }

    private static State Of(DrumInfo info) => States.GetValue(info.Part, static _ => new State(Mod.Dims!));

    private static IEnumerable<Vehicle> Around(Vehicle drum)
        => InsideSpawner.Worker(drum).Bubble is { } bubble
            ? ParkPatches.VehiclesOf(bubble).Select(v => v.ReadOnlyVehicle).Where(v => v != drum && !v.IsDisposed).ToArray() : [];

    private static bool TryPlace(Vehicle drum, DrumInfo info, Vehicle body, out Vec3 place, out doubleQuat body2Drum)
    {
        ReadOnlyPhysicsStates b = body.GetPhysicsStates(), d = drum.GetPhysicsStates();
        place = default;
        body2Drum = doubleQuat.Identity;
        if (b.Origin.BubFrame != d.Origin.BubFrame || b.Origin.Parent != d.Origin.Parent) return false;
        doubleQuat toDrum = doubleQuat.Concatenate(d.Kinematic.Body2Phys.Inverse(), info.Drum2Body.Inverse());
        double3 from = b.Kinematic.PositionPhys - d.Kinematic.PositionPhys + (b.Origin.PositionBub - d.Origin.PositionBub);
        place = (from.Transform(d.Kinematic.Body2Phys.Inverse()) - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
        body2Drum = doubleQuat.Concatenate(b.Kinematic.Body2Phys, toDrum);
        return true;
    }
}
