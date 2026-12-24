using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>A cabin as the window and tests see it.</summary>
/// <param name="FloorM">From the axis to its floor.</param>
/// <param name="Riders">Kittens on its ladders.</param>
internal readonly record struct CabinView(ElevatorCabin Cabin, double FloorM, bool IsMoving, bool GoesUp, double SecondsLeft, int Riders);

/// <summary>
/// The elevators along the spokes of the docking end. A cabin is a picture without contacts, but its ladders are the game's own: they are
/// sub-parts that move with it, and the game looks up where the rungs are anew each frame. So a kitten that holds on rides along. The
/// one thing to add: at rest on a ladder the game freezes a kitten to the craft, and that place has to move with the cabin.
/// </summary>
internal static class ElevatorControl
{
    /// <summary>Time for those in a cabin to take hold before it sets off, s.</summary>
    private const double GraspSeconds = 1.5;

    private sealed class State(Part drum, DrumDims dims)
    {
        public readonly ElevatorCabin[] Cabins = ElevatorCabin.All(dims);
        public readonly SledPath[] Paths = [.. ElevatorCabin.All(dims).Select(c => SledPath.Standing(new SledPose(dims.FloorRadiusM, c.AngleDeg)))];

        /// <summary>By cabin, then along the wall.</summary>
        public readonly Part?[] Ladders = [.. Enumerable.Range(0, dims.SpokeCount * 2 * CabinLadders.PerCabin)
            .Select(i => drum.SubParts.ToArray().FirstOrDefault(s => s.Id == $"Ladder-{i}"))];
    }

    /// <summary>The cabin a ladder belongs to and how it moves, by the ladder's part. For the bubble's thread.</summary>
    private readonly record struct Ride(SledPath Path);

    private sealed class LastPlace { public double CornerM; }

    private static readonly ConditionalWeakTable<Part, State> States = [];
    private static readonly ConcurrentDictionary<uint, Ride> Rides = new();
    private static readonly ConditionalWeakTable<VehicleUpdateState, LastPlace> Held = [];

    public static void Reset()
    {
        States.Clear();
        Rides.Clear();
        Held.Clear();
    }

    /// <summary>From the axis to the floor of a cabin, where it is drawn.</summary>
    public static double CornerM(DrumInfo info, int cabin, double now) => Of(info).Paths[cabin].At(now).RadiusM;

    public static IEnumerable<CabinView> Views(Vehicle drum)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) return [];
        double now = Universe.GetElapsedSeconds();
        State state = Of(info);
        Part?[] held = [.. Kittens(drum).Select(k => k.LadderHostPart)];
        return state.Cabins.Select(c =>
        {
            SledPath path = state.Paths[c.Index];
            return new CabinView(c, path.At(now).RadiusM, path.EndTime > now, path.End.RadiusM < Mod.Dims!.FloorRadiusM / 2.0,
                Math.Max(0.0, path.EndTime - now), LaddersOf(state, c.Index).Count(l => l != null && held.Contains(l)));
        }).ToArray();
    }

    /// <summary>
    /// At the simulation point: sends a cabin up to the deck or down to the floor. Kittens who stand in it and hold on to nothing take
    /// hold of a free ladder first.
    /// </summary>
    /// <returns>How many ride along.</returns>
    public static int Send(Vehicle drum, int cabin, bool up)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info) || Mod.Dims is not { } dims) throw new ArgumentException($"{drum.Id} holds no drum");
        State state = Of(info);
        if (cabin < 0 || cabin >= state.Cabins.Length) throw new ArgumentException($"there is no cabin {cabin}");
        double now = Universe.GetElapsedSeconds();
        ElevatorCabin at = state.Cabins[cabin];
        SledPose start = state.Paths[cabin].At(now), to = start with { RadiusM = up ? dims.Elevators.TopRadiusM : dims.FloorRadiusM };

        List<KittenEva> kittens = [.. Kittens(drum)];
        List<Part> free = [.. LaddersOf(state, cabin).OfType<Part>().Where(l => kittens.TrueForAll(k => k.LadderHostPart != l))];
        int riders = CabinLadders.PerCabin - free.Count;
        double wait = 0.0;
        foreach (KittenEva kitten in kittens)
        {
            if (free.Count == 0 || kitten.LadderHostPart != null || PlaceOf(drum, info, kitten) is not { } place) continue;
            CabinPoint found = CabinPoint.Of(dims, place, at.AngleDeg, start.RadiusM);
            if (!CabinLadders.IsInside(dims.Elevators, found, at.Side)) continue;
            Part ladder = free.MinBy(l => Math.Abs(CabinPoint.Of(dims, l.PositionParentAsmb.ToVec3(), at.AngleDeg, start.RadiusM).Out - found.Out))!;
            free.Remove(ladder);
            kitten.RequestLadderAttach(drum.Id, ladder.InstanceId, (float)CabinLadders.RungAt(found.In));
            wait = GraspSeconds;
            riders++;
        }
        SledPath path = state.Paths[cabin] = SledPath.Plan(start, to, now + wait, dims.Elevators.SpeedMps, 1.0);
        foreach (Part? ladder in LaddersOf(state, cabin))
            if (ladder != null) Rides[ladder.InstanceId] = new Ride(path);
        return riders;
    }

    // ---- the bubble's thread ------------------------------------------------------------------------

    /// <summary>
    /// A kitten at rest on a ladder is frozen to the drum: takes the place it is frozen to along with the cabin, to where that is at the
    /// end of this frame, which is where the next one looks for its rung.
    /// </summary>
    public static void Carry(VehicleUpdateState kitten, DrumInfo info, double from, double to)
    {
        if (Rides.IsEmpty || !kitten.IsKitten) return;
        ref LocomotionState state = ref kitten.LocomotionState;
        if (state.Mode != LocomotionMode.Ladder || !state.LadderParked || !Rides.TryGetValue(state.LadderHostPartInstanceId, out Ride ride))
        {
            Held.Remove(kitten);
            return;
        }
        if (!Held.TryGetValue(kitten, out LastPlace? last)) Held.Add(kitten, last = new LastPlace { CornerM = ride.Path.At(from).RadiusM });
        SledPose next = ride.Path.At(to);
        double moved = next.RadiusM - last.CornerM, a = next.AngleDeg * Math.PI / 180.0;
        if (moved == 0.0) return;
        last.CornerM = next.RadiusM;
        kitten.LadderParkOffsetHostBody += new double3(0, moved * Math.Cos(a), moved * Math.Sin(a)).Transform(info.Drum2Body);
        Hits.Count(ref Hits.RiderCarried);
    }

    private static IEnumerable<Part?> LaddersOf(State state, int cabin) => state.Ladders.Skip(cabin * CabinLadders.PerCabin).Take(CabinLadders.PerCabin);

    private static State Of(DrumInfo info) => States.GetValue(info.Part, static part => new State(part, Mod.Dims!));

    private static IEnumerable<KittenEva> Kittens(Vehicle drum)
        => InsideSpawner.Worker(drum).Bubble is { } bubble
            ? ParkPatches.VehiclesOf(bubble).Select(v => v.ReadOnlyVehicle).OfType<KittenEva>().Where(v => !v.IsDisposed).ToArray() : [];

    private static Vec3? PlaceOf(Vehicle drum, DrumInfo info, Vehicle body)
    {
        ReadOnlyPhysicsStates b = body.GetPhysicsStates(), d = drum.GetPhysicsStates();
        if (b.Origin.BubFrame != d.Origin.BubFrame || b.Origin.Parent != d.Origin.Parent) return null;
        double3 from = b.Kinematic.PositionPhys - d.Kinematic.PositionPhys + (b.Origin.PositionBub - d.Origin.PositionBub);
        return (from.Transform(d.Kinematic.Body2Phys.Inverse()) - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
    }
}
