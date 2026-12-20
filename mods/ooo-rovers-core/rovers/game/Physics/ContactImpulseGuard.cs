using BepuPhysics;
using BepuPhysics.CollisionDetection;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Protects terrain-contact storage and reads of Bepu's pooled constraint buffers.</summary>
internal static class ContactImpulseGuard
{
    private static int _rejected;
    internal static int Rejected => Volatile.Read(ref _rejected);

    // AddVehicle runs on the bubble owner before dispatch. The new handle is either recycled or the next
    // sequential id. KSA immediately indexes the impulse array and later adds terrain flags from manifold
    // workers. Reserve both here so no worker can grow the shared bit set through the simulation's pool.
    internal static void BeforeAddVehicle(KSA.ConstraintSim __instance)
    {
        int capacity = __instance.Simulation.Bodies.HandlePool.HighestPossiblyClaimedId + 2;
        __instance.BodyHasFreshTerrainContact.EnsureCapacity(capacity, __instance.BufferPool);
        __instance.BodyTerrainAccumulatedImpulse.EnsureBodyCapacity(capacity);
    }

    internal static bool BeforeRead(Solver __instance, ConstraintHandle constraintHandle, ref float __result)
    {
        var locations = __instance.HandleToConstraint;
        if (locations.Allocated && (uint)constraintHandle.Value < (uint)locations.Length)
        {
            var location = locations[constraintHandle.Value];
#if RECOVERY_TEST
            RecoveryTestProbe.BeforeImpulseRead(__instance, ref location);
#endif
            if (IsLive(__instance, constraintHandle, location)) return true;
        }

        // KSA can still process the current contact. There is no previous impulse for this constraint.
        __result = 0f;
        Interlocked.Increment(ref _rejected);
        return false;
    }

    // Setting Awake to false traverses every constraint and sleeps the entire connected component.
    // Only a live contact with a static can support the rover without involving another body.
    internal static bool CanSleepAlone(Solver solver, BodyReference body)
    {
        var constraints = body.Constraints;
        var locations = solver.HandleToConstraint;
        for (int i = 0; i < constraints.Count; i++)
        {
            var handle = constraints[i].ConnectingConstraintHandle;
            if (!locations.Allocated || (uint)handle.Value >= (uint)locations.Length) return false;
            var location = locations[handle.Value];
            if (location.SetIndex != 0 || !IsLive(solver, handle, location)
                || !NarrowPhase.IsContactConstraintType(location.TypeId)
                || solver.TypeProcessors[location.TypeId].BodiesPerConstraint != 1) return false;
        }
        return true;
    }

    internal static bool IsLive(Solver solver, ConstraintHandle handle, ConstraintLocation location)
    {
        if (!solver.Sets.Allocated || (uint)location.SetIndex >= (uint)solver.Sets.Length) return false;
        ref var set = ref solver.Sets[location.SetIndex];
        if (!set.Allocated || (uint)location.BatchIndex >= (uint)set.Batches.Count) return false;
        ref var batch = ref set.Batches[location.BatchIndex];
        if (!batch.TypeIndexToTypeBatchIndex.Allocated || (uint)location.TypeId >= (uint)batch.TypeIndexToTypeBatchIndex.Length)
            return false;
        int typeBatchIndex = batch.TypeIndexToTypeBatchIndex[location.TypeId];
        if (!batch.TypeBatches.Span.Allocated || (uint)typeBatchIndex >= (uint)batch.TypeBatches.Count) return false;
        ref var typeBatch = ref batch.TypeBatches[typeBatchIndex];
        int index = location.IndexInTypeBatch;
        return typeBatch.TypeId == location.TypeId && typeBatch.AccumulatedImpulses.Allocated
            && typeBatch.IndexToHandle.Allocated && (uint)index < (uint)typeBatch.ConstraintCount
            && (uint)index < (uint)typeBatch.IndexToHandle.Length && typeBatch.IndexToHandle[index].Value == handle.Value
            && (uint)location.TypeId < (uint)solver.TypeProcessors.Length && solver.TypeProcessors[location.TypeId] != null;
    }
}
