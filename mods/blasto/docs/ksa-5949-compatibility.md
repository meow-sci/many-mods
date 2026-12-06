---
type: Compatibility Review
title: KSA 2026.11.25.5949 compatibility review
description: What changed in KSA since 5638 that affects Blasto, how it was fixed, what was verified and what needs in-game testing.
tags: [blasto, ksa-upgrade, compatibility]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# KSA 2026.11.25.5949 compatibility review

- Last build Blasto shipped for: **KSA 2026.10.19.5638** (standalone repo `meow-sci/blasto`, commit `77ea756`;
  last in-game evidence: 0.1.2 diagnostics on 2026.10.10.5554).
- Target: **KSA 2026.11.25.5949** (`ksa-game-assemblies/current`, game revisions 5902–5949). The 5901 snapshot
  (`ksa-game-assemblies_prev`) was used to tell 5638→5901 changes from 5902→5949 changes. No 5638 decompile was
  available, so "changed since 5638" below means "differs from what the 5638 code assumed".
- Loader API: StarMap.API **0.5.4** (was 0.3.6). `[StarMapMod]`, `[StarMapBeforeMain]`, `[StarMapAfterGui]` and
  `[StarMapUnload]` keep their names and signature rules (`repos/starmap` `StarMap.API/BaseAttributes.cs`,
  `OnGuiAttributes.cs`); no code change was needed.

## Compile breaks (both from the 5801/5901 content-reference rework)

| Blasto code | Change in the game | Fix |
| --- | --- | --- |
| `SurfaceProfiles.Classify` read `BiomeMaterialReference.BiomeName` | The biome is now `KeyReference<BiomeReference> Biome`; `BiomeId` resolves through it (`KSA/BiomeMaterialReference.cs`). | Classify by `material.Biome?.ResolvedKey()`. Biome keys (`Desert`, `SandOnly`, `Snow`, `AlpineMountains`, …) are the names the old field carried, so the rock/soil keyword rules are unchanged. |
| `LandingDust.CreateReference` used `ModLibrary.Get<ParticleEmitterReference>(..).Get()` and `ParticleEmitters[0]?.Get().Mesh` | `ModLibrary.Get<T>` returns the asset itself; child emitters are `DataReference<T>` resolved into `.Value` (`KSA/ModLibrary.cs`, `KSA/DataReference.cs`, `KSA.Rendering.Particles/ParticleEmitterReference.cs`). | `ModLibrary.Get<ParticleEmitterReference>("PlanetImpact").ParticleEmitters[0]?.Value?.Mesh`; the missing-mesh guard now checks `mesh.Value`. `PlanetImpact` still has the `ParticleSphere` child emitter (`Content/Core/ParticleEmitterAssets.xml`). Building a `ParticleEmitterReference` in code is still valid: `ContentResolveScope.Track` is a no-op outside a content load. |

## Silent breaks found by review (compiled, but wrong at run time)

### Terrain renderer (rewritten)

`PlanetRenderer` was restructured after 5638 (all of this is already in 5901):

- `BuildRenderPipeline` now calls `CreateRenderPipelines(ShaderStages, ShaderStages prePass, bool tessellation)`
  twice and writes **eight** pipelines: `_solid`, `_wire`, `_solidEqual`, `_prePass` and their `…Tess` twins.
  Hardware tessellation has its own stage set (`_tessellationRenderShaderStages`, 4 stages) instead of a 4-stage
  `_renderShaderStages`; there is a depth pre-pass (`PlanetDepth*` shaders, `_prePassShaderStages`).
- `Render` binds `_solidEqual`/`_solidTessEqual` (depth-equal) whenever the terrain pre-pass ran, which is the
  default, and `_solidTess`/`_wireTess` with hardware tessellation.
- The forward pipeline layout is now `[global, textures, terrain set 2, terrain sun shadow, CSM, ambient occlusion]`;
  the cloud-shadow set and the `_cloudShadowsRenderer` field are gone.

Effect on the 5638 code: `TerrainAccess` would have thrown on the missing `_cloudShadowsRenderer` field (failing
renderer install); even with that fixed, the old build re-invoked `BuildRenderPipeline` (overwriting and leaking six
native pipelines, then restoring only two), its private layout mismatched native sets 3–5, the 2-or-4 stage check
no longer described the stage sets, and the private `_solid`/`_wire` would almost never be drawn because Render picks
the depth-equal pipeline.

New integration (`Rendering/TerrainAccess.cs`, `TerrainBlastRenderer.BuildPrivate`, `BlastRenderResources`):

- Snapshot all eight pipeline fields and the layout; substitute Blasto's vertex/fragment modules in the 2-stage set
  and vertex/tess-evaluation/fragment in the 4-stage set (exact replacement counts are asserted); call the native
  `CreateRenderPipelines` for each set with the private layout; adopt every handle it wrote (including partial
  creation and the unused private pre-pass pipelines, which are destroyed with the resources); restore all native
  fields, stage modules and the layout in `finally`.
- `Render` prefix swaps the six forward pipelines (solid, wire, solid-equal × plain/tessellated) and the layout;
  the finalizer restores them. The native pre-pass keeps drawing with native pipelines and native set 2.
- The private layout mirrors the native one (set 5 is `AmbientOcclusionRenderer.DescriptorSetLayout`). Set 2's 13
  native bindings are unchanged in 5949 (`InlineArray13` in the PlanetRenderer constructor), so
  `BlastDescriptorLayout`'s schema check and binding 13 still hold.
- 5902 gave each viewport its own UV-offsets slot (`UvOffsetsDynamicOffset`, binding 1 dynamic offset). Blasto
  forwards native dynamic offsets unchanged and copies set-2 descriptors per frame and viewport, so this needs no
  change.
- The transpiler's anchor still holds: `Render` has exactly one six-parameter
  `VkDeviceExtensions.BindDescriptorSets<CommandBuffer>` call binding six sets with four dynamic offsets.

### Saves and system switching (5916, new in 5949)

- `UncompressedSave.Load` now only reads the save and hands `ApplyLoaded` to `SaveSystemSwap.RequestLoad`. When
  the save belongs to another star system the swap is queued and `ApplyLoaded` (→ `Universe.DeserializeSave`) runs
  on a later frame from `SaveSystemSwap.OnFrame`, after `Load` returned. Blasto scoped its sidecar to `Load`, so
  marks would silently not restore for cross-system loads. The load prefix/finalizer now patch the private
  `UncompressedSave.ApplyLoaded()`, which runs `DeserializeSave` synchronously on both paths.
- `Program.SwapSystem` builds the new system with the new `Universe.CreateSystem(string)`, not `LoadSystem`, so the
  old `LoadSystem` prefix missed swaps. The scene-reset prefix now targets `CreateSystem` (`LoadSystem` calls it).
  `SwapSystem` already joins workers and resets the emitter pool before that point; disposing and rebuilding the
  planet renderer goes through the existing `PlanetRenderer.Dispose` prefix and `BuildRenderPipeline` postfix.

## Verified unchanged

- Harmony targets and argument names: `Program.DrawProgramMenusHook()`, `Program.OnDrawUiConsole(double)`,
  `Program.Dispose()`, `GameSettings.OnKeyAll(RenderCore.Input.GlfwKeyEvent)`, `Universe.ApplyVehicleSolvers()`,
  `VehicleUpdateState.UpdateModules(SimStep step)` (still `AggressiveInlining`, as in the build where sampling was
  confirmed), `GameSave.Populate()`, `UncompressedSave.Write()`, `Universe.DeserializeSave(UniverseData universeData)`,
  `PlanetRenderer.Render(commandBuffer, inViewport, frameIndex)`, `PlanetRenderer.Dispose()`. The menu hook and
  `OnKeyAll` timing match the purrTTY and wobbly-windows 5801/5901/5949 reviews.
- Nozzle sampling: `RocketNozzleState.ThrustTime`, `Performance`, `ThrustLocationVehicleAsmb` and
  `ThrustDirectionVehicleAsmb` are unchanged and still written by `RocketNozzle` (line 306–307) despite the 5925/5936
  engine-cycle and rocket refactors.
- Shaders: `Planet.vert`, `Planet.frag` and `PlanetTessEvaluation.tese` are byte-identical between 5901 and 5949;
  every source anchor matches once; location 7 is still free; both compiler variants compile, validate and link
  (`tools/validate-shaders.sh`). The 5923/5937 normal/roughness target split only changes `PlanetDepth.frag` (the
  pre-pass), which Blasto does not modify.

## Automated checks added

`tools/inspect_host.cs` (run in CI) reads KSA.dll metadata and IL and fails if any of the above drifts: every
Harmony target signature, hook argument names, the 16 private `PlanetRenderer` fields, one six-parameter bind in
`Render`, `Render` reading exactly the six forward pipelines (and not the pre-pass ones), `BuildRenderPipeline`
calling `CreateRenderPipelines` twice, `ApplyLoaded` calling `DeserializeSave`, and `LoadSystem`/`SwapSystem` calling
`CreateSystem`. Against the 5901 KSA.dll it fails exactly the four 5949-only seams.

## Needs in-game testing on 5949

1. Terrain appears complete with Blasto loaded, with the pre-pass on (default) and off (Planet debug window): the
   private depth-equal pipeline relies on Blasto's recompiled `Planet.vert`/`PlanetTessEvaluation.tese` producing the
   same depth as the native `PlanetDepth*` pre-pass shaders. Holes or flicker would mean depth-equal mismatch.
2. Marks visible with hardware tessellation on and off, and wireframe toggle; no Vulkan validation errors.
3. Diagnostics window: private pipeline count 1, zero build failures, render calls equal descriptor binds.
4. Graphics settings changes that rebuild frame resources (pipeline rebuild path) and clean exit.
5. Save/load within one system, and loading a save from another system (queued swap): marks and settings restore;
   `Program.SwapSystem` and the `-load <save>` restart path leave no stale marks or dust.
6. Landing dust still emits with the `ParticleSphere` mesh; Earth soil classification by biome key.
7. Normal/roughness changes made by Blasto's fragment stage are not in the pre-pass normal/roughness targets
   (5923/5937); check that screen-space effects using those targets do not show a visible seam around marks.
