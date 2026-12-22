using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Blasto.Core;
using Blasto.Persistence;
using Brutal;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HarmonyLib;
using KSA;
using RenderCore;

namespace Blasto.Rendering;

/// <summary>Terrain-only native material integration with stock pipelines retained for immediate fail-open.</summary>
public sealed class TerrainBlastRenderer : IDisposable
{
    private readonly Func<IReadOnlyList<BlastMark>> _marks;
    private readonly Dictionary<PlanetRenderer, BlastRenderResources> _resources = new();
    private readonly List<MethodBase> _patched = new();
    // One per native viewport shader slot (KSA 6016+: 14, including six vessel reflection-probe faces).
    private readonly TerrainViewDiagnostics[] _views = Enumerable.Range(0, ViewportRegistry.MAX_VIEWPORTS).Select(slot => new TerrainViewDiagnostics(slot)).ToArray();
    private readonly TerrainShaderSources _shaderSources = new();
    private Harmony? _harmony;
    private bool _disposed;
    private static TerrainBlastRenderer? _current;
    [ThreadStatic] private static RenderSwap? _active;
    public bool Enabled { get; set; } = true;
    public bool DiagnosticHighlight { get; set; }
    private BlastSettings _settings = new();
    public BlastSettings Settings
    {
        get => _settings;
        set
        {
            BlastVisualMath.ValidateGpuSettings(value);
            foreach (var mark in _marks())
            {
                if (!mark.IsValid()) continue;
                BlastVisualMath.CheckedGpuFloat(BlastVisualMath.EffectiveRadius(mark, value), "Effective mark radius", positive: true);
                BlastVisualMath.CheckedGpuFloat(BlastVisualMath.EffectiveStrength(mark, value), "Effective mark exposure");
            }
            _settings = value;
        }
    }
    public IReadOnlyList<TerrainViewDiagnostics> Views => _views;
    public int ActivePipelineCount => _resources.Count;
    public long BuildAttempts { get; private set; }
    public long BuildFailures { get; private set; }
    public long RenderCalls { get; private set; }
    public long DescriptorBinds { get; private set; }
    /// <summary>Renders that ran with Blasto's pipelines and set; each must reach the one patched bind (diagnostics, test harness).</summary>
    public long SwappedRenders { get; private set; }
    public string Status { get; private set; } = "Waiting for terrain renderer";
    /// <summary>Terrain shaders of the last build that another mod had replaced; Blasto's marks were added to that mod's version.</summary>
    public IReadOnlyList<string> ShadersFromOtherMods { get; private set; } = [];
    public string GpuCapabilitiesSummary { get; private set; } = "Waiting for terrain device limits";

    public TerrainBlastRenderer(Func<IReadOnlyList<BlastMark>> marks) => _marks = marks ?? throw new ArgumentNullException(nameof(marks));

    public void Install(Harmony harmony)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(TerrainBlastRenderer));
        if (_harmony != null) return;
        if (_current != null) throw new InvalidOperationException("A Blasto terrain renderer is already installed.");
        _current = this;
        _harmony = harmony;
        try
        {
            BlastGpuMark.AssertLayout();
            // No game-version gate: the patch targets, private fields, transpiler shape, descriptor schema
            // and shader anchors are each checked below or at pipeline build, and fail open to stock terrain.
            // Before any terrain shader is compiled, so that a module another mod puts in its place is known by then.
            Patch(AccessTools.DeclaredMethod(typeof(ShaderModuleUtils), nameof(ShaderModuleUtils.FromString)), postfix: nameof(AfterCompileFromText));
            Patch(TerrainAccess.Build, postfix: nameof(AfterBuild));
            Patch(AccessTools.DeclaredMethod(typeof(PlanetRenderer), nameof(PlanetRenderer.Render)),
                prefix: nameof(BeforeRender), transpiler: nameof(ReplaceForwardBinding), finalizer: nameof(AfterRender));
            Patch(AccessTools.DeclaredMethod(typeof(PlanetRenderer), nameof(PlanetRenderer.Dispose)), prefix: nameof(BeforeNativeDispose));
            Console.WriteLine("[Blasto] Terrain hooks installed: private set2 binding13, six sets, 128-byte push constants, six forward pipelines.");
        }
        catch (Exception ex)
        {
            Status = "Stock terrain: " + ex.GetBaseException().Message;
            Console.WriteLine("[Blasto] " + Status);
            foreach (var method in _patched) harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id);
            _patched.Clear(); _harmony = null; _current = null;
            throw;
        }
    }

    private void Patch(MethodBase method, string? prefix = null, string? postfix = null, string? transpiler = null, string? finalizer = null)
    {
        HarmonyMethod? Hook(string? name) => name == null ? null : new HarmonyMethod(typeof(TerrainBlastRenderer), name);
        _harmony!.Patch(method, Hook(prefix), Hook(postfix), Hook(transpiler), Hook(finalizer));
        _patched.Add(method);
    }

    // __1: the GLSL text, __4: the compile name (the path relative includes are resolved from).
    private static void AfterCompileFromText(ReadOnlySpan<byte> __1, ReadOnlySpan<byte> __4, VkShaderModule __result)
    {
        if (_current is { _disposed: false } owner && !TerrainBlastShaders.Compiling && !__result.IsNull())
            owner._shaderSources.Remember(__result.VkHandle, __1, __4);
    }

    private static void AfterBuild(PlanetRenderer __instance)
    {
        if (_current is not { _disposed: false } owner) return;
        owner.BuildPrivate(__instance);
    }

    private unsafe void BuildPrivate(PlanetRenderer planet)
    {
        BuildAttempts++;
        if (_resources.Remove(planet, out var previous)) previous.Dispose();
        BlastRenderResources? resources = null;
        // KSA 6067 builds ten terrain pipelines in CreateRenderPipelines: solid, wire, depth-equal solid, depth
        // pre-pass and shadow pre-pass, each for the two-stage and the hardware-tessellation stage sets. Snapshot
        // all of them so every native field is restored however the private build ends.
        TerrainPipelines native = TerrainAccess.ReadPipelines(planet);
        var layout = TerrainAccess.Layout(planet);
        ShaderStages stages = TerrainAccess.Stages(planet);
        ShaderStages? tessellation = TerrainAccess.TessellationStages(planet);
        ShaderStages prePass = TerrainAccess.PrePassStages(planet);
        ShaderStages? tessellationPrePass = TerrainAccess.TessellationPrePassStages(planet);
        ShaderStages shadowPrePass = TerrainAccess.ShadowPrePassStages(planet);
        ShaderStages? tessellationShadowPrePass = TerrainAccess.TessellationShadowPrePassStages(planet);
        // Mirrors the native BuildRenderPipeline condition for the tessellated set.
        bool buildTessellation = tessellation != null && tessellationPrePass != null && tessellationShadowPrePass != null;
        VkPipelineShaderStageCreateInfo[] originals = stages.Slice(0).ToArray();
        VkPipelineShaderStageCreateInfo[]? tessellationOriginals = tessellation?.Slice(0).ToArray();
        try
        {
            if (stages.Count != 2) throw new InvalidOperationException("Terrain stage count changed.");
            if (tessellation != null && tessellation.Count != 4) throw new InvalidOperationException("Terrain tessellation stage count changed.");
            resources = new BlastRenderResources(planet, summary => GpuCapabilitiesSummary = summary);
            // Each private stage is built on the module the game draws that stage with, which can be another mod's.
            var fromOtherMods = new List<string>();
            var modules = new Dictionary<VkShaderStageFlags, VkShaderModule>();
            void Compile(string id, VkShaderStageFlags stage, VkPipelineShaderStageCreateInfo[] native) =>
                modules[stage] = resources.Compile(id, native.Single(s => s.Stage == stage).Module, _shaderSources, fromOtherMods);
            Compile("PlanetVert", VkShaderStageFlags.VertexBit, originals);
            Compile("PlanetFrag", VkShaderStageFlags.FragmentBit, originals);
            if (buildTessellation) Compile("PlanetTessEvaluation", VkShaderStageFlags.TessellationEvaluationBit, tessellationOriginals!);
            if (Substitute(stages, modules) != 2)
                throw new InvalidOperationException("Terrain vertex/fragment stages changed.");
            if (buildTessellation && Substitute(tessellation!, modules) != 3)
                throw new InvalidOperationException("Terrain tessellation vertex/evaluation/fragment stages changed.");
            TerrainAccess.Layout(planet) = resources.Layout;
            try
            {
                // Depth and shadow pre-pass stage sets stay native; their private pipelines are adopted and never bound.
                TerrainAccess.CreatePipelines.Invoke(planet, [stages, prePass, shadowPrePass, false]);
                if (buildTessellation)
                    TerrainAccess.CreatePipelines.Invoke(planet, [tessellation, tessellationPrePass, tessellationShadowPrePass, true]);
            }
            finally
            {
                // Adopt every handle the private build wrote, including partial creation, so nothing leaks.
                resources.Adopt(TerrainAccess.ReadPipelines(planet), native);
            }
            var built = resources.Pipelines;
            if (built.Solid.IsNull() || built.Wire.IsNull() || built.SolidEqual.IsNull() ||
                (buildTessellation && (built.SolidTess.IsNull() || built.WireTess.IsNull() || built.SolidTessEqual.IsNull())))
                throw new InvalidOperationException("Private terrain pipeline creation returned an empty handle.");
            _resources.Add(planet, resources);
            Status = $"Terrain material renderer ready (64 marks per view; {(buildTessellation ? "tessellated and " : "")}untessellated pipelines)" +
                (fromOtherMods.Count == 0 ? "" : $"; marks added to another mod's {string.Join(", ", fromOtherMods)}");
            ShadersFromOtherMods = fromOtherMods;
            Console.WriteLine("[Blasto] " + Status + "; independent frame/view SSBO slots; displaced tessellation lookup.");
            resources = null;
        }
        catch (Exception ex)
        {
            BuildFailures++;
            Status = "Stock terrain: " + ex.GetBaseException().Message;
            Console.WriteLine("[Blasto] Private terrain build failed; " + Status);
        }
        finally
        {
            originals.CopyTo(stages.Slice(0));
            if (tessellation != null && tessellationOriginals != null) tessellationOriginals.CopyTo(tessellation.Slice(0));
            TerrainAccess.WritePipelines(planet, native);
            TerrainAccess.Layout(planet) = layout;
            resources?.Dispose();
        }
    }

    private static int Substitute(ShaderStages stages, Dictionary<VkShaderStageFlags, VkShaderModule> modules)
    {
        int replaced = 0;
        Span<VkPipelineShaderStageCreateInfo> nativeStages = stages.Slice(0);
        for (int i = 0; i < nativeStages.Length; i++)
            if (modules.TryGetValue(nativeStages[i].Stage, out var module)) { nativeStages[i].Module = module; replaced++; }
        return replaced;
    }

    private sealed class RenderSwap
    {
        public required PlanetRenderer Planet;
        public TerrainPipelines Native;
        public VkPipelineLayout Layout;
        public VkDescriptorSet MarkSet;
        public required TerrainViewDiagnostics Diagnostics;
    }

    private static void BeforeRender(PlanetRenderer __instance, IViewport inViewport, int frameIndex, out RenderSwap? __state)
    {
        __state = null;
        if (_current is not { _disposed: false } owner) return;
        owner.RenderCalls++;
        if (inViewport.ShaderSlot < 0 || inViewport.ShaderSlot >= owner._views.Length) return;
        var diagnostics = owner._views[inViewport.ShaderSlot];
        diagnostics.RenderCalls++;
        diagnostics.IsMain = inViewport.IsMain();
        diagnostics.ViewportType = inViewport.Type.ToString();
        diagnostics.BodyId = "";
        diagnostics.ResetSelection();
        if (!owner.Enabled) { diagnostics.Status = "Effects disabled"; return; }
        if (!owner._resources.TryGetValue(__instance, out var resources))
        { diagnostics.Status = "Private terrain pipeline unavailable"; return; }
        try
        {
            var views = TerrainAccess.Viewports(__instance);
            if (inViewport.ShaderSlot >= views.Length) { diagnostics.Status = "Invalid terrain view slot"; return; }
            var body = views[inViewport.ShaderSlot].NearbyCelestial;
            if (body == null) { diagnostics.Status = "No nearby terrain body"; return; }
            diagnostics.BodyId = body.Id;
            if (!body.IsBillboarded()) { diagnostics.Status = "Body uses distant rendering"; return; }
            if (_active != null) throw new InvalidOperationException("Nested forward planet render is unsupported.");
            var set = resources.Prepare(inViewport, frameIndex, body, owner._marks(), diagnostics, owner.DiagnosticHighlight, owner.Settings);
            diagnostics.Status = diagnostics.SelectedMarkCount > 0 ? "Marks uploaded; waiting for terrain bind" :
                diagnostics.BodyMarkCount == 0 ? "No saved marks on this body" :
                diagnostics.WeakMarkCount == diagnostics.BodyMarkCount ? "Marks below visible strength" : "Marks outside 5 km view range";
            var native = TerrainAccess.ReadPipelines(__instance);
            var swap = new RenderSwap { Planet = __instance, Native = native,
                Layout = TerrainAccess.Layout(__instance), MarkSet = set, Diagnostics = diagnostics };
            // Render picks solid/wire/depth-equal (tessellated or not); swap all six forward pipelines.
            TerrainAccess.WritePipelines(__instance, native.WithForward(resources.Pipelines));
            TerrainAccess.Layout(__instance) = resources.Layout;
            _active = __state = swap;
            owner.SwappedRenders++;
        }
        catch (Exception ex)
        {
            owner.Enabled = false;
            owner.Status = "Stock terrain: " + ex.GetBaseException().Message;
            diagnostics.Status = owner.Status;
            Console.WriteLine("[Blasto] Terrain upload failed; " + owner.Status);
        }
    }

    private static Exception? AfterRender(Exception? __exception, RenderSwap? __state)
    {
        if (__state != null)
        {
            if (__exception != null) __state.Diagnostics.Status = "Terrain draw failed: " + __exception.GetBaseException().Message;
            TerrainAccess.WritePipelines(__state.Planet, __state.Native);
            TerrainAccess.Layout(__state.Planet) = __state.Layout;
            _active = null;
        }
        return __exception;
    }

    private static IEnumerable<CodeInstruction> ReplaceForwardBinding(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int matches = 0;
        MethodInfo replacement = AccessTools.DeclaredMethod(typeof(TerrainBlastRenderer), nameof(BindForward));
        foreach (var instruction in code)
        {
            if (instruction.operand is not MethodInfo method || method.Name != nameof(VkDeviceExtensions.BindDescriptorSets) ||
                method.DeclaringType != typeof(VkDeviceExtensions)) continue;
            if (!method.IsGenericMethod || method.GetGenericArguments()[0] != typeof(CommandBuffer) ||
                method.GetParameters().Length != 6)
                throw new InvalidOperationException("Planet forward descriptor bind signature changed.");
            instruction.opcode = OpCodes.Call;
            instruction.operand = replacement;
            matches++;
        }
        if (matches != 1) throw new InvalidOperationException($"Expected one forward planet descriptor bind, found {matches}.");
        return code;
    }

    private static void BindForward(CommandBuffer command, VkPipelineBindPoint point, VkPipelineLayout layout,
        int firstSet, ReadOnlySpan<VkDescriptorSet> sets, Span<ByteSize32> offsets)
    {
        if (_active == null) { command.BindDescriptorSets(point, layout, firstSet, sets, offsets); return; }
        Span<VkDescriptorSet> privateSets = stackalloc VkDescriptorSet[6];
        sets.CopyTo(privateSets);
        privateSets[2] = _active.MarkSet;
        command.BindDescriptorSets(point, layout, firstSet, privateSets, offsets);
        _active.Diagnostics.DescriptorBinds++;
        if (_current != null) _current.DescriptorBinds++;
        if (_active.Diagnostics.SelectedMarkCount > 0) _active.Diagnostics.Status = "Private terrain bound with marks";
    }

    private static void BeforeNativeDispose(PlanetRenderer __instance)
    {
        if (_current != null && _current._resources.Remove(__instance, out var resources)) resources.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Enabled = false;
        foreach (var resource in _resources.Values) resource.Dispose();
        _resources.Clear();
        _shaderSources.Clear();
        if (_harmony != null)
            foreach (var method in _patched) _harmony.Unpatch(method, HarmonyPatchType.All, _harmony.Id);
        _patched.Clear(); _harmony = null;
        if (ReferenceEquals(_current, this)) _current = null;
        Status = "Stock terrain restored";
    }
}
