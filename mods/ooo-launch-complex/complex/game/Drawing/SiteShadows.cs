// Adapted from KSA-AndoyaSpaceport, src/SiteShadows.cs and AndoyaSpaceport/Shaders/StaticObjectShadowCSM.vert
// (listed in docs/complex/credits.md). Changes: our models come from scene.json, the sphere from the scene's
// shadow casters, the shader is compiled from the text below, the switch is ComplexOptions.Shadows.
//
// MIT License
//
// Copyright (c) 2026 Maximilian Neßlauer
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HarmonyLib;
using KSA;
using Core;
using KSA.Rendering;
using KSA.Rendering.Lighting;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using RenderCore;
using RenderCore.Shaders;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>
/// Draws the site into the cascades of the sun's shadow map (docs/complex/integration.md, "Shadows"). The game draws only
/// the planet, parts, splines and SuperMesh renderables there; static objects receive shadows but cast none. The pass
/// reuses the game's per-frame data: <c>StaticObjectModel.WriteInstancesToGpu</c> writes one indirect draw command per
/// model and viewport, this class remembers which of those belong to the site's casters (opaque bucket, models of the
/// scene's pieces marked <c>shadow</c> and of props at least 0.5 m in radius), and a postfix of
/// <c>PartModelRenderer.DepthData.AddCommandsCSM</c>, once per cascade inside the cascade pass, draws them with a
/// depth-only pipeline made like the parts' CSM pipeline. The site sphere gates each cascade, then submitted
/// model batches are culled by their bounds in that cascade. Glass (blended) and lawns (terrain bucket) cast nothing.
/// </summary>
internal static class SiteShadows
{
    private const string VertexShader = """
#version 450

// Depth of the site's static objects into one cascade of the sun's shadow map: ShadowPassNoPushCSM.vert for the
// instance buffer of StaticObjectModel, which holds only the world matrix.

struct CSMCascade
{
    mat4 viewProj;
    float splitNear;
    float splitFar;
    float invDepthRange;
    float texelWorldSize;
};

// Only the cascades are read; they are the first member of CSMUbo in Lighting/CascadedShadows.glsl.
layout (set = 0, binding = 0) uniform CsmShadows
{
    CSMCascade cascades[6];
} shadowUbo;

layout (location = 0) in vec3 inPos;

struct InstanceData
{
    mat4 WorldMatrix;
};

layout (set = 1, binding = 0) readonly buffer InstanceStorageBlock
{
    InstanceData Data[];
} InstanceStorage;

layout (push_constant) uniform PushConsts
{
    int cascadeIndex;
} pushConsts;

void main()
{
    mat4 worldMatrix = InstanceStorage.Data[gl_InstanceIndex].WorldMatrix;
    gl_Position = shadowUbo.cascades[pushConsts.cascadeIndex].viewProj * (worldMatrix * vec4(inPos, 1.0));
}
""";

    // Cut-out casters (StaticShader: a ThinFilm map and no Alpha map): the same depth with the mask's holes. gl_DrawID
    // counts from 0 in each indirect call, so the first command of the run comes as a push constant.
    private const string CutoutVertexShader = """
#version 460

struct CSMCascade
{
    mat4 viewProj;
    float splitNear;
    float splitFar;
    float invDepthRange;
    float texelWorldSize;
};

layout (set = 0, binding = 0) uniform CsmShadows
{
    CSMCascade cascades[6];
} shadowUbo;

layout (location = 0) in vec3 inPos;
layout (location = 2) in vec2 inUV;

struct InstanceData
{
    mat4 WorldMatrix;
};

layout (set = 1, binding = 0) readonly buffer InstanceStorageBlock
{
    InstanceData Data[];
} InstanceStorage;

layout (push_constant) uniform PushConsts
{
    int cascadeIndex;
    int firstDraw;
} pushConsts;

layout (location = 0) out vec2 outUv;
layout (location = 1) out flat int outDrawIndex;

void main()
{
    mat4 worldMatrix = InstanceStorage.Data[gl_InstanceIndex].WorldMatrix;
    outUv = inUV;
    outDrawIndex = pushConsts.firstDraw + gl_DrawID;
    gl_Position = shadowUbo.cascades[pushConsts.cascadeIndex].viewProj * (worldMatrix * vec4(inPos, 1.0));
}
""";

    // Set 2 is the game's bindless texture library (GpuTextureSystem.Layout), set 3 the static objects' per-draw data
    // (StaticObjectRenderer.PerDrawDataDescriptorSetLayout: the PerDrawData array and the sampler).
    private const string CutoutFragmentShader = """
#version 460
#extension GL_EXT_nonuniform_qualifier : require

layout (set = 2, binding = 0) uniform texture2D globalTextures[];

struct PerDrawData
{
    int diffuseTextureIndex;
    int normalTextureIndex;
    int pbrTextureIndex;
    int emissiveTextureIndex;
    int tfiTextureIndex;
    int alphaTextureIndex;
};

layout (set = 3, binding = 0) readonly buffer PerDrawStorageBlock
{
    PerDrawData Data[];
} perDrawStorageBuffer;

layout (set = 3, binding = 1) uniform sampler textureSampler;

layout (location = 0) in vec2 inUv;
layout (location = 1) in flat int inDrawIndex;

void main()
{
    PerDrawData drawData = perDrawStorageBuffer.Data[inDrawIndex];
""" + StaticShader.Cutout + "\n" + """
}
""";

    /// <summary>Props smaller than this (bounding radius at scale 1, metres) cast nothing.</summary>
    internal const float SmallestProp = 0.5f;

    private static readonly int CommandStride = (int)ByteSize.Of<VkDrawIndexedIndirectCommand>().Bytes;
    private static readonly Dictionary<string, int> CasterKeys = new(StringComparer.Ordinal);

    internal struct CasterBounds
    {
        public Vector3 Min, Max;
        public int Instances;
    }

    private sealed class ViewBounds(int count)
    {
        public readonly CasterBounds[] Casters = new CasterBounds[count];
        public double3 Origin, East, North, Up;
        public int Frame;
    }

    private readonly record struct Batch(int Command, bool Cutout, int Instances, CasterBounds Bounds, string? Key, int Triangles);
    private readonly record struct WriteState(int Command, int FirstInstance, int Caster, bool Cutout, string? Key, int Triangles);

    private sealed class FrameCommands
    {
        public readonly List<(int First, int Count)> Runs = new(64);
        public readonly List<(int First, int Count)> CutoutRuns = new(16);
        public readonly List<Batch> Batches = new(1200);
        public readonly List<(int First, int Count)> Filtered = new(128);
        public readonly List<(int First, int Count)> FilteredCutouts = new(32);
    }

    private static readonly Dictionary<IViewport, FrameCommands[]> Commands = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<IViewport, double3> SphereCentreEgo = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<IViewport, ViewBounds> BoundsByView = new(ReferenceEqualityComparer.Instance);

    private static double3 _sphereCentreSite;
    private static float _sphereRadius;
    private static VkShaderModule _module;
    private static VkPipeline _pipeline;
    private static VkPipelineLayout _pipelineLayout;
    private static VkShaderModule _cutoutVertex;
    private static VkShaderModule _cutoutFragment;
    private static VkPipeline _cutoutPipeline;
    private static VkPipelineLayout _cutoutLayout;
    // Position and UV of DeviceMeshInterleaved's vertex (position, normal, UV); native memory, kept for the game's run.
    private static VertexInput? _cutoutInput;
    private static CascadedShadowSystem? _pipelineCsm;
    private static VkPipeline _pipelineStaticPrePass;
    private static bool _failed;
    private static int _faults;

    internal static bool Installed { get; private set; }

    internal static int CasterModels => CasterKeys.Count;

    internal static double SphereRadius => _sphereRadius;

    /// <summary>Cascades the site was drawn into in the last frame, summed over viewports.</summary>
    internal static int CascadesDrawn { get; private set; }
    internal static bool CullPerCascade { get; set; } = true;
    internal static bool CullOffscreenRays { get; set; } = true;
    internal static int TestedBatches { get; private set; }
    internal static int RejectedBatches { get; private set; }
    internal static int TestedInstances { get; private set; }
    internal static int RejectedInstances { get; private set; }
    internal static double CullMilliseconds { get; private set; }

    private static int _cascadesThisFrame, _testedBatches, _rejectedBatches, _testedInstances, _rejectedInstances;
    private static long _cullTicks;

    internal static string? Problem { get; private set; }

    /// <summary>Patches the game; the casters' sphere is the bounding sphere of the scene's casting pieces.</summary>
    internal static void Install(Harmony harmony, SceneFile scene)
    {
        try
        {
            ComputeSphere(scene);
            harmony.Patch(AccessTools.Method(typeof(StaticObjectRenderer), nameof(StaticObjectRenderer.UpdateRenderData), [typeof(IViewport), typeof(int)]),
                prefix: new HarmonyMethod(typeof(SiteShadows), nameof(UpdateRenderDataPrefix)));
            harmony.Patch(AccessTools.Method(typeof(StaticObjectModel), nameof(StaticObjectModel.WriteInstancesToGpu), [typeof(IViewport), typeof(int)]),
                prefix: new HarmonyMethod(typeof(SiteShadows), nameof(WriteInstancesPrefix)),
                postfix: new HarmonyMethod(typeof(SiteShadows), nameof(WriteInstancesPostfix)));
            harmony.Patch(AccessTools.Method(typeof(PartModelRenderer.DepthData), nameof(PartModelRenderer.DepthData.AddCommandsCSM)),
                postfix: new HarmonyMethod(typeof(SiteShadows), nameof(AddCommandsCsmPostfix)));
            Installed = true;
        }
        catch (Exception ex)
        {
            Fail("not installed: " + ex.Message);
        }
    }

    /// <summary>The casters' models, from the static objects the renderer resolved (once, at its first frame).</summary>
    internal static void ResolveModels(SceneFile scene, StaticObject?[] pieceObjects, StaticObject?[] propObjects,
        out int[][] pieceCasters, out int[][] propCasters)
    {
        CasterKeys.Clear();
        BoundsByView.Clear();
        var objects = new Dictionary<StaticObject, int[]>(ReferenceEqualityComparer.Instance);
        pieceCasters = new int[pieceObjects.Length][];
        propCasters = new int[propObjects.Length][];
        for (int i = 0; i < pieceObjects.Length; i++)
            pieceCasters[i] = scene.Pieces[i].Shadow && pieceObjects[i] is { } so ? ModelIndices(so, objects) : [];
        for (int g = 0; g < propObjects.Length; g++)
            propCasters[g] = scene.Props[g].Sphere >= SmallestProp && propObjects[g] is { } so ? ModelIndices(so, objects) : [];
    }

    private static int[] ModelIndices(StaticObject so, Dictionary<StaticObject, int[]> objects)
    {
        if (objects.TryGetValue(so, out var known)) return known;
        var indices = new List<int>();
        var template = so.Template;
        AddModels(template.Models);
        foreach (var sub in template.SubObjectInstances)
            if (sub.Value is { } value)
                AddModels(value.Models);
        return objects[so] = indices.ToArray();

        void AddModels(List<PartModelModule.Template> models)
        {
            foreach (var model in models)
            {
                if (!model.ShadowCaster) continue;
                if (!CasterKeys.TryGetValue(model.Key, out int index))
                    CasterKeys.Add(model.Key, index = CasterKeys.Count);
                indices.Add(index);
            }
        }
    }

    private static void ComputeSphere(SceneFile scene)
    {
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        foreach (var p in scene.Pieces)
        {
            if (!p.Shadow) continue;
            var c = p.SphereCentre;
            float r = p.SphereRadius;
            minX = Math.Min(minX, c.X - r); maxX = Math.Max(maxX, c.X + r);
            minY = Math.Min(minY, c.Y - r); maxY = Math.Max(maxY, c.Y + r);
            minZ = Math.Min(minZ, c.Z - r); maxZ = Math.Max(maxZ, c.Z + r);
        }
        if (minX > maxX) { _sphereRadius = 0; return; }
        _sphereCentreSite = new double3((minX + maxX) / 2, (minY + maxY) / 2, (minZ + maxZ) / 2);
        double radius = 0;
        foreach (var p in scene.Pieces)
        {
            if (!p.Shadow) continue;
            var c = p.SphereCentre;
            double d = (new double3(c.X, c.Y, c.Z) - _sphereCentreSite).Length() + p.SphereRadius;
            radius = Math.Max(radius, d);
        }
        _sphereRadius = (float)radius;
    }

    /// <summary>From the renderer, per viewport and frame: where the casters' sphere is in this viewport's Ego frame.</summary>
    internal static CasterBounds[]? NoteSite(IViewport viewport, int frame, double3 originEgo, double3 east, double3 north, double3 up)
    {
        var c = _sphereCentreSite;
        SphereCentreEgo[viewport] = originEgo + east * c.X + north * c.Y + up * c.Z;
        if (!CullPerCascade || CasterKeys.Count == 0) return null;
        if (!BoundsByView.TryGetValue(viewport, out var bounds))
            BoundsByView.Add(viewport, bounds = new ViewBounds(CasterKeys.Count));
        Array.Clear(bounds.Casters);
        bounds.Frame = frame;
        (bounds.Origin, bounds.East, bounds.North, bounds.Up) = (originEgo, east, north, up);
        return bounds.Casters;
    }

    // KSA updates the main camera's sun cascades before Universe.UpdateRenderData. Each orthographic matrix's
    // depth column points along the incoming light (increasing depth). Use the actual projection, including in
    // the VAB's stand-in frame. Fall back to all nearby casters if the camera or cascades don't fit this test.
    internal static bool TryShadowRay(IViewport viewport, int frame, out Vector3 direction, out float padding)
    {
        direction = default;
        padding = 0;
        if (!CullPerCascade || !CullOffscreenRays || !ReferenceEquals(viewport, Program.MainViewport) || viewport.GetCamera().Orthographic ||
            !BoundsByView.TryGetValue(viewport, out var view) || view.Frame != frame) return false;
        var csm = Program.GetCSMSystem();
        if (csm?.CascadeData is not { Length: > 0 } cascades || csm.CascadesToRenderThisFrame.Count != cascades.Length)
            return false;

        float maxTexel = 0;
        for (int i = 0; i < cascades.Length; i++)
        {
            ref readonly var cascade = ref cascades[i];
            var m = cascade.ViewProj;
            if (m.M14 != 0 || m.M24 != 0 || m.M34 != 0 || m.M44 != 1 || !(cascade.TexelWorldSize > 0)) return false;
            var axis = Vector3.Normalize(ProjectAxis(view, m.M13, m.M23, m.M33, m.M43).Axis);
            if (i == 0) direction = axis;
            if (!(Vector3.DistanceSquared(direction, axis) < 1e-10f)) return false; // includes degenerate and non-finite axes
            maxTexel = MathF.Max(maxTexel, cascade.TexelWorldSize);
        }
        // ShadowCommon.glsl caps normal offsets at eight texels. Allow another four for the PCF kernel and
        // interpolation, the PCSS search radius in metres, and a metre for bounds and light-direction rounding.
        var settings = csm.CurrentSettings;
        padding = 1 + 12 * maxTexel + MathF.Max(0, MathF.Max(settings.MinPenumbraWorld, settings.MaxPenumbraWorld));
        return float.IsFinite(padding);
    }

    internal static void AddBounds(CasterBounds[] bounds, int[] models, Vector3 centre, float radius)
    {
        if (models.Length == 0) return;
        // Asset export rounds sphere values to decimals. Allow for rounding and float matrix arithmetic.
        var delta = new Vector3(radius + 0.02f);
        Vector3 min = centre - delta, max = centre + delta;
        foreach (int index in models)
        {
            ref var entry = ref bounds[index];
            entry.Min = entry.Instances == 0 ? min : Vector3.Min(entry.Min, min);
            entry.Max = entry.Instances == 0 ? max : Vector3.Max(entry.Max, max);
            entry.Instances++;
        }
    }

    private static void UpdateRenderDataPrefix(IViewport viewport, int frameIndex)
    {
        if (Commands.TryGetValue(viewport, out FrameCommands[]? frames) && frameIndex < frames.Length)
        {
            frames[frameIndex].Runs.Clear();
            frames[frameIndex].CutoutRuns.Clear();
            frames[frameIndex].Batches.Clear();
        }
        CascadesDrawn = _cascadesThisFrame;
        (TestedBatches, RejectedBatches, TestedInstances, RejectedInstances) =
            (_testedBatches, _rejectedBatches, _testedInstances, _rejectedInstances);
        CullMilliseconds = _cullTicks * 1000.0 / Stopwatch.Frequency;
        _testedBatches = _rejectedBatches = _testedInstances = _rejectedInstances = 0;
        _cullTicks = 0;
        _cascadesThisFrame = 0;
    }

    private static void WriteInstancesPrefix(StaticObjectModel __instance, IViewport viewport, int frameIndex, out WriteState __state)
    {
        __state = new WriteState(-1, 0, 0, false, null, 0);
        if (!ComplexOptions.Shadows || RenderDiagnostics.HideShadows || __instance.Bucket != StaticObjectModel.DrawBucket.Opaque) return;
        if (!CasterKeys.TryGetValue(__instance.Template.Key, out int index)) return;
        var data = StaticObjectModel.Shared.ViewportData.TryGet(viewport, StaticObjectModel.DrawBucket.Opaque);
        int count = data == null ? 0 : (int)data.DrawCommandVectors[frameIndex].ElementCount;
        int first = data == null ? 0 : (int)data.PerInstanceDataVectors[frameIndex].ElementCount;
        bool measure = RenderDiagnostics.CollectShadows(viewport);
        __state = new WriteState(count, first, index, IsCutout(__instance),
            measure ? __instance.Template.Key : null,
            measure ? (__instance.Template.Mesh?.Value?.DeviceMeshInterleaved?.IndexCount ?? 0) / 3 : 0);
    }

    /// <summary>StaticShader's cutout marker: a ThinFilm map and no Alpha map.</summary>
    internal static bool IsCutout(StaticObjectModel model) =>
        model.Template.Material?.Value is { AlphaMap: null, ThinFilmMap: not null };

    // WriteInstancesToGpu adds one command when the model has instances in this viewport, so a grown count marks the
    // command of a caster at the old count.
    private static void WriteInstancesPostfix(IViewport viewport, int frameIndex, WriteState __state)
    {
        int count = __state.Command;
        if (count < 0) return;
        var data = StaticObjectModel.Shared.ViewportData.TryGet(viewport, StaticObjectModel.DrawBucket.Opaque);
        if (data == null || (int)data.DrawCommandVectors[frameIndex].ElementCount != count + 1) return;
        if (!Commands.TryGetValue(viewport, out FrameCommands[]? frames))
        {
            frames = new FrameCommands[data.DrawCommandVectors.Length];
            for (int i = 0; i < frames.Length; i++) frames[i] = new FrameCommands();
            Commands.Add(viewport, frames);
        }
        var frame = frames[frameIndex];
        AppendRun(__state.Cutout ? frame.CutoutRuns : frame.Runs, count);
        if (!CullPerCascade && __state.Key == null) return;
        int instances = (int)data.PerInstanceDataVectors[frameIndex].ElementCount - __state.FirstInstance;
        CasterBounds bounds = default;
        if (BoundsByView.TryGetValue(viewport, out var view) && view.Frame == frameIndex)
        {
            var candidate = view.Casters[__state.Caster];
            // The same game model can also be submitted by a caller outside the site renderer.
            if (candidate.Instances == instances) bounds = candidate;
        }
        frame.Batches.Add(new Batch(count, __state.Cutout, instances, bounds, __state.Key, __state.Triangles));
    }

    private static void AppendRun(List<(int First, int Count)> runs, int count)
    {
        if (runs.Count > 0 && runs[^1].First + runs[^1].Count == count)
            runs[^1] = (runs[^1].First, runs[^1].Count + 1);
        else
            runs.Add((count, 1));
    }

    private static void AddCommandsCsmPostfix(CommandBuffer inCmdBuffer, IViewport viewport, int inFrameIndex, int inCascade)
    {
        if (!ComplexOptions.Shadows || RenderDiagnostics.HideShadows || _failed) return;
        try
        {
            if (!Commands.TryGetValue(viewport, out FrameCommands[]? frames) || inFrameIndex >= frames.Length) return;
            var frame = frames[inFrameIndex];
            var runs = frame.Runs;
            var cutoutRuns = frame.CutoutRuns;
            if (runs.Count + cutoutRuns.Count == 0 || !SphereCentreEgo.TryGetValue(viewport, out double3 centre)) return;
            CascadedShadowSystem csm = Program.GetCSMSystem();
            var cascade = csm.CascadeData[inCascade].ViewProj;
            if (!OverlapsCascade(cascade, centre)) return;
            var data = StaticObjectModel.Shared.ViewportData.TryGet(viewport, StaticObjectModel.DrawBucket.Opaque);
            if (data == null || !EnsurePipeline(csm)) return;
            if (CullPerCascade && frame.Batches.Count > 0 && BoundsByView.TryGetValue(viewport, out var view)
                && view.Frame == inFrameIndex)
            {
                FilterCascade(frame, cascade, view);
                runs = frame.Filtered;
                cutoutRuns = frame.FilteredCutouts;
                if (runs.Count + cutoutRuns.Count == 0) return;
            }
            else if (RenderDiagnostics.CollectShadows(viewport))
                foreach (var batch in frame.Batches) CountShadow(batch);
            inCmdBuffer.BindPipeline(VkPipelineBindPoint.Graphics, _pipeline);
            inCmdBuffer.SetDepthBias(csm.CurrentSettings.VkDepthBias, 0f, csm.CurrentSettings.VkSlopeBias);
            VkDescriptorSet csmSet = csm.DescriptorSet;
            ByteSize32 csmOffset = csm.DescriptorDynamicOffset!.Value;
            inCmdBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, _pipelineLayout, 0,
                new ReadOnlySpan<VkDescriptorSet>(in csmSet), new Span<ByteSize32>(ref csmOffset));
            inCmdBuffer.BindDescriptorSet(VkPipelineBindPoint.Graphics, _pipelineLayout, 1,
                data.PerInstanceDescriptorSets[inFrameIndex], default(Span<ByteSize32>));
            inCmdBuffer.PushConstants(_pipelineLayout, VkShaderStageFlags.VertexBit, ByteSize.Zero, inCascade);
            DeviceMeshInterleaved.Shared.BindBuffers(inCmdBuffer);
            DeviceVector commands = data.DrawCommandVectors[inFrameIndex];
            // Without our static shader the cut-out pieces are drawn whole, as cards, and cast that way here too.
            bool cut = StaticShader.Active && _cutoutPipeline.VkHandle != 0;
            foreach ((int first, int count) in runs)
                inCmdBuffer.DrawIndexedIndirect(commands.VkBuffer, commands.Offset + (ulong)(first * CommandStride), count,
                    ByteSize.Of<VkDrawIndexedIndirectCommand>());
            if (!cut)
                foreach ((int first, int count) in cutoutRuns)
                    inCmdBuffer.DrawIndexedIndirect(commands.VkBuffer, commands.Offset + (ulong)(first * CommandStride), count,
                        ByteSize.Of<VkDrawIndexedIndirectCommand>());
            else if (cutoutRuns.Count > 0)
            {
                inCmdBuffer.BindPipeline(VkPipelineBindPoint.Graphics, _cutoutPipeline);
                inCmdBuffer.BindDescriptorSets(VkPipelineBindPoint.Graphics, _cutoutLayout, 0,
                    new ReadOnlySpan<VkDescriptorSet>(in csmSet), new Span<ByteSize32>(ref csmOffset));
                inCmdBuffer.BindDescriptorSet(VkPipelineBindPoint.Graphics, _cutoutLayout, 1,
                    data.PerInstanceDescriptorSets[inFrameIndex], default(Span<ByteSize32>));
                inCmdBuffer.BindDescriptorSet(VkPipelineBindPoint.Graphics, _cutoutLayout, 2,
                    Program.Instance.TextureSystem.DescriptorSet, default(Span<ByteSize32>));
                inCmdBuffer.BindDescriptorSet(VkPipelineBindPoint.Graphics, _cutoutLayout, 3,
                    data.PerDrawDescriptorSets[inFrameIndex], default(Span<ByteSize32>));
                foreach ((int first, int count) in cutoutRuns)
                {
                    inCmdBuffer.PushConstants(_cutoutLayout, VkShaderStageFlags.VertexBit, ByteSize.Zero, new int2(inCascade, first));
                    inCmdBuffer.DrawIndexedIndirect(commands.VkBuffer, commands.Offset + (ulong)(first * CommandStride), count,
                        ByteSize.Of<VkDrawIndexedIndirectCommand>());
                }
            }
            _cascadesThisFrame++;
        }
        catch (Exception ex)
        {
            if (++_faults >= 3) Fail("switched off after three faults: " + ex.Message);
        }
    }

    private static void FilterCascade(FrameCommands frame, in float4x4 cascade, ViewBounds view)
    {
        long start = Stopwatch.GetTimestamp();
        frame.Filtered.Clear();
        frame.FilteredCutouts.Clear();
        var x = ProjectAxis(view, cascade.M11, cascade.M21, cascade.M31, cascade.M41);
        var y = ProjectAxis(view, cascade.M12, cascade.M22, cascade.M32, cascade.M42);
        var z = ProjectAxis(view, cascade.M13, cascade.M23, cascade.M33, cascade.M43);
        foreach (var batch in frame.Batches)
        {
            _testedBatches++;
            _testedInstances += batch.Instances;
            if (batch.Bounds.Instances != 0 &&
                (Outside(batch.Bounds, x, symmetric: true) || Outside(batch.Bounds, y, symmetric: true) ||
                 Outside(batch.Bounds, z, symmetric: false)))
            {
                _rejectedBatches++;
                _rejectedInstances += batch.Instances;
                continue;
            }
            AppendRun(batch.Cutout ? frame.FilteredCutouts : frame.Filtered, batch.Command);
            CountShadow(batch);
        }
        _cullTicks += Stopwatch.GetTimestamp() - start;
    }

    private static void CountShadow(in Batch batch)
    {
        if (batch.Key is { } key)
            RenderDiagnostics.AddShadow(key, batch.Instances, (long)batch.Triangles * batch.Instances);
    }

    private static (Vector3 Axis, Vector3 Absolute, float Offset) ProjectAxis(ViewBounds view, float x, float y, float z, float w)
    {
        var column = new double3(x, y, z);
        var axis = new Vector3((float)double3.Dot(view.East, column), (float)double3.Dot(view.North, column),
            (float)double3.Dot(view.Up, column));
        return (axis, Vector3.Abs(axis), (float)double3.Dot(view.Origin, column) + w);
    }

    // The sun-facing near plane stays open because the depth pass clamps it.
    private static bool Outside(in CasterBounds box, (Vector3 Axis, Vector3 Absolute, float Offset) plane, bool symmetric)
    {
        const float edge = 1.0005f;
        var centre = (box.Min + box.Max) * 0.5f;
        var extent = (box.Max - box.Min) * 0.5f;
        float projected = Vector3.Dot(centre, plane.Axis) + plane.Offset;
        if (symmetric) projected = MathF.Abs(projected);
        return projected - Vector3.Dot(extent, plane.Absolute) > edge;
    }

    // The cascade matrices are orthographic and map the eye frame to clip space with row vectors (clip = p * M), so
    // column j of the upper 3x3 block scales clip coordinate j. A caster shades receivers at the same light-space x and y,
    // so the sphere can cast into the cascade only when it overlaps x and y in [-1, 1]; the far plane is just behind the
    // farthest receiver as seen from the sun, so a sphere wholly beyond it shades none. The near plane is not tested:
    // the pipeline clamps depth and a caster between the sun and the near plane still casts.
    private static bool OverlapsCascade(in float4x4 viewProj, double3 centreEgo)
    {
        float4 c = float4.Transform(new float4((float)centreEgo.X, (float)centreEgo.Y, (float)centreEgo.Z, 1f), viewProj);
        float rx = _sphereRadius * MathF.Sqrt(viewProj.M11 * viewProj.M11 + viewProj.M21 * viewProj.M21 + viewProj.M31 * viewProj.M31);
        float ry = _sphereRadius * MathF.Sqrt(viewProj.M12 * viewProj.M12 + viewProj.M22 * viewProj.M22 + viewProj.M32 * viewProj.M32);
        float rz = _sphereRadius * MathF.Sqrt(viewProj.M13 * viewProj.M13 + viewProj.M23 * viewProj.M23 + viewProj.M33 * viewProj.M33);
        return MathF.Abs(c.X) - rx <= 1f && MathF.Abs(c.Y) - ry <= 1f && c.Z - rz <= 1f;
    }

    // The pipeline depends on the cascades' descriptor set layout and target format, which live as long as the cascade system
    // (one for the whole run: a new map size resizes its target in place, and our viewport is dynamic), and on the shaders
    // and settings that Program.RebuildRenderer reloads, which StaticObjectRenderer.Rebuild marks with a new pre-pass
    // pipeline (our shader switch does too). That runs with the device idle, so the old pipeline is out of use when the
    // first frame after it builds a new one.
    private static bool EnsurePipeline(CascadedShadowSystem csm)
    {
        if (_pipeline.VkHandle != 0 && ReferenceEquals(csm, _pipelineCsm) && _pipelineStaticPrePass.VkHandle == StaticObjectRenderer.PrePassPipeline.VkHandle)
            return true;
        try
        {
            return BuildPipeline(csm);
        }
        catch (Exception ex)
        {
            Fail("the shadow pipeline failed to build: " + ex.Message);
            return false;
        }
    }

    private static unsafe bool BuildPipeline(CascadedShadowSystem csm)
    {
        DeviceEx device = Program.GetRenderer().Device;
        DestroyPipeline(device);
        if (_module.VkHandle == 0)
            _module = ShaderModuleUtils.FromString(device, Encoding.UTF8.GetBytes(VertexShader), VkShaderStageFlags.VertexBit,
                ShaderModuleUtils.CloneDefaultCompileOptions(), "PreGameComplex_StaticObjectShadowCSM.vert"u8);

        var pushRange = new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit, Offset = ByteSize.Zero, Size = ByteSize.Of<int>() };
        VkDescriptorSetLayout* setLayouts = stackalloc VkDescriptorSetLayout[2];
        setLayouts[0] = csm.DescriptorSetLayout;
        setLayouts[1] = StaticObjectRenderer.PerInstanceDataDescriptorSetLayout;
        _pipelineLayout = device.CreatePipelineLayout(new ReadOnlySpan<VkDescriptorSetLayout>(setLayouts, 2),
            new ReadOnlySpan<VkPushConstantRange>(in pushRange), null);

        var stage = new VkPipelineShaderStageCreateInfo { Name = Presets.Entrypoint.Main, Module = _module, Stage = VkShaderStageFlags.VertexBit };
        // DepthData.VertexInput is native memory that only PartModelRenderer.DepthData.Dispose frees, at the game's end.
        VkPipelineRasterizationStateCreateInfo rasterization = PartModelRenderer.DepthData.CreateRasterizationStateCreateInfo();
        // The same dynamic states as the game's own cascade pipelines (PartModelRenderer.DepthData, SplineRenderer): the
        // cascade system sets viewport and scissor once per cascade, and a baked viewport here would leave them undefined
        // for the game's draws after ours and keep the old map size after a resize.
        VkDynamicState* dynamicStates = stackalloc VkDynamicState[3] { VkDynamicState.DepthBias, VkDynamicState.Viewport, VkDynamicState.Scissor };
        var dynamicState = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 3, DynamicStates = dynamicStates };
        var info = new VkGraphicsPipelineCreateInfo
        {
            Layout = _pipelineLayout,
            StageCount = 1,
            Stages = &stage,
            DynamicState = &dynamicState,
            VertexInputState = PartModelRenderer.DepthData.VertexInput,
            InputAssemblyState = Presets.InputAssembly.TriangleList,
            RasterizationState = &rasterization,
            DepthStencilState = Presets.DepthStencil.DepthTestWrite,
            ColorBlendState = Presets.BlendState.BlendNone
        };
        csm.SetupGraphicsPipeline(ref info);
        _pipeline = device.CreateGraphicsPipeline(PipelineCaches.Shared, info, null);
        if (_pipeline.VkHandle == 0)
        {
            Fail("the shadow pipeline failed to build");
            return false;
        }
        BuildCutoutPipeline(csm, device, rasterization, dynamicState);
        _pipelineCsm = csm;
        _pipelineStaticPrePass = StaticObjectRenderer.PrePassPipeline;
        return true;
    }

    // The cut-out casters' pipeline; when it does not build they cast whole (cards), one line in the log.
    private static unsafe void BuildCutoutPipeline(CascadedShadowSystem csm, DeviceEx device, VkPipelineRasterizationStateCreateInfo rasterization,
        VkPipelineDynamicStateCreateInfo dynamicState)
    {
        try
        {
            if (_cutoutVertex.VkHandle == 0)
                _cutoutVertex = ShaderModuleUtils.FromString(device, Encoding.UTF8.GetBytes(CutoutVertexShader), VkShaderStageFlags.VertexBit,
                    ShaderModuleUtils.CloneDefaultCompileOptions(), "PreGameComplex_StaticObjectShadowCutout.vert"u8);
            if (_cutoutFragment.VkHandle == 0)
                _cutoutFragment = ShaderModuleUtils.FromString(device, Encoding.UTF8.GetBytes(CutoutFragmentShader), VkShaderStageFlags.FragmentBit,
                    ShaderModuleUtils.CloneDefaultCompileOptions(), "PreGameComplex_StaticObjectShadowCutout.frag"u8);
            _cutoutInput ??= new VertexInput(1, 2)
                .AddBinding(0, ByteSize.Of<float3>(2) + ByteSize.Of<float2>(), VkVertexInputRate.Vertex)
                .AddAttribute(0, 0, VkFormat.R32G32B32SFloat, new ByteSize(0u))
                .AddAttribute(2, 0, VkFormat.R32G32SFloat, new ByteSize(24u));

            var pushRange = new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit, Offset = ByteSize.Zero, Size = ByteSize.Of<int2>() };
            VkDescriptorSetLayout* setLayouts = stackalloc VkDescriptorSetLayout[4];
            setLayouts[0] = csm.DescriptorSetLayout;
            setLayouts[1] = StaticObjectRenderer.PerInstanceDataDescriptorSetLayout;
            setLayouts[2] = Program.Instance.TextureSystem.Layout;
            setLayouts[3] = StaticObjectRenderer.PerDrawDataDescriptorSetLayout;
            _cutoutLayout = device.CreatePipelineLayout(new ReadOnlySpan<VkDescriptorSetLayout>(setLayouts, 4),
                new ReadOnlySpan<VkPushConstantRange>(in pushRange), null);

            VkPipelineShaderStageCreateInfo* stages = stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0] = new VkPipelineShaderStageCreateInfo { Name = Presets.Entrypoint.Main, Module = _cutoutVertex, Stage = VkShaderStageFlags.VertexBit };
            stages[1] = new VkPipelineShaderStageCreateInfo { Name = Presets.Entrypoint.Main, Module = _cutoutFragment, Stage = VkShaderStageFlags.FragmentBit };
            var info = new VkGraphicsPipelineCreateInfo
            {
                Layout = _cutoutLayout,
                StageCount = 2,
                Stages = stages,
                DynamicState = &dynamicState,
                VertexInputState = _cutoutInput,
                InputAssemblyState = Presets.InputAssembly.TriangleList,
                RasterizationState = &rasterization,
                DepthStencilState = Presets.DepthStencil.DepthTestWrite,
                ColorBlendState = Presets.BlendState.BlendNone
            };
            csm.SetupGraphicsPipeline(ref info);
            _cutoutPipeline = device.CreateGraphicsPipeline(PipelineCaches.Shared, info, null);
            if (_cutoutPipeline.VkHandle == 0) throw new InvalidOperationException("no pipeline");
        }
        catch (Exception ex)
        {
            _cutoutPipeline = default;
            Console.WriteLine("ooo-launch-complex: launch-complex: cut-out shadows off, leaves cast whole: " + ex.Message);
        }
    }

    private static void DestroyPipeline(DeviceEx device)
    {
        if (_pipeline.VkHandle != 0) device.DestroyPipeline(_pipeline, null);
        if (_pipelineLayout.VkHandle != 0) device.DestroyPipelineLayout(_pipelineLayout, null);
        if (_cutoutPipeline.VkHandle != 0) device.DestroyPipeline(_cutoutPipeline, null);
        if (_cutoutLayout.VkHandle != 0) device.DestroyPipelineLayout(_cutoutLayout, null);
        _pipeline = default;
        _pipelineLayout = default;
        _cutoutPipeline = default;
        _cutoutLayout = default;
    }

    private static void Fail(string message)
    {
        _failed = true;
        Problem = "shadows " + message;
        ComplexOptions.Shadows = false;
        Console.WriteLine("ooo-launch-complex: launch-complex: " + Problem);
    }
}
