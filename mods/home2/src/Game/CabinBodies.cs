using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuUtilities.Memory;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The elevators' cabins in the game's own contact solver: a kinematic body each, of six plates, that goes where the cabin is drawn and at its
/// speed. Whatever is in one is stood on, pushed and carried by contacts alone, as by any other solid thing.
/// </summary>
/// <remarks>
/// The game knows no craft of this kind and needs to know none: it has loose bodies of its own in the solver (ground clutter) and passes over
/// what it does not find among its vehicles. Nothing pushes a kinematic body, so the drum does not feel what its cabins carry. A cabin
/// is only there while something loose is near it, or the contacts would keep the solver at work for ever.
/// All on the thread that solves the bubble, outside its parallel sections, but <see cref="BeforeOverlap"/>, which only reads.
/// </remarks>
internal static class CabinBodies
{
    /// <summary>A cabin is there for what comes this near to it, m, or could within a step.</summary>
    private const double NearM = 1.5;

    /// <summary>One solver's cabins, by their index.</summary>
    private sealed class Set(int count)
    {
        public readonly BodyHandle?[] Bodies = new BodyHandle?[count];

        /// <summary>The solver's bodies that cabins touch: what is loose. Not the drum, what is parked on it or a kitten on a ladder.</summary>
        public readonly HashSet<int> Loose = [];
    }

    private static readonly ConditionalWeakTable<Simulation, Set> Sets = [];
    private static readonly ConditionalWeakTable<NarrowPhase, Set> ByNarrowPhase = [];
    private static ElevatorCabin[]? _cabins;
    private static TypedIndex _shape;
    private static bool _hasShape;

    public static void Apply(Harmony harmony)
    {
        // The game's callbacks for its solver are inlined into it. This is the one place before them where a pair is known.
        Type phase = typeof(NarrowPhase<>).MakeGenericType(AccessTools.TypeByName("KSA.NarrowPhaseCallbacks") ?? throw new TypeLoadException("KSA.NarrowPhaseCallbacks not found"));
        var overlap = AccessTools.DeclaredMethod(phase, "HandleOverlap") ?? throw new MissingMethodException("NarrowPhase.HandleOverlap not found");
        harmony.Patch(overlap, prefix: new HarmonyMethod(typeof(CabinBodies), nameof(BeforeOverlap)));
    }

    /// <summary>At the simulation point: the one shape that all cabins of all drums have, in the game's registry for good.</summary>
    public static void MakeShape(DrumDims dims)
    {
        if (_hasShape) return;
        using ShapesUnlock unlock = ConstraintSim.UnlockShapes();
        CabinPlate[] plates = CabinPlate.All(dims.Elevators);
        unlock.BufferPool.Take(plates.Length, out Buffer<CompoundChild> children);
        for (int i = 0; i < plates.Length; i++)
        {
            Vec3 at = plates[i].Centre, size = plates[i].Size;
            var pose = new RigidPose(new Vector3((float)at.X, (float)at.Y, (float)at.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)plates[i].LeanRad));
            children[i] = new CompoundChild(pose, unlock.Shapes.Add(new Box((float)size.X, (float)size.Y, (float)size.Z)));
        }
        _shape = unlock.Shapes.Add(new Compound(children));
        _cabins = ElevatorCabin.All(dims);
        _hasShape = true;
    }

    /// <summary>How many cabins are in the solver of a drum's bubble now.</summary>
    public static int CountIn(PhysicsBubble? bubble)
    {
        if (bubble?.ConstraintSim is not { Simulation: { } solver } || !Sets.TryGetValue(solver, out Set? set)) return 0;
        int count = 0;
        foreach (BodyHandle? body in set.Bodies)
            if (body != null) count++;
        return count;
    }

    /// <summary>
    /// Before the solver looks or steps: puts each cabin where it is at the start of the step, moving as it will on average, or takes it away.
    /// </summary>
    public static void Place(ConstraintSim sim, BubblePark park, VehicleUpdateState drum, DrumInfo info, DrumDims dims, double now, double seconds)
    {
        if (!_hasShape || !ElevatorControl.TryPaths(info, out SledPath[] paths)) return;
        Simulation solver = sim.Simulation;
        if (!Sets.TryGetValue(solver, out Set? set))
        {
            Sets.Add(solver, set = new Set(_cabins!.Length));
            ByNarrowPhase.Add(solver.NarrowPhase, set);
        }
        set.Loose.Clear();
        foreach (ParkEntry entry in park.Entries.Values)
            if (IsLoose(entry)) set.Loose.Add(entry.Body.BepuHandles.Body.Value);

        BodyReference host = solver.Bodies[drum.BepuHandles.Body];
        double3 velocity = Double3Ex.FromBepu(host.Velocity.Linear), turning = Double3Ex.FromBepu(host.Velocity.Angular), at = Double3Ex.FromBepu(host.Pose.Position);
        doubleQuat body2Phys = DoubleQuatEx.FromBepu(host.Pose.Orientation), drum2Phys = doubleQuat.Concatenate(info.Drum2Body, body2Phys);
        foreach (ElevatorCabin cabin in _cabins!)
        {
            ref BodyHandle? handle = ref set.Bodies[cabin.Index];
            // The game empties a solver that it puts back into its pool, and hands out the same numbers again.
            if (handle is { } old && !(solver.Bodies.BodyExists(old) && solver.Bodies[old].Collidable.Shape.Packed == _shape.Packed)) handle = null;
            double corner = paths[cabin.Index].At(now).RadiusM;
            if (!IsWanted(park, cabin, dims, corner, seconds))
            {
                if (handle is { } gone) solver.Bodies.Remove(gone);
                handle = null;
                continue;
            }
            double speed = seconds > 0.0 ? (paths[cabin.Index].At(now + seconds).RadiusM - corner) / seconds : 0.0;
            (Vec3 across, Vec3 up, Vec3 away) = cabin.Axes;
            double3 from = (info.CentreBody + cabin.Middle(dims, corner).ToDouble3().Transform(info.Drum2Body)).Transform(body2Phys);
            double3 moving = velocity + double3.Cross(turning, from) - speed * up.ToDouble3().Transform(drum2Phys);
            var pose = new RigidPose((at + from).ToBepu(),
                doubleQuat.Concatenate(Convert.FromAxes(across.ToDouble3(), up.ToDouble3(), away.ToDouble3()), drum2Phys).ToBepu());
            var motion = new BodyVelocity(moving.ToBepu(), turning.ToBepu());
            if (handle is { } known)
            {
                BodyReference body = solver.Bodies[known];
                body.Pose = pose;
                body.Velocity = motion;
            }
            // Under 0: it never goes to sleep.
            else handle = solver.Bodies.Add(BodyDescription.CreateKinematic(pose, motion, _shape, new BodyActivityDescription(-1f)));
            Hits.Count(ref Hits.CabinPlaced);
        }
    }

    private static bool IsLoose(ParkEntry entry)
        => !entry.IsParked && !entry.IsHeld && !(entry.Body.IsKitten && entry.Body.LocomotionState.Mode == LocomotionMode.Ladder);

    private static bool IsWanted(BubblePark park, in ElevatorCabin cabin, DrumDims dims, double corner, double seconds)
    {
        foreach (ParkEntry entry in park.Entries.Values)
            if (IsLoose(entry) && cabin.Away(dims, entry.InDrum, corner)
                < entry.Body.GetReadOnlyProps().BoundingSphereRadiusBody + NearM + (entry.Slip + ElevatorControl.FastestMps(dims)) * Math.Min(seconds, 1.0)) return true;
        return false;
    }

    /// <summary>On the solver's threads, for every pair of bodies whose boxes meet: a cabin, the only kinematic body there is, touches only what is loose.</summary>
    private static bool BeforeOverlap(NarrowPhase __instance, CollidableReference a, CollidableReference b)
    {
        bool isA = a.Mobility == CollidableMobility.Kinematic;
        if (!isA && b.Mobility != CollidableMobility.Kinematic) return true;
        CollidableReference other = isA ? b : a;
        if (!ByNarrowPhase.TryGetValue(__instance, out Set? set)) return true;
        Hits.Count(ref Hits.CabinPairs);
        return other.Mobility == CollidableMobility.Dynamic && set.Loose.Contains(other.BodyHandle.Value);
    }
}
