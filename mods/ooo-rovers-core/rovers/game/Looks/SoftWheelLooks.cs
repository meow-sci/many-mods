using System.Collections;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KSA.Deformation;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// Soft wheels (plan Task 9c, feature D8) seen flattening where they touch the ground, drawn with the game's own
/// part dents (DentField.glsl). Per wheel whose tread gives more than <see cref="MinGive"/>, one dent at the bottom of the
/// tread along the contact normal, its depth the give, added to the wheel's sub-parts in the render data's dent cache after
/// the game gathered the craft's real dents (which stay). Never saved, never a real dent. A dent is a sphere, so at Earth
/// weight it also flattens the hub a little; the owner chose this look over a shader of our own (2026-12-16).
/// </summary>
internal static class SoftWheelLooks
{
    /// <summary>The switch (<c>rover.softWheels</c>); the game's own deformation setting turns it off too.</summary>
    public static bool On = true;

    /// <summary>Give below this is not drawn, m.</summary>
    public const float MinGive = 0.005f;

    public static long Calls, Frames, DentsAdded, Ticks, Faults;
    public static float LastMaxGive;
    public static string? Problem;

    private static RoverRegistry? _registry;
    private static FieldInfo? _batchesField;
    private static AccessTools.FieldRef<object, bool>? _enabled;
    private static AccessTools.FieldRef<object, ulong>? _version;
    private static AccessTools.FieldRef<object, PartModel>? _model;
    private static AccessTools.FieldRef<object, Part[]>? _parts;
    private static AccessTools.FieldRef<object, int>? _count;
    private static AccessTools.FieldRef<object, (int First, int Count)[]>? _ranges;
    private static AccessTools.FieldRef<object, List<Dent>>? _storage;
    private static AccessTools.FieldRef<object, List<int>>? _slots;

    /// <summary>A version the game's dent hash never gives in practice: forces the cache to rebuild next frame.</summary>
    private const ulong ForceRebuild = 0x5EF7_5EF7_5EF7_5EF7UL;

    /// <summary>Worker: the tread's give per wheel from its load, and the contact normal in the vehicle's axes.</summary>
    public static void Fill(RoverSnapshot snapshot, RoverRig rig, Quaternion bodyOrientation)
    {
        Span<float> give = snapshot.Give;
        if (!On)
        {
            give.Clear();
            return;
        }
        Quaternion toVehicle = Quaternion.Conjugate(bodyOrientation);
        ReadOnlySpan<WheelMount> wheels = rig.Wheels;
        for (int i = 0; i < give.Length && i < wheels.Length; i++)
        {
            ref readonly WheelReport w = ref snapshot.Wheels[i];
            if (!(w.TouchingSoil || w.TouchingRock) || !(w.Load > 0))
            {
                give[i] = 0;
                continue;
            }
            give[i] = Travel(wheels[i].Wheel, w.Load);
            snapshot.GiveNormal[i] = Vector3.Transform(w.ContactNormal, toVehicle);
        }
    }

    /// <summary>The travel at which <see cref="WheelGive.Force"/> equals the load (bisection; force grows with travel).</summary>
    private static float Travel(WheelSpec wheel, float load)
    {
        float lo = 0, hi = wheel.Radius * 0.5f;
        for (int k = 0; k < 22; k++)
        {
            float mid = 0.5f * (lo + hi);
            if (WheelGive.Force(wheel, mid, out _) < load) lo = mid;
            else hi = mid;
        }
        return 0.5f * (lo + hi);
    }

    public static void Apply(Harmony harmony, RoverRegistry registry, Action<MethodBase, MethodInfo> applied)
    {
        _registry = registry;
        Problem = null;
        try
        {
            Type data = typeof(PartTreeRenderData);
            Type batch = AccessTools.Inner(data, "Batch") ?? throw new MissingMemberException(data.FullName, "Batch");
            _batchesField = AccessTools.Field(data, "_batches") ?? throw new MissingFieldException(data.FullName, "_batches");
            _enabled = AccessTools.FieldRefAccess<bool>(data, "_dentCacheDentsEnabled");
            _version = AccessTools.FieldRefAccess<ulong>(data, "_dentCacheVersion");
            _model = AccessTools.FieldRefAccess<PartModel>(batch, "Model");
            _parts = AccessTools.FieldRefAccess<Part[]>(batch, "Parts");
            _count = AccessTools.FieldRefAccess<int>(batch, "Count");
            _ranges = AccessTools.FieldRefAccess<(int First, int Count)[]>(batch, "DentRanges");
            _storage = AccessTools.FieldRefAccess<List<Dent>>(batch, "DentStorage");
            _slots = AccessTools.FieldRefAccess<List<int>>(batch, "DentedSlots");
            MethodBase target = AccessTools.Method(data, "RefreshDentCache")
                ?? throw new MissingMethodException(data.FullName, "RefreshDentCache");
            MethodInfo postfix = AccessTools.Method(typeof(SoftWheelLooks), nameof(AfterRefreshDentCache))!;
            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            applied(target, postfix);
        }
        catch (Exception ex)
        {
            Problem = "soft wheel looks unavailable: " + ex.Message;
        }
    }

    // Main thread, once a frame per drawn craft, after the game rebuilt (or kept) its dent cache.
    private static void AfterRefreshDentCache(PartTreeRenderData __instance, PartTree inTree)
    {
        if (!On || _registry == null || !GameSettings.Current.Graphics.VesselDeformation) return;
        long start = Stopwatch.GetTimestamp();
        Calls++;
        try
        {
            RoverInstance? rover = null;
            foreach (RoverInstance r in _registry.Rovers)
                if (!r.Vehicle.IsDisposed && ReferenceEquals(r.Vehicle.Parts, inTree)) { rover = r; break; }
            if (rover?.Latest is not { } snap || rover.Looks is not { } plan || rover.Rig is not { } rig) return;
            if (AddDents(__instance, rover, snap, plan, rig) > 0)
            {
                // Our dents are in the cache now: draw it, and rebuild it next frame so that they never go stale.
                _enabled!(__instance) = true;
                _version!(__instance) = ForceRebuild;
                Frames++;
            }
        }
        catch (Exception)
        {
            Faults++;
            On = false;
        }
        finally
        {
            Ticks += Stopwatch.GetTimestamp() - start;
        }
    }

    private static int AddDents(PartTreeRenderData data, RoverInstance rover, RoverSnapshot snap, PosePlan plan, RoverRig rig)
    {
        Span<PoseItem> items = plan.Items;
        ReadOnlySpan<Part> parts = rover.Vehicle.Parts.Parts;
        ReadOnlySpan<WheelMount> wheels = rig.Wheels;
        var batches = (IList)_batchesField!.GetValue(data)!;
        int added = 0;
        float maxGive = 0;
        int maxDents = FxDeformation.MaxDents;
        for (int b = 0; b < batches.Count; b++)
        {
            object batch = batches[b]!;
            Part[] slots = _parts!(batch);
            int count = _count!(batch);
            MeshReference? mesh = _model!(batch).Template.Mesh?.Value;
            if (mesh == null) continue;
            for (int s = 0; s < count; s++)
            {
                Part sub = slots[s];
                int wheel = -1;
                for (int k = 0; k < items.Length; k++)
                {
                    ref PoseItem it = ref items[k];
                    if (it.Role != PoseRole.Spinning || (uint)it.Part >= (uint)parts.Length) continue;
                    ReadOnlySpan<Part> subs = parts[it.Part].SubParts;
                    if ((uint)it.Sub < (uint)subs.Length && ReferenceEquals(subs[it.Sub], sub)) { wheel = it.Wheel; break; }
                }
                if ((uint)wheel >= (uint)snap.Give.Length || (uint)wheel >= (uint)wheels.Length) continue;
                float give = snap.Give[wheel];
                if (!(give > MinGive)) continue;
                maxGive = MathF.Max(maxGive, give);
                (int First, int Count)[] ranges = _ranges!(batch);
                List<Dent> storage = _storage!(batch);
                var (first, real) = ranges[s];
                if (real >= maxDents) continue;
                if (!Build(sub, mesh, wheels[wheel].Wheel, give, snap.GiveNormal[wheel], out Dent dent)) continue;
                // The slot's real dents, then ours, at the end of the storage, so its range stays one run.
                int at = storage.Count;
                for (int r = 0; r < real; r++) storage.Add(storage[first + r]);
                storage.Add(dent);
                ranges[s] = (at, real + 1);
                if (real == 0) _slots!(batch).Add(s);
                added++;
            }
        }
        DentsAdded += added;
        LastMaxGive = maxGive;
        return added;
    }

    /// <summary>
    /// One dent in the sub-part's mesh space: centre on the round tread below the hub along the contact normal, pushed in
    /// along the normal by the give, radius sqrt(2) times the contact half length (the bump (1 - t^2)^2 then matches the
    /// chord's depth near the centre), at least 1.6 times the depth so the field never folds.
    /// </summary>
    private static bool Build(Part sub, MeshReference mesh, WheelSpec wheel, float give, Vector3 normalVehicle, out Dent dent)
    {
        dent = default;
        float radius = wheel.Radius;
        double4x4 toVehicle = sub.ComputeMatrixAsmb2VehicleAsmb();
        double scale = double3.TransformNormal(new double3(1, 0, 0), toVehicle).Length();
        if (!(scale > 1e-6)) return false;
        // Only the tread: a sub-part whose bounding box is smaller than the tyre's (a hub, a rim inside it) stays round.
        double tyre = Math.Sqrt(2.0 * radius * radius + 0.25 * wheel.Width * wheel.Width);
        if (mesh.BoundsRadius * scale < 0.95 * tyre) return false;
        if (!double4x4.Invert(toVehicle, out double4x4 inv)) return false;
        double3 dir = double3.TransformNormal(new double3(normalVehicle.X, normalVehicle.Y, normalVehicle.Z), inv);
        double len = dir.Length();
        if (!(len > 1e-9)) return false;
        dir /= len;
        double r = radius / scale, depth = give / scale;
        double half = Math.Sqrt(Math.Max(0, 2 * r * depth - depth * depth));
        double reach = Math.Max(half * Math.Sqrt(2), 1.6 * depth);
        double3 centre = mesh.BoundsCenter - dir * r;
        dent = new Dent(float3.Pack(centre), float3.Pack(dir), (float)(1 / (reach * reach)), (float)depth);
        return true;
    }

    public static object State() => new
    {
        on = On,
        problem = Problem,
        frames = Frames,
        dentsAdded = DentsAdded,
        lastMaxGiveMm = LastMaxGive * 1000,
        microsTotal = Ticks * 1e6 / Stopwatch.Frequency,
        calls = Calls,
        microsPerCall = Calls > 0 ? Ticks * 1e6 / Stopwatch.Frequency / Calls : 0,
        faults = Faults,
    };

    public static void Reset()
    {
        Calls = Frames = DentsAdded = Ticks = Faults = 0;
    }
}
