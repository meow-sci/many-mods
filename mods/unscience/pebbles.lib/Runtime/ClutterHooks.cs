using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HarmonyLib;
using KSA;
using RenderCore;
using RenderCore.Shaders;
using RenderCore.Mesh;

using MeowSci.KsaAbstractions;

namespace MeowSci.PebblesLib;

internal static class ClutterHooks
{
    private static ClutterController? _controller;
    private static readonly Dictionary<ClutterEcotypeRenderData, ClutterResources> Owned = [];
    [ThreadStatic] private static ClutterResources? _context;
    public static IDisposable Enter(ClutterResources resources)
    { var old = _context; _context = resources; return new Scope(() => _context = old); }
    private sealed class Scope(Action leave) : IDisposable { public void Dispose() => leave(); }
    public static void Track(ClutterResources resources) { foreach (var render in resources.Render) Owned.Add(render, resources); }
    public static void Forget(ClutterResources resources) { foreach (var render in resources.Render) Owned.Remove(render); }

    public static void Apply(Harmony harmony, ClutterController controller)
    {
        if (_controller != null && !ReferenceEquals(_controller, controller)) throw new InvalidOperationException("Pebbles already owns a runtime bridge.");
        _controller = controller;
        foreach (var type in new[] { typeof(GroundClutterPlacementData), typeof(ClutterEcotypeRenderData), typeof(ClutterEcotypePhysicalData), typeof(ClutterCubeCellGrid), typeof(GroundClutterGpuResources), typeof(ClutterViewResources), typeof(SimpleVkMeshAtlas) })
            foreach (var constructor in type.GetConstructors()) harmony.Patch(constructor, prefix: Method(nameof(BeforeConstruct)));
        // Patch callers rather than tiny getters, which the JIT may inline.
        foreach (var name in ClutterMaterialBindings.Methods)
            harmony.Patch(Required(typeof(ClutterEcotypeRenderData), name), transpiler: Method(nameof(MaterialCalls)));
        harmony.Patch(Required(typeof(Universe), nameof(Universe.ExecuteNextClothSolvers)), prefix: Method(nameof(BeforeCloth)));
        // Measured live on KSA 6067: that prefix is never reached under unscience, so an Apply or Restore stayed
        // "Waiting for the next safe frame" forever (calling the prefix body by hand committed it at once).
        // ExecuteNextClothSolvers is a small method called once from Program.PrepareFrame, which PhysicsFrameHook
        // recompiles; the JIT most likely inlines the original body into that new caller, past the detour.
        // BeforePhysics fires at the same point of PrepareFrame (worker results applied, next solvers not yet
        // kicked) through the replaced GetJobSimStep call, so pending transactions commit there; the prefix stays
        // for hosts without the handoff hook. A second Process in one frame finds nothing pending.
        PhysicsFrameHook.BeforePhysics -= BeforePhysics;
        PhysicsFrameHook.BeforePhysics += BeforePhysics;
        harmony.Patch(Required(typeof(GroundClutterRenderer), nameof(GroundClutterRenderer.RebuildFrameResources)), postfix: Method(nameof(RebuildOriginals)));
        harmony.Patch(Required(typeof(GroundClutterRenderer), nameof(GroundClutterRenderer.Dispose)), prefix: Method(nameof(BeforeDispose)));
        var serializeSave = AccessTools.Method(typeof(GroundClutterRenderer), nameof(GroundClutterRenderer.SerializeSave), [typeof(List<ClutterEcotypeSaveData>)])
            ?? throw new MissingMethodException(typeof(GroundClutterRenderer).FullName, nameof(GroundClutterRenderer.SerializeSave));
        harmony.Patch(serializeSave, postfix: Method(nameof(AfterSerializeSave)));
        harmony.Patch(Required(typeof(ClutterEcotypeRenderData), nameof(ClutterEcotypeRenderData.RebuildFrameResources)), prefix: Method(nameof(BeforeRebuild)), finalizer: Method(nameof(AfterRebuild)));
        harmony.Patch(Required(typeof(ShaderReference), nameof(ShaderReference.CompileVariantWithCustomOptions)), prefix: Method(nameof(CompileColor)));
        // KSA 6067 (6033) caches clutter shader modules per (id, flags, a2c, pre-pass normals) and compiles only
        // on a miss, so CompileColor would be skipped whenever stock clutter compiled the same variant first.
        harmony.Patch(Required(typeof(ClutterEcotypeRenderData), "SetCachedShader"), transpiler: Method(nameof(ShaderKeys)));
    }
    public static void Remove(Harmony harmony, ClutterController controller)
    {
        PhysicsFrameHook.BeforePhysics -= BeforePhysics;
        if (ReferenceEquals(_controller, controller)) { controller.Dispose(); _controller = null; }
        // Main shares one Harmony owner across all submods. Remove only our methods.
        foreach (var original in Harmony.GetAllPatchedMethods().ToArray())
        {
            var patches = Harmony.GetPatchInfo(original);
            if (patches == null) continue;
            foreach (var patch in patches.Prefixes.Concat(patches.Postfixes)
                .Concat(patches.Transpilers).Concat(patches.Finalizers)
                .Where(p => p.owner == harmony.Id && p.PatchMethod.DeclaringType == typeof(ClutterHooks)))
                harmony.Unpatch(original, patch.PatchMethod);
        }
    }
    private static MethodInfo Required(Type type, string name) => AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name);
    private static HarmonyMethod Method(string name) => new(Required(typeof(ClutterHooks), name)) { priority = Priority.First };

    private static IEnumerable<CodeInstruction> MaterialCalls(IEnumerable<CodeInstruction> input, MethodBase __originalMethod)
    {
        var buffer = AccessTools.PropertyGetter(typeof(GroundClutterRenderer), nameof(GroundClutterRenderer.MaterialBuffer));
        var index = Required(typeof(GroundClutterRenderer), nameof(GroundClutterRenderer.GetMaterialIndex));
        var replaced = 0;
        foreach (var instruction in input)
        {
            if (instruction.Calls(buffer)) { instruction.opcode = OpCodes.Call; instruction.operand = Required(typeof(ClutterHooks), nameof(Buffer)); replaced++; }
            else if (instruction.Calls(index)) { instruction.opcode = OpCodes.Call; instruction.operand = Required(typeof(ClutterHooks), nameof(Index)); replaced++; }
            yield return instruction;
        }
        if (replaced != 1) throw new InvalidOperationException($"Pebbles expected one material binding in {__originalMethod.Name}, found {replaced}. Game build is incompatible.");
    }
    private static BufferEx Buffer(GroundClutterRenderer renderer)
        => ReferenceEquals(_context?.Owner, renderer) ? _context.MaterialBuffer!.Value : renderer.MaterialBuffer;
    private static uint Index(GroundClutterRenderer renderer, GroundClutterMaterialReference material)
        => ReferenceEquals(_context?.Owner, renderer) ? _context.MaterialIndices[material.Hash] : renderer.GetMaterialIndex(material);
    private static void BeforeConstruct(object __instance) => _context?.Constructed.Add(__instance);
    private static void BeforeCloth()
    { try { _controller?.Process(); } catch (Exception ex) { _controller?.Report(ex); } }
    private static void BeforePhysics(double dtPlayer, UniverseTime time) => BeforeCloth();
    private static void RebuildOriginals(GroundClutterRenderer __instance, DeviceEx __0) => _controller?.RebuildOriginals(__instance, __0);
    private static void BeforeDispose(GroundClutterRenderer __instance) => _controller?.RendererDisposing(__instance);
    private static void AfterSerializeSave(GroundClutterRenderer __instance, List<ClutterEcotypeSaveData> __0)
    { try { _controller?.WriteNativeSave(__instance, __0); } catch (Exception ex) { _controller?.Report(ex); } }
    private static void BeforeRebuild(ClutterEcotypeRenderData __instance, out IDisposable? __state)
        => __state = Owned.TryGetValue(__instance, out var resources) ? Enter(resources) : null;
    private static Exception? AfterRebuild(Exception? __exception, IDisposable? __state) { __state?.Dispose(); return __exception; }

    internal const string SourceColorShaderKey = "Pebbles/SourceColor/ClutterSolidFrag";

    /// <summary>Gives Pebbles' source-color variants their own <c>GroundClutterRenderer.ShaderKey</c>, so the
    /// stock cache can neither hand them the stock module nor hand ours to stock clutter. The real shader id is
    /// still what <c>SetCachedShader</c> resolves and compiles, so <see cref="CompileColor"/> runs on each miss;
    /// the renderer's own <c>ClearShaderCache</c> (on dispose) frees these modules too.</summary>
    private static IEnumerable<CodeInstruction> ShaderKeys(IEnumerable<CodeInstruction> input)
    {
        var ctor = AccessTools.Constructor(typeof(GroundClutterRenderer.ShaderKey),
            [typeof(string), typeof(GroundClutterMaterialReference.PipelineFlags), typeof(bool), typeof(bool)])
            ?? throw new MissingMethodException(typeof(GroundClutterRenderer.ShaderKey).FullName, ".ctor");
        var replaced = 0;
        foreach (var instruction in input)
        {
            if (Equals(instruction.operand, ctor) && instruction.opcode == OpCodes.Newobj)
            { instruction.opcode = OpCodes.Call; instruction.operand = Required(typeof(ClutterHooks), nameof(NewShaderKey)); replaced++; }
            else if (Equals(instruction.operand, ctor) && instruction.opcode == OpCodes.Call)
            { instruction.operand = Required(typeof(ClutterHooks), nameof(InitShaderKey)); replaced++; }
            yield return instruction;
        }
        if (replaced != 1) throw new InvalidOperationException($"Pebbles expected one clutter shader cache key, found {replaced}. Game build is incompatible.");
    }
    private static string ShaderKeyId(string id)
    {
        if (_context is not { } c || c.Graph.SourceColorMaterials.Count == 0 || id != "ClutterSolidFrag") return id;
        SourceColorKeys++;
        return SourceColorShaderKey;
    }

    /// <summary>Diagnostics (harness <c>unscience.pebbles</c>): shader cache keys given Pebbles' own source-color
    /// id (KSA 6033 cache), and source-color fragment shaders compiled.</summary>
    internal static int SourceColorKeys { get; private set; }
    internal static int SourceColorCompiles { get; private set; }
    private static GroundClutterRenderer.ShaderKey NewShaderKey(string id, GroundClutterMaterialReference.PipelineFlags flags, bool alphaToCoverage, bool prePassNormals)
        => new(ShaderKeyId(id), flags, alphaToCoverage, prePassNormals);
    private static void InitShaderKey(ref GroundClutterRenderer.ShaderKey key, string id, GroundClutterMaterialReference.PipelineFlags flags, bool alphaToCoverage, bool prePassNormals)
        => key = new(ShaderKeyId(id), flags, alphaToCoverage, prePassNormals);

    private static bool CompileColor(ShaderReference __instance, CompileOptions __0, ref VkShaderModule? __result)
    {
        if (_context == null || _context.Graph.SourceColorMaterials.Count == 0 || __instance.Id != "ClutterSolidFrag") return true;
        var source = File.ReadAllText(__instance.ModPath);
        const string marker = "diffuseSample.rgb *= (groundColor / averageLuminosity);";
        if (source.Split(marker).Length != 2) throw new InvalidOperationException("Clutter color shader changed; source-color adaptation needs review.");
        source = source.Replace(marker, marker + "\n    if ((materialData.flags & 0x80000000u) != 0u) diffuseSample.rgb = pow(texture(sampler2D(globalTextures[materialData.diffuseTextureId], textureSampler), inUv).rgb, vec3((materialData.flags & 0x40000000u) != 0u ? 1.0 : 2.2));", StringComparison.Ordinal);
        ShaderCompilerResolve.SetIncludeCallback(__0);
        __result = ShaderModuleUtils.FromString(Program.GetRenderer().Device, Encoding.UTF8.GetBytes(source), VkShaderStageFlags.FragmentBit, __0, Encoding.UTF8.GetBytes(__instance.ModPath + "\0"));
        SourceColorCompiles++;
        return false;
    }
}
