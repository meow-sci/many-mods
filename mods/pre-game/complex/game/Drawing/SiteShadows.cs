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
using MeowSci.PreGame.Complex.Core;
using RenderCore;
using RenderCore.Shaders;

namespace MeowSci.PreGame.Complex.Drawing;

/// <summary>
/// Draws the site into the cascades of the sun's shadow map (docs/complex/integration.md, "Shadows"). The game draws only
/// the planet, parts, splines and SuperMesh renderables there; static objects receive shadows but cast none. The pass
/// reuses the game's per-frame data: <c>StaticObjectModel.WriteInstancesToGpu</c> writes one indirect draw command per
/// model and viewport, this class remembers which of those belong to the site's casters (opaque bucket, models of the
/// scene's pieces marked <c>shadow</c> and of props at least 0.5 m in radius), and a postfix of
/// <c>PartModelRenderer.DepthData.AddCommandsCSM</c>, once per cascade inside the cascade pass, draws them with a
/// depth-only pipeline made like the parts' CSM pipeline, when the casters' sphere can shade that cascade. Glass
/// (blended) and lawns (terrain bucket) cast nothing. Allocates nothing per frame once every viewport has been seen.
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

    /// <summary>Props smaller than this (bounding radius at scale 1, metres) cast nothing.</summary>
    internal const float SmallestProp = 0.5f;

    private static readonly int CommandStride = (int)ByteSize.Of<VkDrawIndexedIndirectCommand>().Bytes;
    private static readonly HashSet<string> CasterKeys = new(StringComparer.Ordinal);

    private sealed class FrameCommands
    {
        public readonly List<(int First, int Count)> Runs = new(64);
    }

    private static readonly Dictionary<IViewport, FrameCommands[]> Commands = new(ReferenceEqualityComparer.Instance);
    private static readonly Dictionary<IViewport, double3> SphereCentreEgo = new(ReferenceEqualityComparer.Instance);

    private static double3 _sphereCentreSite;
    private static float _sphereRadius;
    private static VkShaderModule _module;
    private static VkPipeline _pipeline;
    private static VkPipelineLayout _pipelineLayout;
    private static CascadedShadowSystem? _pipelineCsm;
    private static VkPipeline _pipelineStaticPrePass;
    private static bool _failed;
    private static int _faults;

    internal static bool Installed { get; private set; }

    internal static int CasterModels => CasterKeys.Count;

    internal static double SphereRadius => _sphereRadius;

    /// <summary>Cascades the site was drawn into in the last frame, summed over viewports.</summary>
    internal static int CascadesDrawn { get; private set; }

    private static int _cascadesThisFrame;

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
    internal static void ResolveModels(SceneFile scene, StaticObject?[] pieceObjects, StaticObject?[] propObjects)
    {
        for (int i = 0; i < pieceObjects.Length; i++)
            if (scene.Pieces[i].Shadow && pieceObjects[i] is { } so) AddModels(so);
        for (int g = 0; g < propObjects.Length; g++)
            if (scene.Props[g].Sphere >= SmallestProp && propObjects[g] is { } so) AddModels(so);
    }

    private static void AddModels(StaticObject so)
    {
        var template = so.Template;
        foreach (var model in template.Models)
            if (model.ShadowCaster) CasterKeys.Add(model.Key);
        foreach (var sub in template.SubObjectInstances)
            if (sub.Value is { } value)
                foreach (var model in value.Models)
                    if (model.ShadowCaster) CasterKeys.Add(model.Key);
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
    internal static void NoteSite(IViewport viewport, double3 originEgo, double3 east, double3 north, double3 up)
    {
        var c = _sphereCentreSite;
        SphereCentreEgo[viewport] = originEgo + east * c.X + north * c.Y + up * c.Z;
    }

    private static void UpdateRenderDataPrefix(IViewport viewport, int frameIndex)
    {
        if (Commands.TryGetValue(viewport, out FrameCommands[]? frames) && frameIndex < frames.Length)
            frames[frameIndex].Runs.Clear();
        CascadesDrawn = _cascadesThisFrame;
        _cascadesThisFrame = 0;
    }

    private static void WriteInstancesPrefix(StaticObjectModel __instance, IViewport viewport, int frameIndex, out int __state)
    {
        __state = -1;
        if (!ComplexOptions.Shadows || __instance.Bucket != StaticObjectModel.DrawBucket.Opaque) return;
        if (!CasterKeys.Contains(__instance.Template.Key)) return;
        var data = StaticObjectModel.Shared.ViewportData.TryGet(viewport, StaticObjectModel.DrawBucket.Opaque);
        __state = data == null ? 0 : (int)data.DrawCommandVectors[frameIndex].ElementCount;
    }

    // WriteInstancesToGpu adds one command when the model has instances in this viewport, so a grown count marks the
    // command of a caster at the old count.
    private static void WriteInstancesPostfix(IViewport viewport, int frameIndex, int __state)
    {
        if (__state < 0) return;
        var data = StaticObjectModel.Shared.ViewportData.TryGet(viewport, StaticObjectModel.DrawBucket.Opaque);
        if (data == null || (int)data.DrawCommandVectors[frameIndex].ElementCount != __state + 1) return;
        if (!Commands.TryGetValue(viewport, out FrameCommands[]? frames))
        {
            frames = new FrameCommands[data.DrawCommandVectors.Length];
            for (int i = 0; i < frames.Length; i++) frames[i] = new FrameCommands();
            Commands.Add(viewport, frames);
        }
        var runs = frames[frameIndex].Runs;
        if (runs.Count > 0 && runs[^1].First + runs[^1].Count == __state)
            runs[^1] = (runs[^1].First, runs[^1].Count + 1);
        else
            runs.Add((__state, 1));
    }

    private static void AddCommandsCsmPostfix(CommandBuffer inCmdBuffer, IViewport viewport, int inFrameIndex, int inCascade)
    {
        if (!ComplexOptions.Shadows || _failed) return;
        try
        {
            if (!Commands.TryGetValue(viewport, out FrameCommands[]? frames) || inFrameIndex >= frames.Length) return;
            var runs = frames[inFrameIndex].Runs;
            if (runs.Count == 0 || !SphereCentreEgo.TryGetValue(viewport, out double3 centre)) return;
            CascadedShadowSystem csm = Program.GetCSMSystem();
            if (!OverlapsCascade(csm.CascadeData[inCascade].ViewProj, centre)) return;
            var data = StaticObjectModel.Shared.ViewportData.TryGet(viewport, StaticObjectModel.DrawBucket.Opaque);
            if (data == null || !EnsurePipeline(csm)) return;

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
            foreach ((int first, int count) in runs)
                inCmdBuffer.DrawIndexedIndirect(commands.VkBuffer, commands.Offset + (ulong)(first * CommandStride), count,
                    ByteSize.Of<VkDrawIndexedIndirectCommand>());
            _cascadesThisFrame++;
        }
        catch (Exception ex)
        {
            if (++_faults >= 3) Fail("switched off after three faults: " + ex.Message);
        }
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

    // The pipeline depends on the cascades' descriptor set layout and render target, which Program.RebuildShadowRenderers
    // replaces, and on the shaders and settings that Program.RebuildRenderer reloads, which StaticObjectRenderer.Rebuild
    // marks with a new pre-pass pipeline (our shader switch does too). Both run with the device idle, so the old pipeline
    // is out of use when the first frame after them builds a new one.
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
        VkDynamicState* dynamicStates = stackalloc VkDynamicState[1] { VkDynamicState.DepthBias };
        var dynamicState = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 1, DynamicStates = dynamicStates };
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
        _pipelineCsm = csm;
        _pipelineStaticPrePass = StaticObjectRenderer.PrePassPipeline;
        return true;
    }

    private static void DestroyPipeline(DeviceEx device)
    {
        if (_pipeline.VkHandle != 0) device.DestroyPipeline(_pipeline, null);
        if (_pipelineLayout.VkHandle != 0) device.DestroyPipelineLayout(_pipelineLayout, null);
        _pipeline = default;
        _pipelineLayout = default;
    }

    private static void Fail(string message)
    {
        _failed = true;
        Problem = "shadows " + message;
        ComplexOptions.Shadows = false;
        Console.WriteLine("pre-game: launch-complex: " + Problem);
    }
}
