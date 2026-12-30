---
type: Touchpoint Map
title: blasto game touchpoints
description: Blasto swaps KSA's forward terrain pipelines for private ones built from transformed Planet shaders with a cloned descriptor set 2, captures nozzle state on physics workers and drives native dust; its riskiest seam is the PlanetRenderer pipeline build and Render transpiler.
tags: [ksa, upgrade, blasto, renderer, shaders, celestials, terrain, particles, vehicles, saves, lifecycle, ui, imgui]
resource: ../../../mods/blasto/
verified_build: 2026.12.16.6121
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# Summary

Blasto leaves persistent rocket-exhaust marks and landing dust on terrain. It replaces the forward terrain
pipelines of `PlanetRenderer` with private copies built by calling the game's own `CreateRenderPipelines` on
transformed `Planet.vert` / `PlanetTessEvaluation.tese` / `Planet.frag` modules and a private pipeline layout
whose set 2 is the native terrain set plus a fragment storage buffer at binding 13; a transpiler swaps set 2
at the single descriptor bind in `PlanetRenderer.Render`. It also reads private `PlanetRenderer` fields,
copies nozzle state on physics workers, spawns native volumetric dust and writes a save sidecar.

How it fails: a missing Harmony target, private field or transpiler anchor throws in `Mod.BeforeMain`, which
unpatches everything and shows `Initialization failed: ...` (loud, whole mod off). Schema, GPU-limit and
shader-anchor checks at the first terrain build refuse the private pipeline and keep stock terrain
(`Private terrain build failed; Stock terrain: ...`, `BuildFailures` in diagnostics). The dangerous breaks
are the ones that pass both: a pipeline field the private build overwrites without restoring (native handle
leaked, stock terrain then drawn with Blasto's layout or a destroyed pipeline), set-2 binding numbers/stages
that drift while their counts stay equal, a changed shader position space (marks slide or vanish), or a save
path that stops reaching the sidecar hooks. Those damage stock terrain or saves for every player. There is
no game-version gate: an unreviewed build runs the private pipeline.

Riskiest seam: `PlanetRenderer.BuildRenderPipeline` / `CreateRenderPipelines` / `Render` (the set of pipeline
fields written, the layout used, the single six-set bind). 6067 added the shadow pre-pass pipeline pair
there; only the `CreateRenderPipelines` signature change made it loud.

# Fast path

```sh
# from the repository root (Windows: python, not python3)
dotnet build mods/blasto/Blasto.slnx -c Release
dotnet run -c Release --no-build --project mods/blasto/tests/Blasto.Tests.csproj          # 36 game-free checks
dotnet run --file mods/blasto/tools/inspect_host.cs -- ../ksa-game-assemblies/current/dll/KSA.dll artifacts/stage/blasto/Blasto.dll
bash mods/blasto/tools/validate-shaders.sh        # needs glslc + spirv-val (glslangValidator optional for linking)
python tools/release/validate-stage.py artifacts/stage/blasto --mod-id blasto --project mods/blasto/Blasto.csproj
python tools/release/check-release-archive.py artifacts/stage/blasto artifacts/dist/blasto-<version>.zip

# what moved in the coupled game code
OLD=../ksa-game-assemblies_prev/current NEW=../ksa-game-assemblies/current
git diff --no-index $OLD/decomp/KSA/PlanetRenderer.cs $NEW/decomp/KSA/PlanetRenderer.cs     # read the whole diff
git diff --no-index --stat $OLD/Content/Core/Shaders/Planet $NEW/Content/Core/Shaders/Planet
git diff --no-index $OLD/Content/Core/Shaders/Common/Planet.glsl $NEW/Content/Core/Shaders/Common/Planet.glsl
for f in Celestial CelestialTerrain CelestialTemplate VehicleUpdateState RocketNozzleState RocketNozzle Universe \
         Program GameSave UncompressedSave SaveSystemSwap ViewportRegistry GlobalShaderBindings AmbientOcclusionRenderer; do
  cmp -s $OLD/decomp/KSA/$f.cs $NEW/decomp/KSA/$f.cs || echo "changed $f"; done
for d in Brutal.Vulkan Brutal.Vulkan.Abstractions Brutal.ShaderC Brutal.ImGui; do
  cmp -s $OLD/dll/$d.dll $NEW/dll/$d.dll && echo "same $d"; done

# in game (one game at a time)
harness/ksa-agent --mod blasto launch --build
for s in smoke test-mark exhaust rebuild tuning saves window; do harness/ksa-agent --mod blasto run $s; done
harness/ksa-agent logs          # [Blasto] lines, Vulkan validation errors
harness/ksa-agent stop
harness/ksa-agent --mod blasto launch --build --profile blasto-reflections
harness/ksa-agent --mod blasto run reflections
harness/ksa-agent stop
```

`inspect_host.cs` reads KSA.dll metadata and IL only: every Harmony target signature, the argument names
Harmony binds, the 20 private `PlanetRenderer` fields, exactly one six-parameter `BindDescriptorSets` in
`Render`, `Render` reading the six forward pipelines and none of the four pre-pass ones, `CreateRenderPipelines`
storing exactly the ten pipeline fields `TerrainPipelines` owns and reading `_renderPipelineLayout`,
`BuildRenderPipeline` calling `CreateRenderPipelines` twice, `ApplyLoaded` calling `DeserializeSave`, and
`LoadSystem`/`SwapSystem` calling `CreateSystem`. It does not execute Harmony or Vulkan.

`Blasto.Tests` references the game-free SurfaceMarks project and links portable sources (`Core/`, save codec, `TerrainShaderSource`,
`TerrainGpuCapabilities`, `BlastVisualMath`); `--export-shaders <Shaders> <out>` writes Blasto's exact shader
transforms, which is what `validate-shaders.sh` compiles. A green build and green tests say nothing about the
game coupling.

**No glslc on the machine (Windows, AlexPC on 6067):** `validate-shaders.sh` exits 2. The equivalent check
used for 6067: export the transforms with `--export-shaders`, then compile stock and transformed `Planet.vert`,
`PlanetTessEvaluation.tese`, `Planet.frag` (plus stock `PlanetTessControl.tesc`, `PlanetShadowPrePass.frag`,
`PlanetDepth.frag`) with the game's own `Brutal.ShaderC` from a scratch console project referencing
`current/dll/Brutal.ShaderC.dll` (+ `Brutal.Strings/Interop/Core/Memory/Numerics/Collections/Logging`), with
`shaderc_shared.dll` and `SPIRV-Tools-shared.dll` copied from the game install beside `Brutal.ShaderC.dll`
(its static constructor loads `shaderc_shared` from its own folder). Use the game's runtime options:
`SetDefaultIncludeCallbacks`, `SetTargetEnv(Vulkan, EnvVersion.Vulkan_1_4)`, `SetTargetSpirv(SpirvVersion._1_6)`,
optional `RAY_QUERIES_SUPPORTED` macro, and the **stock absolute path** as input name (Blasto does the same at
runtime, so `../Common/*.glsl` includes resolve). Validate each binary with `spvValidateBinary` from
`SPIRV-Tools-shared.dll` (`spvContextCreate(25)` = SPV_ENV_VULKAN_1_3, SPIR-V 1.6). This does not run the
four-stage interface link that glslangValidator does; check locations by hand (`rg "location = 7"` in the
four stock stages must be empty).

**Offline patch-apply harness (not built yet, optional):** a scratch console app with the same Lib.Harmony as
`Directory.Packages.props` that loads `Blasto.dll` and `current/dll`, creates `Blasto.Mod`, invokes
`BeforeMain`, reads the private `_message` (expect `Ready...`) and lists `Harmony.GetAllPatchedMethods()` with
`GetPatchInfo` (14 targets; `Render` has prefix + transpiler + finalizer). This exercises `TerrainAccess`
static field resolution, argument binding and the transpiler, which `inspect_host.cs` only approximates.
Gotchas from the standalone repo: add `Microsoft.Extensions.Logging.Abstractions` 10.x (the snapshot lacks it
and the persistence patches fail to generate without it); register `AssemblyLoadContext.Default.Resolving`
(Blasto bin + KSA dll dir) before any method mentioning KSA types is JIT-compiled, in a separate
`[MethodImpl(NoInlining)]` method; `Patch()` returns generated replacements (`DeclaringType == null`), so
report through `GetPatchInfo`; `Unload`'s `JobSystems.WaitAll` throws an NRE offline (harmless); on an arm64
host copy the dll folder and set each CLR image's COFF `Machine` to `0xAA64` (only files with a CLR header,
never native DLLs, never the snapshot itself).

# Touchpoints

## Renderer (planet terrain pipelines)

Contract: `BuildRenderPipeline` postfix -> `TerrainBlastRenderer.BuildPrivate` snapshots the ten pipeline
fields, the layout and the forward / tessellated stage arrays; substitutes Blasto's vertex + fragment modules
in `_renderShaderStages` (exactly 2 replaced) and vertex + tess-eval + fragment in
`_tessellationRenderShaderStages` (exactly 3 replaced; tess-control stays stock); sets `_renderPipelineLayout`
to the private layout; calls `CreateRenderPipelines(forward, prePass, shadowPrePass, tess)` once or twice
(tessellated only when all three tessellated stage sets exist, mirroring the native condition); adopts every
handle that differs from the native snapshot (including the unused private depth and shadow pre-pass
pipelines, destroyed with the resources); restores all fields, stage arrays and the layout in `finally`.
`Render` prefix swaps the six forward pipelines and the layout, the transpiler replaces the single
`BindDescriptorSets` with `BindForward` (substitutes span index 2), the finalizer restores. Pre-pass and
shadow pre-pass draws keep native pipelines, layout and set 2.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/TerrainAccess.cs:Build`, `TerrainBlastRenderer.AfterBuild` | private `PlanetRenderer.BuildRenderPipeline()` postfix (`AccessTools.DeclaredMethod` by string); must build only from the stage fields and `_renderPipelineLayout`, call `CreateRenderPipelines` twice, and not destroy the handles it overwrites | reflection-string | `KSA/PlanetRenderer.cs` (`BuildRenderPipeline`, `DestroyRenderPipelines`, `RebuildRenderPipelines` / graphics-settings rebuild) | patch-install | high |
| `src/Rendering/TerrainAccess.cs:CreatePipelines`, `TerrainBlastRenderer.BuildPrivate` | private `PlanetRenderer.CreateRenderPipelines(ShaderStages, ShaderStages, ShaderStages, bool)` invoked by reflection with an exact overload array (4 params since 5967; was 3) | reflection-string | `KSA/PlanetRenderer.cs` (`CreateRenderPipelines`) | patch-install | high |
| `src/Rendering/TerrainAccess.cs:TerrainPipelines.FieldNames` | the pipeline fields `CreateRenderPipelines` stores: `_solid`, `_wire`, `_solidEqual`, `_prePass`, `_solidTess`, `_wireTess`, `_solidTessEqual`, `_prePassTess`, `_shadowPrePass`, `_shadowPrePassTess` (`VkPipeline`). A new stored field not in the list is overwritten by a private handle and never restored: native handle leaked, the game then draws that pass with Blasto's layout and destroys Blasto's handle at its next rebuild | field-injector | `KSA/PlanetRenderer.cs` (`CreateRenderPipelines` `stfld`s, `DestroyRenderPipelines`) | crash | high |
| `src/Rendering/TerrainAccess.cs` | private fields `_renderer` (`Core.Renderer`), `_renderPipelineLayout`, `_renderShaderStages`, `_tessellationRenderShaderStages`, `_prePassShaderStages`, `_tessellationPrePassShaderStages`, `_shadowPrePassShaderStages`, `_tessellationShadowPrePassShaderStages` (`ShaderStages`, tessellated ones null without tessellation support), `_renderDescriptorSetLayout` (`DescriptorSetLayoutEx`), `_planetViewportData` (`PlanetViewportData[]`, indexed by `IViewport.ShaderSlot`) via `AccessTools.FieldRefAccess` (static init throws on rename/type change) | field-injector | `KSA/PlanetRenderer.cs` (field list, constructor `Build*ShaderStages`) | patch-install | high |
| `src/Rendering/TerrainBlastRenderer.cs:BuildPrivate`, `Substitute` | stage counts: forward set 2 stages (vertex, fragment), tessellated set 4 (vertex, tess-control, tess-eval, fragment); stage `Module` replaced by `VkShaderStageFlags`; `CreateRenderPipelines` writes `SpecializationInfo` (cascaded-shadow filter constant 10) only into the shadow pre-pass fragment stage since 5967 (was the forward fragment) | typed-call | `KSA/PlanetRenderer.cs` (`BuildShaderStages`, `BuildTessellationShaderStages`, `CreateRenderPipelines` specialization loop) | silent-inert | high |
| `src/Rendering/TerrainBlastRenderer.cs:BeforeRender`, `AfterRender` | `PlanetRenderer.Render(CommandBuffer commandBuffer, IViewport inViewport, int frameIndex)` prefix/finalizer; arguments bound by name (`inViewport`, `frameIndex`, `__instance`, `__state`, `__exception`); `Render` must select its pipeline from `_solid`/`_wire`/`_solidEqual` (+Tess, `RenderedInPrePass` chooses depth-equal) read **during** the call and never draw with a pre-pass pipeline; no nested forward render on one thread | harmony-prefix | `KSA/PlanetRenderer.cs` (`Render`), `KSA/Program.cs` (two `_planetRenderer.Render` call sites) | wrong-draw | high |
| `src/Rendering/TerrainBlastRenderer.cs:ReplaceForwardBinding`, `BindForward` | exactly one generic `VkDeviceExtensions.BindDescriptorSets<CommandBuffer>(cmd, bindPoint, layout, firstSet, ReadOnlySpan<VkDescriptorSet>, Span<ByteSize32>)` in `Render`, binding six sets from set 0 with four dynamic offsets; span index 2 is set 2. Silent: bind no longer from set 0, a different set count, per-chunk binds that bypass the one call | transpiler | `KSA/PlanetRenderer.cs` (`Render`), `Brutal.VulkanApi/VkDeviceExtensions.cs` | patch-install | high |
| `src/Rendering/TerrainBlastRenderer.cs:BeforeNativeDispose` | `PlanetRenderer.Dispose()` prefix: frees owned pipelines/layout/sets before the native device or renderer goes; system swap disposes and rebuilds the renderer through it | harmony-prefix | `KSA/PlanetRenderer.cs` (`Dispose`), `KSA/Program.cs` (`SwapSystem`, dispose order) | crash | medium |
| `src/Rendering/TerrainBlastRenderer.cs:_views`, `BlastRenderResources:_sets`, `Prepare` | `ViewportRegistry.MAX_VIEWPORTS` (const, compiled in; 8 -> 14 in 6016 for six vessel reflection-probe faces); per-slot descriptor sets `ShaderSlot * MaxFramesInFlight + frameIndex`, written once the native frame fence retired the slot; `frameIndex < MaxFramesInFlight` | typed-call | `KSA/ViewportRegistry.cs`, `KSA/Program.cs` (`ReflectionProbeViewports`, `AddViewport`), `KSA/PlanetRenderer.cs` (`OnPreRender` viewport filter, `UvOffsetsDynamicOffset`) | silent-inert | medium |
| `src/Rendering/TerrainBlastRenderer.cs:BeforeRender` | `PlanetViewportData.NearbyCelestial`, `Celestial.IsBillboarded()` (marks only on near terrain; `DistantSphereRenderer` untouched), `IViewport.ShaderSlot`, `IViewport.IsMain()` | typed-call | `KSA.Rendering.Planet/PlanetViewportData.cs`, `KSA/Celestial.cs` | silent-inert | medium |
| `src/Mod.cs:BeforeMain` -> `TerrainBlastRenderer.Install` | ordering: StarMap `BeforeMain` runs before the first `PlanetRenderer` build, so the postfix sees it; otherwise no private pipeline until a graphics rebuild ("Private terrain pipeline unavailable") | lifecycle | `KSA/Program.cs` (renderer construction order), StarMap loader | silent-inert | medium |

## Renderer (descriptor sets, layout and GPU resources)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/BlastDescriptorLayout.cs:CreateBindings` | native set 2 (`_renderDescriptorSetLayout`, `InlineArray13` in the `PlanetRenderer` constructor): runtime check of type counts only (`UniformBufferDynamic`x2, `StorageBuffer`x2, `CombinedImageSampler`x2, `SampledImage`x5, `Sampler`x2); binding numbers 0-12 and stage masks are hard-coded (0 UBO-dyn V/TC/TE/F/C, 1 UBO-dyn TE/F/C, 2-3 SSBO V/TE/F/C, 4 CIS V, 5 CIS F/C, 6 SI V/TE/F, 7-8 SI F, 9-10 SI V/TE/F, 11-12 sampler V/TE/F) plus 13 SSBO F. A swap that keeps counts passes and is incompatible | descriptor-layout | `KSA/PlanetRenderer.cs` (constructor, the 111-line block from `InlineArray13<VkDescriptorSetLayoutBinding>` to `_renderPipelineLayout =`) | validation-error | high |
| `src/Rendering/BlastRenderResources.cs:Prepare` | `Celestial.TextureSet` is the native set 2 instance; Blasto `VkCopyDescriptorSet`s bindings 0-12 from it per frame and view; native dynamic offsets (planet UBO, `UvOffsetsDynamicOffset`) forwarded unchanged | descriptor-layout | `KSA/Celestial.cs` (`TextureSet`), `KSA/PlanetRenderer.cs` (`TextureSet` creation and writes) | validation-error | high |
| `src/Rendering/BlastRenderResources.cs` ctor | private forward pipeline layout, six sets in order: `GlobalShaderBindings.DescriptorSetLayout`, `Program.Instance.TextureSystem.Layout`, private set 2, `planet.GetSunShadowRenderer().TerrainShadowMap.MainSetLayout`, `Program.GetCSMSystem().DescriptorSetLayout`, `AmbientOcclusionRenderer.DescriptorSetLayout`; one push-constant range `ByteSize.Of<PlanetViewportData.PushConstData>()` (128 bytes, V/TE/F). A new set, reorder, push size or stage change makes the layout incompatible at bind | descriptor-layout | `KSA/PlanetRenderer.cs` (`_renderPipelineLayout = device.CreatePipelineLayout`), `KSA.Rendering.Planet/PlanetViewportData.cs` (`PushConstData`, `Size = 128`) | validation-error | high |
| `src/Rendering/BlastRenderResources.cs`, `BlastDescriptorLayout.PoolSizes`, `BlastGpuMark` | own pool, set layout, host-visible coherent storage buffer (48-byte header + 64 x 80-byte records = 5,168-byte range, stride aligned to `KSA.Rendering.Utils.MinStorageBufferOffsetAlignment`); `Renderer.Device/Allocator/MaxFramesInFlight/GetLimits()`; `DescriptorSetLayoutEx.Descriptors/CreateInfo`, `DescriptorPoolEx`, `BufferEx.Map/VkBuffer/BindOffset`, `MappedMemory`; `Device.WaitIdle` on dispose | typed-call | `Core/Renderer` (in `Planet.Render.Core`), `KSA.Rendering/Utils.cs`, `Brutal.VulkanApi.Abstractions/*` | compile | low |
| `src/Rendering/TerrainGpuCapabilities.cs` | `VkPhysicalDeviceLimits` fields Brutal exposes as signed `int` (`MaxBoundDescriptorSets`, `MaxPushConstantsSize`, `MaxDescriptorSetStorageBuffers`, `MaxPerStageDescriptorStorageBuffers`, `MaxStorageBufferRange`) reinterpreted as `uint`; if Brutal changes them to `uint` the constructor stops compiling and the shim can go | struct-layout | `Brutal.VulkanApi/VkPhysicalDeviceLimits.cs` | compile | low |
| (no Blasto code) pass formats | Blasto never chooses attachment formats or sample counts: `CreateRenderPipelines` applies `_renderPassInfo`, `OpaquePrePassData` and `ShadowPrePass.ShadowPrePassInfo` itself, so the 6035 D32 -> D32S8 main depth and the 4-target g-buffer pre-pass needed no change. If Blasto ever builds its own pipeline outside `CreateRenderPipelines`, this becomes a `pipeline-format` row | pipeline-format | `KSA/PlanetRenderer.cs` (`CreateRenderPipelines` `SetupGraphicsPipeline` calls), `KSA/PrePassRenderer.cs`, `KSA.Rendering/ShadowPrePass.cs` | validation-error | medium |

## Shaders (terrain stage transforms)

Exact-text anchors in `src/Rendering/TerrainShaderSource.cs`; each must occur exactly once or the transform
throws (private build refused, stock terrain kept). Sources are read from `ShaderReference.ModPath` at
runtime and compiled with `ShaderCompilerResolve.GetCompileOptionsWithIncludeCallback()` and
`ShaderModuleUtils.FromString(device, src, stage, options, stockPathBytes)`, so includes resolve from the
stock file's folder.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Rendering/TerrainBlastShaders.cs:Compile` | `ModLibrary.Get<ShaderReference>("PlanetVert" / "PlanetFrag" / "PlanetTessEvaluation")`, `.ModPath`, `.Stage`; `ShaderCompilerResolve.GetCompileOptionsWithIncludeCallback`, `ShaderModuleUtils.FromString` | content-id | `Content/Core/DefaultAssets.xml` (`<Shader Id=...>`), `RenderCore/ShaderModuleUtils.cs`, `RenderCore.Shaders/ShaderCompilerResolve.cs`, `KSA/ShaderReference.cs` | silent-inert | medium |
| `src/Rendering/TerrainBlastRenderer.cs:AfterCompileFromText`, `TerrainShaderSources.cs` | `ShaderModuleUtils.FromString(Device, ReadOnlySpan<byte> shaderCode, VkShaderStageFlags, CompileOptions?, ReadOnlySpan<byte> debugName)` postfix, arguments by position (`__1` source, `__4` name); remembers modules mods compile from text so the private stages build on another mod's terrain shader. Silent if reordered or bypassed: that mod's terrain work vanishes while Blasto draws | harmony-postfix | `RenderCore/ShaderModuleUtils.cs` | wrong-draw | medium |
| `src/Rendering/TerrainShaderSource.cs` (`PlanetFrag`) | `Planet.frag` anchors `void main()`, `    // Lighting calculations`, `    outColor = finalColor;`; injected `BlastoMaterial(blendedDiffuse, roughness, worldNormal)` needs those locals to mean albedo / final roughness / final normal **before** lighting, and lighting to follow the anchor. The procedural slopes use the displaced position in camera-relative world metres and `global.lighting.sunPosition.xyz` in that frame. The exact line `lightColor *= global.camera.pbrExposure;` must still scale only direct sunlight after both lighting branches. Blasto applies its ridge factor immediately before that line; `outColor` location 0 forward output. Since 6121 the stock text also pulls `Lighting/SunShadows.glsl` (`TerrainShadowWarp.glsl`) and declares set 3 binding 0 `SunShadowTerrain`, which the private layout already carries | shader-anchor | `Content/Core/Shaders/Planet/Planet.frag` | wrong-draw | high |
| `src/Rendering/TerrainShaderSource.cs` (`PlanetVert`) | `Planet.vert` anchors `void main()`, `    outWorldPosition = worldPos;` | shader-anchor | `Content/Core/Shaders/Planet/Planet.vert` | wrong-draw | high |
| `src/Rendering/TerrainShaderSource.cs` (`PlanetTessEvaluation`) | `PlanetTessEvaluation.tese` anchors `void main(void)`, 8-space `\n        outWorldPosition = vec4(worldPos.xyz, 1.0f);`, 4-space `\n    outWorldPosition = vec4(worldPos.xyz, 1.0f);`; local `displacedPosition` = displaced surface point | shader-anchor | `Content/Core/Shaders/Planet/PlanetTessEvaluation.tese` | wrong-draw | high |
| `src/Rendering/TerrainShaderSource.cs:FragmentDeclarations` | varying `layout(location = 7)` (V/TE out, F in) and `layout(std430, set = 2, binding = 13)` must stay unused by the four stock stages and `Common/Planet.glsl`; tess-control must not start forwarding outputs that collide | shader-include | `Content/Core/Shaders/Planet/*.{vert,tesc,tese,frag}`, `Content/Core/Shaders/Common/Planet.glsl` (`BINDING_PLANET_*`) | validation-error | high |
| `src/Rendering/BlastRenderResources.cs:Prepare` (camera-relative CCE) | `worldPos` is a camera-relative position in CCE orientation: Blasto packs `(markCcf - (-camera.GetPositionEgo(body)).Transform(body.GetCce2Ccf())).Transform(inverse)`. A change of terrain position space or relative origin makes marks slide, swim or vanish | shader-anchor | `Content/Core/Shaders/Planet/Planet.vert`, `PlanetTessEvaluation.tese`, `KSA/Camera.cs` (`GetPositionEgo`), `KSA/Celestial.cs` (`GetCce2Ccf`) | wrong-draw | high |
| depth-equal invariance | Render uses `_solidEqual`/`_solidTessEqual` when the depth pre-pass ran (always since 5967 removed the toggle, except wireframe); Blasto's recompiled vertex/tess-eval must produce the same depth as stock `PlanetDepth*` pre-pass shaders (holes or flicker otherwise). The 6067 shadow pre-pass also depth-equals with stock `PlanetVert` | shader-anchor | `Content/Core/Shaders/Planet/PlanetDepth*.{vert,tese,frag}`, `PlanetShadowPrePass.frag` | wrong-draw | medium |
| shadows and screen-space targets | Since 5967 `Planet.frag` takes its shadow factor from the shadow pre-pass texture (`global.lighting.shadowPrePassHandle`), computed with the stock normal map, not Blasto's perturbed normal (since 6121 also with screen space shadows, which Blasto leaves native); `Planet.frag` itself then fades the sun at the terrain's rim, after the material splice, so marks fade with the ground; the opaque pre-pass writes g-buffer normal/PBR from stock `PlanetDepth.frag`. Blasto's albedo/roughness/normal changes reach only forward lighting (expected; check for seams in SSR/AO around marks) | shader-include | `Content/Core/Shaders/Planet/Planet.frag`, `PlanetShadowPrePass.frag`, `PlanetDepth.frag`, `Common/GBuffer.glsl` | wrong-draw | low |
| `tools/validate-shaders.sh` | expects one known stock baseline link failure (`planetNormalTexture` declared as different sampler types in vertex vs tess stages) and normalizes it in temporary copies only; if stock fixes or changes that, update the script, not the shaders | shader-include | `Content/Core/Shaders/Planet/Planet.vert`, `PlanetTessEvaluation.tese` | validation-error | low |

## Celestials and terrain sampling

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Simulation/SurfaceProbe.cs:TryProbe` | `Celestial.GetTerrainHeightFromDirCcf(double3 dir, accurate: true)` (radial metres incl. procedural modifiers; since 5999 forwards to `Celestial.Terrain.GetTerrainHeight`), `Celestial.MeanRadius`, `Celestial.Id` | typed-call | `KSA/Celestial.cs`, `KSA/CelestialTerrain.cs` (`GetTerrainHeight`, modifiers such as the 5960 beach profile) | wrong-draw | medium |
| `src/Simulation/SurfaceProbe.cs:TryProbe` | `body.BodyTemplate.OceanReference?.Level` (water exclusion; `CelestialTemplate` since 5999/6000) | typed-call | `KSA/CelestialTemplate.cs`, `KSA.Rendering.Water.Data/OceanReference.cs` | silent-inert | low |
| `src/Simulation/SurfaceProfiles.cs:Classify` | `body.Terrain.SampleBiomeIdMap(dir)` (`int4`) and `.SampleBiomeControlMap(dir)` (`float4`, X..W weights) on `CelestialTerrain` (moved from `Celestial` in 5999; bodies identical); `BodyTemplate.TerrainReference?.BiomeMaterials?.Materials[]` `.BiomeId` and `.Biome?.ResolvedKey()` (keyword match rock/concrete/ice/snow -> Rock, sand/soil/desert/dust -> Soil); `GetAtmosphereReference()` fallback. `CelestialTerrain.FindDominantBiome` is the game's equivalent | typed-call | `KSA/CelestialTerrain.cs`, `KSA/BiomeMaterialReference.cs`, `KSA/BiomeMaterialsReference.cs`, `KSA/TerrainReference.cs` | compile | medium |
| `src/Simulation/SurfaceProfiles.cs:Classify` | hard-coded body ids `Luna`, `Mars`; biome keys (`Desert`, `SandOnly`, `Snow`, `AlpineMountains`, ...) | content-id | `Content/Core/Astronomicals.xml`, biome/terrain XML under `Content/Core/` | silent-inert | low |
| `src/Simulation/BlastSimulation.cs:PlaceDebugMark`, `Tick` | `Program.ControlledVehicle`, `Vehicle.Parent`, `Vehicle.GetPositionCce()`, `Celestial.GetCce2Ccf()`; `Universe.CurrentSystem.All.TryGet(id, out Astronomical)`. Everything is CCF doubles; a handedness or rotation-direction change misplaces every mark | typed-call | `KSA/Vehicle.cs`, `KSA/Celestial.cs`, `KSA/Universe.cs` | wrong-draw | medium |

## Vehicles (nozzle capture on physics workers)

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Simulation/BlastSimulation.cs:Install`, `CapturePostfix` | `VehicleUpdateState.UpdateModules(SimStep step)` postfix (`__instance`, `step` by name), runs on physics workers after this step's nozzle states are final; copy immutable data only | harmony-postfix | `KSA/VehicleUpdateState.cs` (`UpdateModules` order; 6067 added battery/tank transfers, unrelated) | silent-inert | high |
| `src/Simulation/BlastSimulation.cs:Capture` | `GetReadOnlyStates()` -> `.Origin.Parent` (`Celestial`), `.GetStatesCcf(out pos, out _, out body2Ccf)` (out order matters, same types), `.Props.CenterOfMassAsmb`; `UpdateData.RocketNozzles.GetReadOnlyStates()`; `ReadOnlyVehicle.Id`; `SimStep.DeltaTime` (>1 s skipped as warp), `SimStep.NextTime.Seconds()` | typed-call | `KSA/VehicleUpdateState.cs`, `KSA/ReadOnlyPhysicsStates.cs`, `KSA/SimStep.cs` | wrong-draw | medium |
| `src/Simulation/BlastSimulation.cs:Capture` | `RocketNozzleState.Performance.TotalThrust` (actual thrust incl. throttle and ambient; not re-multiplied), `ThrustTime` (burn seconds within this step, clamped to `[0, DeltaTime]`), `ThrustLocationVehicleAsmb`, `ThrustDirectionVehicleAsmb` (exhaust = negative; gimbal applied); position = `pos + (location - CoM).Transform(body2Ccf)` | typed-call | `KSA/RocketNozzleState.cs`, `KSA/RocketNozzle.cs`, `KSA/ActiveNozzle.cs` (burn-time clipping) | wrong-draw | high |
| `src/Simulation/BlastSimulation.cs:ApplyPostfix`, `src/Mod.cs:DrainCommands` | `Universe.ApplyVehicleSolvers()` postfix and `Priority.First` prefix: main thread, after workers joined and results applied, before next dispatch; `JobSystems.WaitAll()` safe in the prefix; `Universe.GetLastSimStep().NextTime` gates applied samples; `Universe.GetElapsedTime/GetElapsedSeconds` | lifecycle | `KSA/Universe.cs` (`ApplyVehicleSolvers` and its caller), `KSA/JobSystems.cs` | silent-inert | high |

## Particles (landing dust)

An exception while emitting sets `_failed`: dust stays off for the session, marks continue.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Effects/LandingDust.cs:Emit`, `Tick`, `Clear` | `Program.Instance.ParticleSystem.EmitterPool.Get(1, out acquired)`, `.InitializeEmitter(emitter, reference)`; `ParticleEmitter<ParticleUpdateData, ParticleRenderData>`: `.Context.{Astronomical,Vehicle,Part}`, `.Origin = new BubbleOrigin { Parent, Time, BubFrame = BubbleFrame.Ccf, PositionBub, VelocityBub }`, `.LocalOffset = Identity` (CCF spawning rotates spawn positions by `LocalOffset`), `.SpawnRate`, `.Drag`, `.Opacity` (the channel the volumetric renderer multiplies; `Extra.z` is not opacity), `.ParticleInfo.ParticleSpawnLogic` (runs on the native particle worker), `.CreateHandle()`, `.Kill()`, `Handle.TryGet()`; `Celestial.AddEmitter/RemoveEmitter`; `GameSettings.Current.Graphics.Particles` | typed-call | `KSA.Rendering.Particles/ParticleSystem.cs`, `ParticleEmitter.cs`, `KSA/BubbleOrigin.cs`, `Content/Core/Shaders/Particles/` | wrong-draw | medium |
| `src/Effects/LandingDust.cs:CreateReference` | `ModLibrary.Get<ParticleEmitterReference>("PlanetImpact").ParticleEmitters[0]?.Value?.Mesh` (only the `ParticleSphere` mesh is borrowed); `ParticleEmitterReference` initializer fields (`Mesh`, `MaxParticles`, `SpawnMode`, `Renderer = Volumetric`, `Updaters` SimpleMovement/GrowOverLifetime/ModelMatrix/Age, `Density` = buoyancy, `Drag`, `InheritVelocity`, `VehicleIsParent`, `EmitterRelative`, `ParticleLifespan/Size/Color`, `EmitterExtra`) and `*Reference` wrappers | content-id | `Content/Core/ParticleEmitterAssets.xml`, `KSA.Rendering.Particles/ParticleEmitterReference.cs`, `KSA/DataReference.cs` | silent-inert | medium |
| `src/Simulation/SurfaceProbe.cs` / `LandingDust` | `ParticleUpdateData.Create(pos, lifetime, size)`, `.Velocity/.Color/.Extra` | typed-call | `KSA.Rendering.Particles/ParticleUpdateData.cs` | compile | low |

## Saves and system swaps

Persistence patches use `Priority.Last` and only observe; they must coexist with other mods' save hooks.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Persistence/BlastPersistence.cs:Capture` | `GameSave.Populate()` postfix (`__instance`, `__runOriginal`); captured per instance in a `ConditionalWeakTable` and matched to the same object's `Write` | harmony-postfix | `KSA/GameSave.cs`, `KSA/UncompressedSave.cs` (inheritance) | save-format | high |
| `src/Persistence/BlastPersistence.cs:Written` | `UncompressedSave.Write()` postfix (`bool __result`); `Directory` (`DirectoryInfo`) is the save folder; `universe.xml` in it is hashed by `BlastSaveCodec`. A compressed default save format or a moved/renamed `universe.xml` means sidecars never write or never validate | harmony-postfix | `KSA/UncompressedSave.cs`, `KSA/GameSave.cs`, save-type selection in `KSA/Program.cs` | save-format | high |
| `src/Persistence/BlastPersistence.cs:Loading`, `LoadFinished` | private `UncompressedSave.ApplyLoaded()` prefix/finalizer (by string, empty overload array); must run `Universe.DeserializeSave` synchronously on both the direct and the queued cross-system path (`SaveSystemSwap.RequestLoad`/`OnFrame`, 5916); `Program.IsEditorOpen` | reflection-string | `KSA/UncompressedSave.cs` (`Load`, `ApplyLoaded`), `KSA/SaveSystemSwap.cs` | save-format | high |
| `src/Persistence/BlastPersistence.cs:BeforeDeserialize`, `AfterDeserialize` | `Universe.DeserializeSave(UniverseData universeData)` prefix/postfix (`universeData`, `__runOriginal`, `__state`); the game joins workers inside it | harmony-prefix | `KSA/Universe.cs` | patch-install | medium |
| `src/Persistence/BlastPersistence.cs:BeforeSystem` | `Universe.CreateSystem(string id)` prefix (`id`, `__runOriginal`), reached by `Universe.LoadSystem` and `Program.SwapSystem`; `SystemLibrary.Find(id)`. A new scene path skipping both this and `DeserializeSave` leaks old marks into the new scene | lifecycle | `KSA/Universe.cs` (`LoadSystem`, `CreateSystem`), `KSA/Program.cs` (`SwapSystem`) | silent-inert | high |
| `src/Persistence/BlastSaveCodec.cs`, `BlastSaveDocument.cs` | sidecar `blasto.json` / `blasto.recovery.json` in the save folder; `GameBuild` stamped from `typeof(KSA.Program).Assembly` version (informational, not validated; default constant used only outside a capture) | xml-schema | `KSA/UncompressedSave.cs` (folder layout) | save-format | low |

## Lifecycle, UI and input

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | `[StarMapMod]`, `[StarMapBeforeMain]`, `[StarMapAfterGui]` (`AfterGui(double dt)`), `[StarMapUnload]`, `ImmediateUnload => false`; `mod.toml` `[StarMap] EntryAssembly = "Blasto"` | lifecycle | StarMap `StarMap.API/BaseAttributes.cs`, `OnGuiAttributes.cs` | silent-inert | low |
| `src/Mod.cs:BeforeGameDispose` | `Program.Dispose()` prefix: frees GPU resources and kills emitters **before** KSA destroys particles and the Vulkan device; later `Unload` is managed-only and idempotent | harmony-prefix | `KSA/Program.cs` (`Dispose` order) | crash | high |
| `src/Mod.cs` (`Mod(IModMenuService)`, `ToggleWindow`) | StarMap's `IModMenuService.AddModMenuItem("Blasto", ...)`, constructor-injected; the entry is drawn by StarMap in its Mods menu (`StarMap.Core/UI/ModMenu.cs`, a prefix on `Program.DrawProgramMenusHook()`), so Blasto patches no menu hook and draws no menu of its own; the handle is disposed in `Unload` | lifecycle | StarMap `StarMap.API/Services/IModMenuService.cs`, `StarMap.Core/UI/ModMenu.cs`; `KSA/Program.cs` (`DrawProgramMenusHook`) | silent-inert | low |
| `src/Mod.cs:DrawHiddenUi` | `Program.OnDrawUiConsole(double)` prefix, resolved by name only; draws the window when `Program.DrawUI` is false | harmony-prefix | `KSA/Program.cs` (overloads, hidden-UI path) | patch-install | medium |
| `src/Mod.cs:GuardTextInput` | `GameSettings.OnKeyAll(GlfwKeyEvent)` prefix, `ref bool __result` = handled; `Program.ConsoleWindow.IsOpen`, `ImGui.GetIO().WantTextInput` | harmony-prefix | `KSA/GameSettings.cs`, `KSA/Program.cs` (`OnKey` dispatch; 5972 kFS typing gate after `OnKeyAll`) | silent-inert | medium |
| `src/Mod.Ui.cs`, `src/Mod.Tuning.cs` | Window in the game's console style: `ConsoleStyle.BeginWindow` (id `Blasto.Window`, ImGui name `##Blasto.Window`, signature `MSC-BLS`; `NoScrollbar \| NoScrollWithMouse`; height fitted to the open tab by `shared/ConsoleUi` `ConsoleWindowFit`, `ImGuiCond.Always` size for `blasto.window fit`), `BeginBody`/`EndBody`, `PushWidgetStyle`/`PopWidgetStyle`, `BeginFooter`/`FooterStatus`/`FooterWarning`/`EndFooter`, `EndWindow`, `ContentAvailWidth`, `FrameHeightPx`; `ConsoleWidgets.Segmented` (tabs), `ItemTooltip`; rows, drag wells and buttons through `shared/ConsoleUi` (rows in `shared.md`). The tuning drags pass `clamp: false`: they rely on a native `ImGui.DragFloat` without `AlwaysClamp` letting typed values leave the drag range. `ImGui.SetClipboardText` | typed-call | `KSA/ConsoleStyle.cs`, `KSA/ConsoleWidgets.cs`, `shared/ConsoleUi/ConsoleUi.cs`, `Brutal.ImGuiApi/ImGuiSliderFlags.cs` | compile; silent-inert | medium |
| `Blasto.csproj` | `HostAssembly`: `KSA`, `BepuPhysics`, `BepuUtilities`, `Brutal.Core/Logging/Numerics/Strings/Collections/Memory/Interop/Concurrency/Render.Common/ShaderC/Vulkan/Vulkan.Abstractions/Vulkan.Vma/ImGui/ImGui.Abstractions`, `Planet.Core`, `Planet.Render.Core`; `UseStarMapApi`, `UseHarmony` (compile-only, never shipped) | typed-call | `current/dll/` (renamed or split assemblies; 5638 renamed `Brutal.Core.*` -> `Brutal.*`) | compile | low |

## Test harness (bridge commands and scenarios)

The `blasto.*` commands and the scenarios are described in `mods/blasto/docs/game-tests.md`. They ship in
`Blasto.dll` but run only under the harness; a break here fails a scenario, never a player's game.

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Harness/AgentCommands.cs` | `[AgentCommand]` from `harness/sdk/AgentHooks.props` (compiled in, nothing shipped); logic in `src/Mod.Agent.cs` calls the window's own methods | lifecycle | `harness/docs/BRIDGE.md` | compile | low |
| `src/Mod.Agent.cs:AgentInspect` (`blasto.inspect`) | `Program.MainViewport.SetCameraMode(CameraMode.Free)`, `BaseCamera.PositionCce` relative to the controlled vehicle, `Camera.LookAtRotation`, `FlyController.CacheOffset`, `SetFieldOfView`. Uses `Celestial.GetCcf2Cce()` for the site's saved tangent frame. Verify the ground stays framed after moving the Rocket clear in `relief`, including the 500 m and 1.25 km range checks. | typed-call | `KSA/Program.cs`, `KSA/Camera.cs`, `KSA/FlyController.cs` | wrong-draw | low |
| `src/Mod.Agent.cs:AgentRebuild` (`blasto.rebuild`) | `Program.ScheduleRendererRebuild()`: sets `RendererRebuildNeeded`, so the next frame's `RebuildRenderer` calls `PlanetRenderer.RebuildFrameResources` -> `BuildRenderPipeline` (Blasto's postfix builds again). If the rebuild stops reaching the planet pipelines, `rebuild.json` fails on `builds` | typed-call | `KSA/Program.cs` (`ScheduleRendererRebuild`, `PrepareFrame`, `RebuildRenderer`), `KSA/PlanetRenderer.cs` (`RebuildFrameResources`) | silent-inert | medium |
| `src/Rendering/TerrainBlastRenderer.cs:BeforeRender`, `src/Mod.Agent.cs:RendererJson` | `IViewport.Type` (`ViewportType`) stored per view; `"ReflectionProbe"` compared as a string for `probeViews` | typed-call | `KSA/IViewport.cs`, `KSA/ViewportType.cs`, `KSA/Program.cs` (probe viewports created at start when `VesselCubemapReflections`) | silent-inert | medium |
| `src/Mod.Agent.cs:BuildAgentState` | `Program.Instance.IsVesselReflectionProbeActive`, `GameSettings.Current.Graphics.TerrainTessellation` / `.Particles`, `Program.GetPlanetRenderer().Wireframe`, `Program.ControlledVehicle`, `Vehicle.GetPositionCce`, `Celestial.GetCce2Ccf` | typed-call | `KSA/Program.cs`, `KSA/GameSettings.cs`, `KSA/PlanetRenderer.cs` | compile | low |
| `src/Mod.Ui.cs:RecordControl`, `src/Mod.Agent.cs:AgentWindow` | `ConsoleUi.LastControl` (the row's control or button rect), `ImGui.IsRectVisible`, `SetScrollFromPosY` (inside the body child), `GetMainViewport().Pos/WorkPos/WorkSize`, `SetNextWindowPos`; the `Diagnostics` point is the third of three equal `Segmented` segments across `ContentAvailWidth` x `FrameHeightPx` (the game's own split): control points for the harness pointer | imgui | `Brutal.ImGuiApi/ImGui.cs`, `Brutal.ImGuiApi/ImGuiViewportPtr.cs` | compile | low |
| `tests/game/scenarios/rebuild.json` | `reflect.set KSA.GameSettings.Current.Graphics.TerrainTessellation` (read live each frame by `PlanetRenderer`, no rebuild); `reflect.set KSA.Program.GetPlanetRenderer().Wireframe` (selects `_wire` / `_wireTess`) | reflection-string | `KSA/GameSettings.cs` (`ShowTerrainTessellation`), `KSA/PlanetRenderer.cs` (`Wireframe`, `Render` pipeline choice) | silent-inert | high |
| `tests/game/scenarios/window.json` | `reflect.set KSA.GameSettings.Current.Interface.AutoHideMenuBar`; Mods > Blasto clicked at fixed points read from a 1920x1080 picture (`Mods` at 269,12 after File, Universe, View, HUD; `Blasto` its only entry at 277,44): a game menu added before Mods, a font change or another mod's entry moves them | reflection-string | `KSA/GameSettings.cs`; `KSA/Program.cs` (main menu bar); StarMap `StarMap.Core/UI/ModMenu.cs` | silent-inert | high |
| `ksa-agent.json` (profile `blasto-reflections`) | `settings.toml` key `graphics.vesselCubemapReflections`; the game creates the six `ReflectionProbe` viewports only at start | content-id | `KSA/GameSettings.cs` (`VesselCubemapReflections`), `KSA/Program.cs` (viewport creation) | silent-inert | medium |
| `tests/game/scenarios/*.json` | the startup vehicle `Rocket` (stock `defaultvehicles/Rocket`, main engines on `MainEngineStartup`) and body id `Luna`; persistence status texts `Saved N blast marks.` / `Restored N blast marks.` | content-id | `Content/Core/defaultvehicles/Rocket/vehicle.xml`, `Content/Core/*System*.xml` | silent-inert | medium |

# Watch signals

Open this map when the changelog or diff shows any of:

* `KSA/PlanetRenderer.cs` changed at all: read the whole diff, especially fields, `BuildRenderPipeline`,
  `CreateRenderPipelines`, `Render`, `Dispose`, the constructor's set-2 and pipeline-layout block, and any new
  `Render*PrePass` method. This is the single highest-value diff.
* Any file under `Content/Core/Shaders/Planet/` (`Planet.vert/.frag`, `PlanetTess*`, `PlanetDepth*`,
  `PlanetShadowPrePass.frag`) or `Content/Core/Shaders/Common/Planet.glsl` (set-2 bindings `BINDING_PLANET_*`).
* Changelog words: terrain, planet shader, forward planet, tessellation, pre-pass, shadow pre-pass, depth
  format, g-buffer, deferred, descriptor, pipeline, viewport, reflection probe, MAX_VIEWPORTS, celestial
  terrain, biome, heightmap, procedural modifier, particle, emitter, volumetric, nozzle, thrust, engine,
  physics worker, job system, save, load, system swap, shutdown.
* Changed files: `KSA/Celestial.cs`, `KSA/CelestialTerrain.cs`, `KSA/CelestialTemplate.cs`,
  `KSA/ViewportRegistry.cs`, `KSA/GlobalShaderBindings.cs`, `KSA/AmbientOcclusionRenderer.cs`,
  `KSA.Rendering.Lighting/SunShadowTechnique.cs`, `KSA.Rendering.Planet/PlanetViewportData.cs`,
  `KSA/VehicleUpdateState.cs`, `KSA/RocketNozzle*.cs`, `KSA/ActiveNozzle.cs`, `KSA/Universe.cs`,
  `KSA/JobSystems.cs`, `KSA/GameSave.cs`, `KSA/UncompressedSave.cs`, `KSA/SaveSystemSwap.cs`, `KSA/Program.cs`
  (`Dispose`, `SwapSystem`, render order), `KSA.Rendering.Particles/*`, `RenderCore/ShaderModuleUtils.cs`,
  `RenderCore.Shaders/ShaderCompilerResolve.cs`.
* `Brutal.Vulkan*.dll`, `Brutal.ShaderC.dll` or `Brutal.ImGui*.dll` not byte-identical.
* Changes limited to parts, mission planning, comms or UI windows need no deep inspection here.

# In-game acceptance

Scenarios in `mods/blasto/tests/game/scenarios/` (details and the run commands in the mod's `docs/game-tests.md`):
`run smoke`, `test-mark`, `exhaust`, `rebuild`, `tuning`, `saves`, `window` with the default profile, then a launch
with `--profile blasto-reflections` and `run reflections`. Each item below names its scenario. The harness does not
enable Vulkan validation layers, so "no validation errors" only covers what reaches the stdout log
(`harness/ksa-agent logs` after the runs).

* Log: `[Blasto] Terrain hooks installed: private set2 binding13, six sets, 128-byte push constants, six forward
  pipelines.`, `[Blasto] Initialized for KSA 2026.12.16.6121.`, then on the first terrain build `[Blasto] Terrain
  material renderer ready (64 marks per view; tessellated and untessellated pipelines); ...`. No `Initialization
  failed`, `Private terrain build failed`, `Terrain upload failed`, no Vulkan validation errors (layout,
  descriptor, pipeline-handle or destroyed-object messages) and no device loss. (`smoke` checks the state behind
  them; read the log by hand.)
* Diagnostics: one pipeline set, `failures=0`, every swapped render reaching the patched bind
  (`unboundSwaps` 0); main view `Private terrain bound with marks` once marks exist. (`smoke`, and every
  scenario after its actions.)
* "Place test mark below vehicle" over Luna: a magenta projected highlight, then a dark feathered mark that
  sits on terrain without swimming as the camera moves, and keeps its anchor when the vehicle leaves
  (`test-mark`; the look is read from its pictures); the button itself (`window`); tessellation on and off and
  the wireframe view (`rebuild`); live size, visibility and effects switch (`tuning`).
* Terrain is complete (no holes, z-fighting or flicker from the depth-equal pipeline) and native shadows stay
  coherent on and around marks at low sun (6067 shadow pre-pass). By eye from the `test-mark` and `rebuild`
  pictures; low sun is not scripted.
* A renderer rebuild (what a graphics-settings change schedules): pipelines build again, marks return, no
  failures (`rebuild`); quit the game cleanly (`harness/ksa-agent stop`, then the log).
* With vessel cubemap reflections on (6016): all six reflection-probe viewports (shader slots 8-13) bind the
  private terrain with the mark, also after a rebuild (`reflections`, profile `blasto-reflections`).
* A burn over Luna builds marks and dust (`exhaust`). Mars, dry soil and water are not scripted. Save and
  reload restore marks and settings exactly, and a bare save clears them (`saves`). A save from another star
  system (`SwapSystem`) is not scripted.

# Upgrade history

* **2026.12.16.6121** (from 2026.12.7.6067, [build record](../builds/2026.12.16.6121.md)): no break, no code fix; only the
  `GameBuild` written into a save's `blasto.json` moved. `PlanetRenderer`: the sun depth pipeline lost its push constants and
  depth bias and `RebuildShadowResources` is gone (6097); `CreateRenderPipelines` still writes the same ten fields and
  `Render` still has its one six-set bind. `Planet.frag` includes the new `SunShadows.glsl` and reads the terrain shadow
  UBO in set 3 (6097): every anchor still occurs once. Verified on Windows: Release build, `Blasto.Tests`,
  `inspect_host.cs`, stage validation; the three transformed stages compiled with the game's shaderc and validated, standard
  and `RAY_QUERIES_SUPPORTED`; the stage link check needs glslang and runs in CI. In game: every scenario on Windows, 8 of 8: on `low` smoke 27 steps, test-mark 74, exhaust 58, rebuild 86, tuning 70,
  saves 65, window 115; on `blasto-reflections` smoke 27 and reflections 51. The log has no shader, hook or
  renderer error, and the pictures of marks, exhaust, rebuild and reflections were looked at. By hand, marks on
  Luna under a low sun (4 and 12 degrees) darken with the ground and leave no holes.
* **2026.12.7.6067** (from 2026.11.25.5949, [build record](../builds/2026.12.7.6067.md)): compile break:
  `Celestial.SampleBiomeIdMap/SampleBiomeControlMap` moved to `Celestial.Terrain` (5999) -> `SurfaceProfiles`
  calls `body.Terrain.*` (bodies identical). Load break: `CreateRenderPipelines` gained a shadow pre-pass stage
  parameter (5967), so the exact overload lookup would throw and the whole mod would not initialize -> new
  4-parameter lookup passing `_shadowPrePassShaderStages` / `_tessellationShadowPrePassShaderStages`. Silent
  break found by review: `CreateRenderPipelines` now also writes `_shadowPrePass` / `_shadowPrePassTess`; with
  only the signature fixed the private build would have overwritten them with private-layout pipelines, leaked
  the native ones, left the game's shadow pre-pass drawing with Blasto's handles and then destroyed them on the
  next rebuild -> `TerrainPipelines` now owns ten fields. Degraded: `ViewportRegistry.MAX_VIEWPORTS` 8 -> 14
  (6016 reflection probes) while diagnostics were sized 8, so slots 8-13 silently skipped marks -> sized from
  the constant. Unchanged: set-2 bindings and pipeline layout block, `Render` body and its single bind,
  `PushConstData`, every Harmony target, nozzle states, particle system, save path; `Planet.frag` anchors still
  sit before lighting (lighting now reads the shadow pre-pass texture); D32S8 depth and the g-buffer pre-pass
  need no Blasto change (formats come from the game). `inspect_host.cs` gained the shadow fields and a
  `CreateRenderPipelines` stored-field check. Verified: Release build, 33/33 tests, `inspect_host.cs` (fails the
  5949 KSA.dll as expected), shader transforms compiled and SPIR-V-validated with the game's shaderc and
  SPIRV-Tools (both variants; glslc/glslangValidator link step not available), stage and archive validation.
  Harness coverage added the same day: `blasto.*` bridge commands and eight scenarios (smoke, test-mark, exhaust,
  rebuild, tuning, saves, reflections, window) encoding these checks. All eight then ran in game on 6067
  (harness, Windows, 2026-12-11): smoke 27/27, test-mark 74/74, exhaust 58/58, rebuild 86/86, tuning 70 checks
  (plus its deliberately refused call), saves 65/65 and window 108/108 on the `low` profile; reflections 51/51
  and smoke 27/27 on `blasto-reflections`; the `[Blasto]` init lines and no error lines in either log. No
  scenario expectation needed changing; each scenario now first releases the bridge pointer. Same day the
  Blasto menu moved from its own top-level menu (a `DrawProgramMenusHook` postfix) to StarMap's Mods menu
  (`IModMenuService.AddModMenuItem`, Mods > Blasto), checked by `window`.
  In game (harness, Windows, `low` profile, 2026-12-11): all three `[Blasto]` init lines, `run smoke` 12/12, no
  error/exception lines in stdout (validation layers off), clean quit twice; on Luna diagnostics `Pipelines=1;
  failures=0` with render calls = private binds; test mark drew the magenta highlight, then a streaked mark
  that stayed on the ground through camera orbits, a 76 m vehicle move and two renderer rebuilds (`builds=3`);
  identical frames three frames apart, no terrain holes, vessel shadow drawn on terrain through the private
  pipelines (sun 50 degrees); save wrote `blasto.json` (GameBuild 6067), reload restored the mark; with
  `vesselCubemapReflections = true` diagnostics listed views 8-13 (probe faces) each binding private terrain
  with the mark, plus a rebuild and clean quit. Not run: engine exhaust buildup and dust, tessellation/wireframe
  toggles, low-sun shadows, Mars/water, cross-system load. Details: `mods/blasto/docs/ksa-6067-compatibility.md`.
* **2026.11.25.5949** (from 5638, monorepo move): renderer rewritten for eight pipelines and the depth pre-pass
  (`_cloudShadowsRenderer` gone, AO set 5), sidecar load scoped to `UncompressedSave.ApplyLoaded` and scene reset
  to `Universe.CreateSystem` (5916 queued system swap), biome key via `KeyReference<BiomeReference>`, particle
  `DataReference.Value`. `inspect_host.cs` added. Verified build, tests, host checks, shader script on macOS
  ARM64; in game pending. Details: `mods/blasto/docs/ksa-5949-compatibility.md`.
* **2026.10.19.5638** (standalone repo): Brutal assembly renames (`Brutal.Core.Common` -> `Brutal.Core`,
  `Brutal.Core.*` -> `Brutal.*`); game-version guard removed from `TerrainBlastRenderer.Install`.
* **2026.10.10.5554** (standalone repo): last build with in-game evidence: 0.1.2 diagnostics showed one private
  pipeline, zero build failures, matching render/bind counts, 173 Lunar sites; the unsigned GPU-limit fix
  confirmed on device.
