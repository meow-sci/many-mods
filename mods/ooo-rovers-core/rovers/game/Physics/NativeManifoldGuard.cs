using System.Numerics;
using System.Reflection;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Keep malformed contact points out of KSA's final pair callback and the solver.</summary>
internal static partial class NativeManifoldGuard
{
    private static int _rejectedManifolds, _rejectedContacts;
    internal static bool Installed { get; private set; }
    internal static int RejectedManifolds => Volatile.Read(ref _rejectedManifolds);
    internal static int RejectedContacts => Volatile.Read(ref _rejectedContacts);

    internal static void Install(Harmony harmony, Action<MethodBase, MethodInfo> remember)
    {
        // KSA's callback is aggressively inlined. Patch its caller after child contact reduction, and only
        // its two value-type specializations for KSA. Other Bepu simulations have different callback types.
        var callbacks = typeof(ConstraintSim).Assembly.GetType("KSA.NarrowPhaseCallbacks", throwOnError: true)!;
        var narrow = typeof(NarrowPhase<>).MakeGenericType(callbacks);
        var method = narrow.GetMethod("UpdateConstraintsForPair", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingMethodException(narrow.FullName, "UpdateConstraintsForPair");
        InstallFor(typeof(ConvexContactManifold), nameof(BeforeConvex));
        InstallFor(typeof(NonconvexContactManifold), nameof(BeforeNonconvex));
        Installed = true;

        void InstallFor(Type manifold, string name)
        {
            var target = method.MakeGenericMethod(manifold);
            var patch = AccessTools.Method(typeof(NativeManifoldGuard), name);
            harmony.Patch(target, prefix: new HarmonyMethod(patch));
            remember(target, patch);
        }
    }

    private static bool BeforeConvex(CollidablePair __1, ref ConvexContactManifold __2)
    {
        if (__2.Count == 0) return true;
        __2.Count = Compact(ref __2, __1.B.Mobility == CollidableMobility.Static || Finite(__2.OffsetB));
        return __2.Count > 0;
    }

    private static bool BeforeNonconvex(CollidablePair __1, ref NonconvexContactManifold __2)
    {
        if (__2.Count == 0) return true;
        __2.Count = Compact(ref __2, __1.B.Mobility == CollidableMobility.Static || Finite(__2.OffsetB));
        return __2.Count > 0;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    // Both layouts hold four points. Copy the complete contact, including its feature ID for warm starting.
    // A pair with no valid points is left stale, just as when KSA declines a manifold.
    private static int Compact<T>(ref T manifold, bool validOffsetB) where T : unmanaged, IContactManifold<T>
    {
        NativeContactTrace.CheckedManifold(typeof(T) == typeof(ConvexContactManifold));
        int count = manifold.Count, kept = 0;
        if (validOffsetB && (uint)count <= NonconvexContactManifold.MaximumContactCount)
        {
            for (int i = 0; i < count; i++)
            {
                var point = manifold[i];
                if (!float.IsFinite(point.Depth) || !Finite(point.Offset) || !Finite(point.Normal)) continue;
                if (kept != i) manifold[kept] = point;
                kept++;
            }
        }
        if (kept != count)
        {
            Interlocked.Increment(ref _rejectedManifolds);
            Interlocked.Add(ref _rejectedContacts, Math.Max(0, count - kept));
        }
        return kept;
    }
}
