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
/// <param name="At">Null between the two.</param>
/// <param name="Goal">Where it is on its way to, also while it is held.</param>
/// <param name="Riders">Kittens and things in it.</param>
internal readonly record struct CabinView(ElevatorCabin Cabin, double FloorM, ElevatorStop? At, ElevatorStop? Goal, bool IsHeld, bool IsMoving, double SecondsLeft, int Riders);

/// <summary>What is under someone in a cabin or on its roof.</summary>
/// <param name="HeightM">Over it.</param>
/// <param name="Up">Away from it, in the drum's frame.</param>
/// <param name="Speed">Its velocity against the drum, in the drum's frame.</param>
internal readonly record struct CabinGround(double HeightM, Vec3 Up, Vec3 Speed);

/// <summary>
/// The elevators along the spokes of both ends: where each cabin is and goes. What is in one is carried by its floor and walls
/// (<see cref="CabinBodies"/>). Its ladders are the game's own, sub-parts that move with it, and the game looks up where the rungs are anew each
/// frame, so a kitten may hold on as well. The one thing to add there: at rest on a ladder the game freezes a kitten to the craft, and
/// that place has to move with the cabin.
/// </summary>
internal static class ElevatorControl
{
    /// <summary>A cabin on its way wakes what is parked in it or this near to it, m.</summary>
    private const double WakeM = 1.0;

    /// <summary>Over a cabin's roof, m: who is this low is judged by it.</summary>
    private const double RoofM = 2.5;

    /// <summary>Both ends' cabins, by <see cref="ElevatorCabin.Slot"/>.</summary>
    private sealed class State(Part drum, DrumDims dims)
    {
        public readonly ElevatorCabin[] Cabins = ElevatorCabin.All(dims);
        public readonly SledPath[] Paths = [.. ElevatorCabin.All(dims).Select(c => SledPath.Standing(new SledPose(dims.Elevators.RestRadiusM, c.AngleDeg)))];
        public readonly ElevatorStop?[] Goals = new ElevatorStop?[4 * dims.SpokeCount];
        public readonly bool[] Held = new bool[4 * dims.SpokeCount];

        /// <summary>By cabin, then along the wall.</summary>
        public readonly Part?[][] Ladders = [.. ElevatorCabin.All(dims).Select(c => Enumerable.Range(c.Index * CabinLadders.PerCabin, CabinLadders.PerCabin)
            .Select(i => drum.SubParts.ToArray().FirstOrDefault(s => s.Id == $"Ladder{c.End.Suffix}-{i}")).ToArray())];
    }

    /// <summary>The cabin a ladder belongs to and how it moves, by the ladder's part. For the bubble's thread.</summary>
    private readonly record struct Ride(DrumEnd End, SledPath Path);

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

    /// <summary>From the axis to the floor of a cabin, underneath, where it is drawn.</summary>
    /// <param name="cabin">Its slot, as everywhere here.</param>
    public static double CornerM(DrumInfo info, int cabin, double now) => Of(info).Paths[cabin].At(now).RadiusM;

    /// <summary>At full speed: half a cosine is pi/2 times the mean at its fastest.</summary>
    public static double FastestMps(DrumDims dims) => dims.Elevators.SpeedMps * Math.PI / 2.0;

    /// <summary>Once a frame at the simulation point: every drum's cabins are known before the solver's threads ask for them.</summary>
    public static void Frame()
    {
        if (DrumIndex.IsEmpty || Mod.Dims is not { } dims) return;
        CabinBodies.MakeShape(dims);
        foreach (Vehicle drum in DrumIndex.Vehicles)
            if (DrumIndex.TryGet(drum, out DrumInfo info)) Of(info);
    }

    /// <summary>The radius on which something at a place at the drum's floor stands in a cabin that is down there, or null.</summary>
    public static double? FloorAt(DrumInfo info, double x, double angle, double now)
    {
        DrumDims dims = Mod.Dims!;
        State state = Of(info);
        foreach (ElevatorCabin cabin in state.Cabins)
        {
            double corner = state.Paths[cabin.Slot].At(now).RadiusM, floor = corner - dims.Elevators.WallM,
                off = (cabin.End.TurnDeg(angle * 180.0 / Math.PI) - cabin.AngleDeg) * Math.PI / 180.0;
            Vec3 at = DrumFrame.FromCylindrical(new Cylindrical(x, floor / Math.Cos(off), angle));
            if (corner > dims.Elevators.RestRadiusM - 1.0 && Math.Cos(off) > 0.0 && cabin.Away(dims, at, corner) == 0.0) return floor / Math.Cos(off);
        }
        return null;
    }

    public static IEnumerable<CabinView> Views(Vehicle drum)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) return [];
        double now = Universe.GetElapsedSeconds();
        State state = Of(info);
        DrumDims dims = Mod.Dims!;
        Vec3[] bodies = [.. InsideSpawner.LooseIn(drum).Select(b => Readout.Of(b, drum).Position)];
        return state.Cabins.Select(c =>
        {
            SledPath path = state.Paths[c.Slot];
            double floor = path.At(now).RadiusM;
            bool moves = path.EndTime > now, isHeld = state.Held[c.Slot];
            ElevatorStop? at = moves ? null : Math.Abs(floor - dims.Elevators.RestRadiusM) < 0.01 ? ElevatorStop.Drum : Math.Abs(floor - dims.Elevators.TopRadiusM) < 0.01 ? ElevatorStop.Hub : null;
            return new CabinView(c, floor, at, moves || isHeld ? state.Goals[c.Slot] : null, isHeld, moves, Math.Max(0.0, path.EndTime - now), bodies.Count(b => c.Away(dims, b, floor) == 0.0));
        }).ToArray();
    }

    /// <summary>At the simulation point: sends a cabin to the hub or down to the drum's floor, with whatever is in it.</summary>
    public static void Send(Vehicle drum, int cabin, ElevatorStop goal)
    {
        State state = Find(drum, cabin);
        DrumDims dims = Mod.Dims!;
        double now = Universe.GetElapsedSeconds();
        SledPose start = state.Paths[cabin].At(now), to = start with { RadiusM = goal == ElevatorStop.Hub ? dims.Elevators.TopRadiusM : dims.Elevators.RestRadiusM };
        (state.Goals[cabin], state.Held[cabin]) = (goal, false);
        Take(state, cabin, SledPath.Plan(start, to, now, dims.Elevators.SpeedMps, 1.0));
    }

    /// <summary>Stops a cabin on its way, which it goes on with when this is asked again.</summary>
    /// <returns>Whether it is held now.</returns>
    public static bool Hold(Vehicle drum, int cabin)
    {
        State state = Find(drum, cabin);
        if (state.Held[cabin] && state.Goals[cabin] is { } goal)
        {
            Send(drum, cabin, goal);
            return false;
        }
        double now = Universe.GetElapsedSeconds();
        if (now >= state.Paths[cabin].EndTime) throw new InvalidOperationException($"Elevator {state.Cabins[cabin].Name} is not on its way");
        Take(state, cabin, state.Paths[cabin].Brake(now));
        return state.Held[cabin] = true;
    }

    /// <summary>Stops a cabin where it is and forgets where it was going.</summary>
    public static void Stop(Vehicle drum, int cabin)
    {
        State state = Find(drum, cabin);
        double now = Universe.GetElapsedSeconds();
        if (now < state.Paths[cabin].EndTime) Take(state, cabin, state.Paths[cabin].Brake(now));
        (state.Goals[cabin], state.Held[cabin]) = (null, false);
    }

    private static State Find(Vehicle drum, int cabin)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        State state = Of(info);
        return cabin >= 0 && cabin < state.Cabins.Length ? state : throw new ArgumentException($"there is no elevator at {cabin}");
    }

    private static void Take(State state, int cabin, SledPath path)
    {
        state.Paths[cabin] = path;
        foreach (Part? ladder in state.Ladders[cabin])
            if (ladder != null) Rides[ladder.InstanceId] = new Ride(state.Cabins[cabin].End, path);
    }

    // ---- the bubble's thread ------------------------------------------------------------------------

    /// <summary>Where each cabin is and goes, by its slot.</summary>
    public static bool TryPaths(DrumInfo info, out SledPath[] paths)
    {
        bool known = States.TryGetValue(info.Part, out State? state);
        paths = known ? state!.Paths : [];
        return known;
    }

    /// <summary>What a body stands on in a cabin or on its roof; false for one that is in none.</summary>
    /// <param name="inDrum">Its centre of mass in the drum's frame.</param>
    public static bool TryStandIn(DrumInfo info, DrumDims dims, Vec3 inDrum, double time, out CabinGround ground)
    {
        ground = default;
        if (Math.Abs(inDrum.X) < dims.Elevators.CabinX || Math.Abs(inDrum.X) > dims.Elevators.CabinX + dims.Elevators.DepthM || !States.TryGetValue(info.Part, out State? state)) return false;
        foreach (ElevatorCabin cabin in state.Cabins)
        {
            SledPath path = state.Paths[cabin.Slot];
            double corner = path.At(time).RadiusM;
            // A place on the roof is as far from the cabin as it is high.
            double high = cabin.PointOf(dims, inDrum, corner).In, over = high - dims.Elevators.HeightM;
            if (over >= RoofM || cabin.Away(dims, inDrum, corner) > Math.Max(over, 0.0) + 1e-6) continue;
            Vec3 up = cabin.Axes.Up;
            ground = new CabinGround(over > 0.0 ? over : high - dims.Elevators.WallM, up, path.EndTime > time ? -path.SpeedAt(time) * up : Vec3.Zero);
            return true;
        }
        return false;
    }

    /// <summary>Whether a cabin on its way has a body in it or is about to run into it.</summary>
    public static bool IsInTheWay(DrumInfo info, DrumDims dims, Vec3 inDrum, double radius, double from, double to)
    {
        if (Math.Abs(inDrum.X) < dims.Elevators.InnerX - radius - WakeM || !States.TryGetValue(info.Part, out State? state)) return false;
        double reach = radius + WakeM + FastestMps(dims) * (to - from);
        foreach (ElevatorCabin cabin in state.Cabins)
        {
            SledPath path = state.Paths[cabin.Slot];
            if (path.EndTime > from && cabin.Away(dims, inDrum, path.At(from).RadiusM) < reach) return true;
        }
        return false;
    }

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
        kitten.LadderParkOffsetHostBody += new double3(0, moved * Math.Cos(a), moved * Math.Sin(a)).Transform(info.ToBody(ride.End));
        Hits.Count(ref Hits.RiderCarried);
    }

    private static State Of(DrumInfo info) => States.GetValue(info.Part, static part => new State(part, Mod.Dims!));
}
