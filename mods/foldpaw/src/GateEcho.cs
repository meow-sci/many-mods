using System.Reflection.Emit;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using RenderCore.Systems;

namespace Foldpaw;

internal static partial class GateViews
{
    private readonly record struct Slice(float4x4 Transfer, float4 Here, float4 There, bool LocalOnly);
    [ThreadStatic] private static Slice? _slice;
    internal static int EchoCount { get; private set; }
    internal static void ResetCount() => EchoCount = 0;

    private static void InstallSlice(Harmony harmony)
    {
        ClipShaders.Install(harmony);
        harmony.Patch(AccessTools.Method(typeof(KittenRenderable), nameof(KittenRenderable.UpdateRenderData)),
            prefix: new HarmonyMethod(typeof(GateViews), nameof(BeforeKitten)),
            finalizer: new HarmonyMethod(typeof(GateViews), nameof(EndKitten)));
        foreach (var method in new[] { AccessTools.Method(typeof(AnimatedRenderable), "Draw"),
            AccessTools.Method(typeof(StaticMeshRenderable), "Draw"), AccessTools.Method(typeof(CatFurRenderable), "SubmitShells") })
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(GateViews), nameof(RouteInstances)));
    }

    // Intercept only the character draw calls' value copies. Skeleton transforms,
    // sockets, shadow data, mesh ownership and KSA's original objects stay intact.
    private static IEnumerable<CodeInstruction> RouteInstances(IEnumerable<CodeInstruction> instructions)
    {
        var type = typeof(MeshPassBucketSystem<InstanceData>);
        var one = AccessTools.Method(type, "DrawMeshInstance");
        var all = AccessTools.Method(type, "DrawMeshInstanceAllPasses");
        foreach (var code in instructions)
        {
            string? target = code.Calls(one) ? nameof(Submit) : code.Calls(all) ? nameof(SubmitAll) : null;
            if (target != null)
            {
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(GateViews), target);
            }
            yield return code;
        }
    }

    private static void Submit(MeshPassBucketSystem<InstanceData> buckets, in GlobalMeshBucketHandle handle,
        InstanceData data, ViewHandle view, PassId pass)
    {
        if (_slice is { LocalOnly: true } local) Encode(ref data.model, local.Here);
        else if (_slice is { } slice)
            buckets.DrawMeshInstance(in handle, Split(ref data, slice), view, pass);
        buckets.DrawMeshInstance(in handle, data, view, pass);
    }

    private static void SubmitAll(MeshPassBucketSystem<InstanceData> buckets, in GlobalMeshBucketHandle handle,
        InstanceData data, ViewHandle view)
    {
        if (_slice is { LocalOnly: true } local) Encode(ref data.model, local.Here);
        else if (_slice is { } slice)
            buckets.DrawMeshInstanceAllPasses(in handle, Split(ref data, slice), view);
        buckets.DrawMeshInstanceAllPasses(in handle, data, view);
    }

    private static InstanceData Split(ref InstanceData here, Slice slice)
    {
        var there = here;
        there.model *= slice.Transfer;
        if (ClipShaders.Ready)
        {
            Encode(ref here.model, slice.Here);
            Encode(ref there.model, slice.There);
        }
        return there;
    }

    // An affine matrix's spare homogeneous row normally reads (0,0,0,1).
    // Mark the plane with X in [3,5]. The vertex shader restores that row.
    private static void Encode(ref float4x4 m, float4 plane)
    {
        m.X.W = plane.X + 4;
        m.Y.W = plane.Y;
        m.Z.W = plane.Z;
        m.W.W = plane.W;
    }

    private static void EndKitten() => _slice = null;

    private static void BeforeKitten(KittenRenderable __instance, IViewport viewport)
    {
        _slice = null;
        if (LiveCount == 0 || !NativeReady || Universe.CurrentSystem is not { } system) return;
        if (!viewport.IsMain() && (!ClipShaders.Ready || !Lenses.Any(lens => lens.View == viewport))) return;
        try
        {
            KittenEva? kitten = null;
            foreach (var item in system.All.AsSpan())
                if (item is KittenEva { IsDisposed: false } actor && ReferenceEquals(actor.Renderable, __instance))
                { kitten = actor; break; }
            if (kitten?.Parent is not Celestial body) return;
            kitten.GetPhysicsStates().GetStatesCcf(out var center, out _, out _);
            var rotation = body.GetCcf2Cce();
            var inverse = rotation.Inverse();
            var eye = body.GetPositionCce(viewport.GetCamera()).Transform(inverse);
            foreach (var lens in Lenses)
            {
                if (lens.ExitBody != body || lens.Exit is not { } entry || lens.Gate is not { } exit) continue;
                var a = entry.Transit;
                var b = exit.Transit;
                double d = a.Depth(center);
                if (d is < 0 or >= .65 || Math.Abs(double3.Dot(center - a.Center, a.Right)) > Gate.HalfWidth ||
                    Math.Abs(double3.Dot(center - a.Center, a.Up)) > Gate.HalfHeight) continue;
                // KSA culls the other planet's character scene independently.
                // Do not submit a planet-scale translation to a float mesh buffer.
                if (lens.Body != body)
                {
                    if (ClipShaders.Ready) _slice = new(default, Plane(a), default, true);
                    return;
                }
                if (!ClipShaders.Ready && (!lens.Posed || b.Depth(eye) <= .1)) continue;

                double3 MapAxis(double3 v) => a.MapDirection(v.Transform(inverse), b).Transform(rotation);
                var map = new double4x4
                {
                    X = new double4(MapAxis(double3.UnitX), 0),
                    Y = new double4(MapAxis(double3.UnitY), 0),
                    Z = new double4(MapAxis(double3.UnitZ), 0),
                    W = new double4((a.MapPoint(eye, b) - eye).Transform(rotation), 1)
                };
                float4 Plane(Gate gate)
                {
                    var n = gate.Normal.Transform(rotation);
                    return new((float)n.X, (float)n.Y, (float)n.Z, (float)gate.Depth(eye));
                }
                _slice = new(float4x4.Pack(in map), Plane(a), Plane(b), false);
                if (viewport.IsMain()) EchoCount++;
                return;
            }
        }
        catch (Exception ex) { Report("crossing copy", ex); }
    }
}
