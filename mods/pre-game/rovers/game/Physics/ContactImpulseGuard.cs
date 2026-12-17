using BepuPhysics;

namespace MeowSci.PreGame.Rovers;

/// <summary>Checks the cached constraint before Bepu reads its impulse through unmanaged buffers.</summary>
internal static class ContactImpulseGuard
{
    private static int _rejected;
    internal static int Rejected => Volatile.Read(ref _rejected);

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

    private static bool IsLive(Solver solver, ConstraintHandle handle, ConstraintLocation location)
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
