using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using BepuPhysics;
using BepuPhysics.Collidables;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Physics;

/// <summary>
/// The site's statics in every physics simulation near it (docs/complex/integration.md, "Collision"), the way unscience's
/// Sphinx adds its own (mods/unscience/sphinx.lib/SphinxPhysicsPatches.cs), and beside it in either load order: every
/// patch here is a postfix or a prefix on a large method, so Sphinx's transpiler and postfixes and ours each see the
/// game's answer plus the other's.
/// <list type="bullet">
/// <item><c>ConstraintSim.DetectCollisions</c> and <c>Simulate</c> (the two contact passes of a step), prefix: adds the
/// colliders whose sphere is within <see cref="AddReach"/> of a body of that simulation, re-poses them when the bubble's
/// origin or the set changed, takes out those beyond <see cref="RemoveReach"/>. Only in body-fixed bubbles (Ccf) of the
/// site's body. Both are large methods with exception handlers, which the JIT does not copy into their callers; the
/// one-line <c>BeginStaticObjectPass</c> Sphinx uses could be.</item>
/// <item>Each static is listed as ground clutter of the bubble (<see cref="GroundStatics"/>), so the stock contact
/// filter admits it and the ground test counts it for every body. The stock filter otherwise admits only a body's own
/// terrain and pad collider; the filter and the ground test are AggressiveInlining and cannot be patched reliably.</item>
/// <item><c>ConstraintSim.TryResetForPool</c> and <c>Dispose</c>, prefix: the simulation forgets ours.</item>
/// </list>
/// The sync runs on the bubble's worker, one simulation per worker at a time: it allocates nothing after a
/// simulation's first pass, never throws (a failure is counted and the simulation's statics are taken out) and never
/// logs.
/// </summary>
internal static class SitePhysicsPatches
{
    /// <summary>A collider joins a simulation when a body is this close to its bounding sphere (metres).</summary>
    public const double AddReach = 150;

    /// <summary>It leaves when every body is farther than this; the difference keeps it from flickering.</summary>
    public const double RemoveReach = 250;

    private sealed class SimStatics
    {
        public StaticHandle[] Handles = [];
        public bool[] Present = [];
        public bool[] Owned = new bool[256];
        public int Version = -1;
        public int PlatformStamp = -1;
        public double3 Origin;
        public int Count;
    }

    private static readonly ConcurrentDictionary<ConstraintSim, SimStatics> Sims = new();
    private static readonly Func<ConstraintSim, SimStatics> NewStatics = _ => new SimStatics();

    private static int _failures;
    private static long _added, _removed, _syncs, _syncTicks;

    public static bool Installed { get; private set; }

    /// <summary>Sync failures since start (counted on the workers).</summary>
    public static int Failures => Volatile.Read(ref _failures);

    public static long Added => Interlocked.Read(ref _added);

    public static long Removed => Interlocked.Read(ref _removed);

    public static long Syncs => Interlocked.Read(ref _syncs);

    public static long SyncTicks => Interlocked.Read(ref _syncTicks);

    /// <summary>Simulations that hold some of our statics now, and how many in all.</summary>
    public static (int Simulations, int Statics) Present()
    {
        int sims = 0, statics = 0;
        foreach (var pair in Sims)
        {
            if (pair.Value.Count == 0) continue;
            sims++;
            statics += pair.Value.Count;
        }
        return (sims, statics);
    }

    public static void Install(Harmony harmony)
    {
        GroundStatics.Install();
        Patch(harmony, typeof(ConstraintSim), nameof(ConstraintSim.DetectCollisions), prefix: nameof(Sync));
        Patch(harmony, typeof(ConstraintSim), nameof(ConstraintSim.Simulate), prefix: nameof(Sync));
        Patch(harmony, typeof(ConstraintSim), nameof(ConstraintSim.TryResetForPool), prefix: nameof(Forget));
        Patch(harmony, typeof(ConstraintSim), nameof(ConstraintSim.Dispose), prefix: nameof(Forget));
        Installed = true;
    }

    private static void Patch(Harmony harmony, Type type, string name, string? prefix = null, string? postfix = null)
    {
        var target = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name);
        harmony.Patch(target,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(SitePhysicsPatches), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(SitePhysicsPatches), postfix));
    }

    /// <summary>True when <paramref name="handle"/> is one of our statics in <paramref name="sim"/>. Any thread; only reads.</summary>
    public static bool Owns(ConstraintSim sim, StaticHandle handle)
    {
        if (!Sims.TryGetValue(sim, out var statics)) return false;
        var owned = statics.Owned;
        return (uint)handle.Value < (uint)owned.Length && owned[handle.Value];
    }

    private static void Forget(ConstraintSim __instance)
    {
        try
        {
            if (!Sims.TryRemove(__instance, out var statics)) return;
            // Pooled simulations clear their statics right after this; a disposed one is gone. Ours go first either way.
            for (int i = 0; i < statics.Present.Length; i++)
                if (statics.Present[i])
                {
                    GroundStatics.Remove(__instance, statics.Handles[i]);
                    __instance.Simulation?.Statics.Remove(statics.Handles[i]);
                }
        }
        catch
        {
            Interlocked.Increment(ref _failures);
        }
    }

    private struct RayHits : IRayHitHandler
    {
        public System.Collections.Generic.List<(float T, CollidableReference C, int Child, System.Numerics.Vector3 N)> Hits;
        public bool AllowTest(CollidableReference collidable) => true;
        public bool AllowTest(CollidableReference collidable, int childIndex) => true;
        public void OnRayHit(in BepuPhysics.Trees.RayData ray, ref float maximumT, float t, System.Numerics.Vector3 normal, CollidableReference collidable, int childIndex)
            => Hits.Add((t, collidable, childIndex, normal));
    }

    /// <summary>
    /// For tests, main thread: casts a ray from a point given in Ccf along a Ccf direction through every simulation of the site's
    /// body and lists every hit (distance, ours or the game's, kind). Read-only on the simulation.
    /// </summary>
    public static System.Text.Json.Nodes.JsonArray Ray(double3 fromCcf, double3 dirCcf, float length, bool oursOnly = false)
    {
        var list = new System.Text.Json.Nodes.JsonArray();
        foreach (var pair in Sims)
        {
            var sim = pair.Key;
            double3 origin = default;
            bool any = false;
            VehicleUpdateState? first = null;
            foreach (var state in sim.HandleToState.Values) { origin = state.Origin.PositionBub; first = state; any = true; break; }
            if (!any) continue;
            // Site statics are posed in the origin recorded by Sync. A visitor can have a new body origin after the
            // contact pass, so use the origin of the actual installed statics when a test asks only about those shapes.
            if (oursOnly)
            {
                if (pair.Value.Count == 0) continue;
                origin = pair.Value.Origin;
            }
            var hits = new RayHits { Hits = new() };
            var from = fromCcf - origin;
            sim.Simulation.RayCast(new System.Numerics.Vector3((float)from.X, (float)from.Y, (float)from.Z),
                new System.Numerics.Vector3((float)dirCcf.X, (float)dirCcf.Y, (float)dirCcf.Z), length, sim.BufferPool, ref hits);
            hits.Hits.Sort((a, b) => a.T.CompareTo(b.T));
            foreach (var h in hits.Hits)
            {
                if (oursOnly && (h.C.Mobility != CollidableMobility.Static || !Owns(sim, h.C.StaticHandle))) continue;
                string what = h.C.Mobility == CollidableMobility.Static
                    ? (Owns(sim, h.C.StaticHandle) ? $"ours h{h.C.StaticHandle.Value}" : sim.IsGroundSurfaceFor(first!, h.C.StaticHandle) ? "ground" : $"static h{h.C.StaticHandle.Value}")
                    : $"body {(sim.HandleToState.TryGetValue(h.C.BodyHandle, out var st) ? st.Id : h.C.BodyHandle.Value.ToString())}";
                list.Add($"{h.T:F3} {what} child {h.Child}");
            }
        }
        return list;
    }

    /// <summary>
    /// Main thread: metres along a ray (Ccf) to the nearest of our colliders within <paramref name="length"/>, through every
    /// simulation of the site's body; null when none is hit or no simulation runs. Right clicks use it so a wall hides what is behind it.
    /// </summary>
    public static float? NearestOurs(double3 fromCcf, double3 dirCcf, float length)
    {
        if (!(length > 0)) return null;
        float? best = null;
        foreach (var pair in Sims)
        {
            var sim = pair.Key;
            double3 origin = default;
            bool any = false;
            foreach (var state in sim.HandleToState.Values) { origin = state.Origin.PositionBub; any = true; break; }
            if (!any) continue;
            var hits = new RayHits { Hits = new() };
            var from = fromCcf - origin;
            sim.Simulation.RayCast(new System.Numerics.Vector3((float)from.X, (float)from.Y, (float)from.Z),
                new System.Numerics.Vector3((float)dirCcf.X, (float)dirCcf.Y, (float)dirCcf.Z), length, sim.BufferPool, ref hits);
            foreach (var h in hits.Hits)
                if (h.C.Mobility == CollidableMobility.Static && Owns(sim, h.C.StaticHandle) && (best == null || h.T < best)) best = h.T;
        }
        return best;
    }

    /// <summary>For tests: each simulation's bubble origin, bodies and our statics' poses in the bubble.</summary>
    public static System.Text.Json.Nodes.JsonArray Debug()
    {
        var list = new System.Text.Json.Nodes.JsonArray();
        foreach (var pair in Sims)
        {
            var sim = pair.Key;
            var bodies = new System.Text.Json.Nodes.JsonArray();
            foreach (var state in sim.HandleToState.Values)
            {
                var k = state.Kinematic.PositionPhys;
                bodies.Add($"{state.Id} {state.Origin.BubFrame} ({k.X:F2}, {k.Y:F2}, {k.Z:F2})");
            }
            var statics = new System.Text.Json.Nodes.JsonArray();
            for (int i = 0; i < pair.Value.Present.Length; i++)
            {
                if (!pair.Value.Present[i]) continue;
                var st = sim.Simulation.Statics[pair.Value.Handles[i]];
                var pp = st.Pose.Position;
                statics.Add($"{i} h{pair.Value.Handles[i].Value} ({pp.X:F2}, {pp.Y:F2}, {pp.Z:F2}) shape {st.Shape.Type}:{st.Shape.Index}");
            }
            list.Add(new System.Text.Json.Nodes.JsonObject { ["bodies"] = bodies, ["statics"] = statics, ["count"] = sim.Simulation.Statics.Count });
        }
        return list;
    }

    /// <summary>Takes ours out of every simulation; main thread, between frames (switching collision off, stopping).</summary>
    public static void ClearAll()
    {
        foreach (var pair in Sims) Forget(pair.Key);
    }

    private static void Sync(ConstraintSim __instance)
    {
        long start = Stopwatch.GetTimestamp();
        var sim = __instance;
        try
        {
            var set = SiteColliders.Current;
            Sims.TryGetValue(sim, out var statics);
            if (set == null || set.Count == 0 || sim.Simulation == null)
            {
                if (statics != null) RemoveAll(sim, statics);
                return;
            }

            // The bubble: body-fixed and round the site's body, or nothing of ours.
            VehicleUpdateState? first = null;
            foreach (var state in sim.HandleToState.Values)
            {
                first = state;
                break;
            }
            if (first == null || first.Origin.BubFrame != BubbleFrame.Ccf || !ReferenceEquals(first.Origin.Parent, set.Body))
            {
                if (statics != null) RemoveAll(sim, statics);
                return;
            }
            double3 origin = first.Origin.PositionBub;

            // Which colliders some body is near. Sums in Ccf: the origin plus each body's place in the bubble.
            statics ??= Sims.GetOrAdd(sim, NewStatics);
            if (statics.Present.Length != set.Count)
            {
                RemoveAll(sim, statics);
                statics.Handles = new StaticHandle[set.Count];
                statics.Present = new bool[set.Count];
            }
            bool repose = statics.Version != set.Version || statics.Origin != origin;
            int stamp = set.PlatformStamp;
            bool platformMoved = statics.PlatformStamp != stamp;
            for (int i = 0; i < set.Count; i++)
            {
                double nearest = double.MaxValue;
                foreach (var state in sim.HandleToState.Values)
                {
                    double d = (origin + state.Kinematic.PositionPhys - set.CentreCcf[i]).Length();
                    if (d < nearest) nearest = d;
                }
                nearest -= set.Radius[i];
                bool present = statics.Present[i];
                if (!present && nearest <= AddReach)
                {
                    if (sim.ClutterStatics == null) continue;
                    var description = Describe(set, i, origin);
                    var handle = sim.Simulation.Statics.Add(in description);
                    GroundStatics.Add(sim, handle);
                    statics.Handles[i] = handle;
                    statics.Present[i] = true;
                    statics.Count++;
                    Own(statics, handle.Value, true);
                    Interlocked.Increment(ref _added);
                }
                else if (present && nearest > RemoveReach)
                {
                    Remove(sim, statics, i);
                }
                else if (present)
                {
                    // The bubble clears its clutter list when it resets; list ours again.
                    GroundStatics.Add(sim, statics.Handles[i]);
                    if (!repose && !(platformMoved && set.MovesWithPlatform[i])) continue;
                    var description = Describe(set, i, origin);
                    var shouldnt = new BepuPhysics.StaticsShouldntAwakenBodies();
                    sim.Simulation.Statics.ApplyDescription(statics.Handles[i], in description, ref shouldnt);
                }
            }
            statics.Version = set.Version;
            statics.PlatformStamp = stamp;
            statics.Origin = origin;
        }
        catch
        {
            Interlocked.Increment(ref _failures);
            try
            {
                if (Sims.TryGetValue(sim, out var statics)) RemoveAll(sim, statics);
            }
            catch
            {
                // Nothing more can be done on a worker; the count above shows it.
            }
        }
        finally
        {
            Interlocked.Increment(ref _syncs);
            Interlocked.Add(ref _syncTicks, Stopwatch.GetTimestamp() - start);
        }
    }

    private static StaticDescription Describe(SiteColliders set, int i, double3 origin) => new()
    {
        Pose = new RigidPose((set.PositionCcf[i] - origin).ToBepu(), set.Orientation[i]),
        Shape = set.Shape[i],
    };

    private static void Own(SimStatics statics, int value, bool owned)
    {
        if (value >= statics.Owned.Length)
        {
            // Rare (a simulation with hundreds of statics); a reader sees the old array or the new one, both right for it.
            var grown = new bool[Math.Max(value + 1, statics.Owned.Length * 2)];
            Array.Copy(statics.Owned, grown, statics.Owned.Length);
            grown[value] = owned;
            statics.Owned = grown;
            return;
        }
        statics.Owned[value] = owned;
    }

    private static void Remove(ConstraintSim sim, SimStatics statics, int i)
    {
        var handle = statics.Handles[i];
        Own(statics, handle.Value, false);
        statics.Present[i] = false;
        statics.Count--;
        // Default awakening: a body resting on a static that goes away wakes and falls.
        GroundStatics.Remove(sim, handle);
        sim.Simulation.Statics.Remove(handle);
        Interlocked.Increment(ref _removed);
    }

    private static void RemoveAll(ConstraintSim sim, SimStatics statics)
    {
        for (int i = 0; i < statics.Present.Length; i++)
            if (statics.Present[i]) Remove(sim, statics, i);
    }
}
