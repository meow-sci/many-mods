---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What changed in KSA from 5949 to 6067 that affects Blasto (terrain shadow pre-pass pipelines, moved terrain sampling, 14 viewports), how it was fixed, what was verified and what needs in-game testing.
tags: [blasto, ksa-upgrade, compatibility]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T16:00:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review

- Previous validated build: **KSA 2026.11.25.5949** ([5949 review](ksa-5949-compatibility.md)); the OLD tree
  (`ksa-game-assemblies_prev`) is 5949 and `version.json` chains 5949 -> 6067 (revisions 5950-6067), so the
  changelog has no gap.
- Target: **KSA 2026.12.7.6067**. `KSA.dll`, `Planet.Core.dll` and `Planet.Render.Core.dll` changed; every
  `Brutal.*` assembly (Vulkan, ShaderC, ImGui) is byte-identical, so no binding changed.
- The full coupling catalog is the touchpoint map
  [docs/upgrade-ksa/mods/blasto.md](../../../docs/upgrade-ksa/mods/blasto.md).

## Compile break

| Blasto code | Change in the game | Fix |
| --- | --- | --- |
| `SurfaceProfiles.Classify` called `Celestial.SampleBiomeIdMap` / `SampleBiomeControlMap` | 5999 moved terrain sampling into the new `CelestialTerrain` (`Celestial.Terrain`). The two method bodies are identical apart from reading the template through a field. | `body.Terrain.SampleBiomeIdMap(dir)` / `body.Terrain.SampleBiomeControlMap(dir)`. `Celestial.GetTerrainHeightFromDirCcf` still exists and forwards to `CelestialTerrain.GetTerrainHeight` with an identical body, so `SurfaceProbe` is unchanged. |

## Breaks the compiler could not see

### Terrain shadow pre-pass (5967, 5994, 6051) - load failure plus a silent pipeline leak

`PlanetRenderer` gained a screen-space shadow pre-pass: new stage sets `_shadowPrePassShaderStages`
(`PlanetVert` + `PlanetShadowPrePassFrag`) and `_tessellationShadowPrePassShaderStages`, new pipelines
`_shadowPrePass` / `_shadowPrePassTess`, and `CreateRenderPipelines(ShaderStages, ShaderStages, ShaderStages,
bool)` (one more stage-set parameter). `RenderShadowPrePass` draws terrain depth-equal into the shadow texture
with the native layout and native set 2; `Planet.frag` no longer evaluates sun, cascaded, cloud or trail
shadows itself and reads that texture instead.

Effect on the 5949 code:

1. `TerrainAccess.CreatePipelines` looked the method up with the exact 3-parameter array, got null and threw in
   the static initializer: `BeforeMain` would fail and the whole mod would be off (`Initialization failed`).
2. Fixing only the lookup would have been worse. `CreateRenderPipelines` now stores ten pipeline fields;
   `TerrainPipelines` snapshotted and restored eight. The private build would have overwritten
   `_shadowPrePass` / `_shadowPrePassTess` with pipelines built on Blasto's private layout, leaked the native
   handles, left the game's shadow pre-pass drawing with Blasto's pipelines, and destroyed them on the next
   graphics rebuild (`DestroyRenderPipelines`) while Blasto still owned them.

Fix (`Rendering/TerrainAccess.cs`, `TerrainBlastRenderer.BuildPrivate`): read both shadow stage sets, call the
4-parameter `CreateRenderPipelines` (tessellated set only when the tessellated forward, depth and shadow stage
sets all exist, as the native `BuildRenderPipeline` does), and extend `TerrainPipelines` to the ten fields, so
all of them are snapshotted, the private shadow pipelines are adopted (unused, destroyed with the resources)
and the native ones are restored. The `Render` swap is still the six forward pipelines.

### Viewport count 8 -> 14 (6016 vessel reflection probes)

`ViewportRegistry.MAX_VIEWPORTS` became 14 (six reflection-probe cube faces), `_planetViewportData` has 14
entries and `OnPreRender` now prepares terrain for any visible viewport with `RenderTerrain`, not only
secondary ones. `BlastRenderResources` sizes its descriptor sets from the constant (recompiled, 14), but
`TerrainBlastRenderer` kept 8 diagnostic slots and its `BeforeRender` returned early for slots 8-13: those
viewports drew stock terrain without marks. The diagnostics array is now sized from `MAX_VIEWPORTS`.

### Host check gap

`tools/inspect_host.cs` caught the signature change but not the two new pipeline fields. It now also checks the
two shadow stage fields and two shadow pipeline fields, that `Render` reads none of the four pre-pass pipelines,
and that `CreateRenderPipelines` stores exactly the ten fields `TerrainPipelines` owns and builds with
`_renderPipelineLayout`. A future pipeline field fails CI instead of leaking.

## Reviewed, no change needed

- `Render` body is unchanged apart from a clutter gate after the draw: one six-set `BindDescriptorSets` from set
  0 with four dynamic offsets, pipeline chosen from the six forward fields (`RenderedInPrePass` -> depth-equal).
  The 5967 removal of the "Terrain Pre-Pass" debug toggle means the depth-equal pipelines are always used
  except in wireframe.
- Set 2 (`InlineArray13` bindings) and the forward pipeline layout block are textually identical to 5949;
  `PushConstData` is still 128 bytes. `BlastDescriptorLayout` and the private layout still match.
- Render-target formats: Blasto never picks formats; `CreateRenderPipelines` applies `_renderPassInfo`,
  `OpaquePrePassData` (now four g-buffer colour targets) and `ShadowPrePass.ShadowPrePassInfo` itself, so the
  6035 D32 -> D32S8 main depth and the 6006 g-buffer needed no change. Terrain stays forward-shaded (6042 moved
  meshes, not terrain, to deferred).
- Shaders: `Planet.vert` and `PlanetTessControl.tesc` byte-identical; `PlanetTessEvaluation.tese` changed only
  a comment; `Planet.frag` dropped shadow includes, the heatmap table and moved biplanar sampling to
  precomputed coordinates. All anchors match once, `blendedDiffuse`/`roughness`/`worldNormal` are still the
  final material values before `// Lighting calculations`, and location 7 / set 2 binding 13 are unused by the
  stock stages and `Common/Planet.glsl`. Blasto's perturbed normal no longer biases cascaded-shadow lookups
  (shadows come from the stock-normal pre-pass); this is not visible at mark scale.
- Hooks: every Harmony target and named argument verified by `inspect_host.cs`; `UncompressedSave.ApplyLoaded`
  still deserializes, `LoadSystem`/`SwapSystem` still call `CreateSystem`; `GameSave`/`UncompressedSave`
  sources unchanged; `VehicleUpdateState.UpdateModules` only gained battery/tank transfer calls; nozzle states,
  `RocketNozzle`, the particle system and `PlanetImpact` (`ParticleEmitterAssets.xml` identical) unchanged.
- Content ids: `PlanetVert`, `PlanetFrag`, `PlanetTessEvaluation` shader ids in `DefaultAssets.xml`; `Luna` and
  `Mars` in `Astronomicals.xml`.
- No fail-closed version gate exists in Blasto (removed in 5638), so nothing to move. `BlastSaveDocument.GameBuild`
  default (informational) moved to 6067.

## Verified offline (Windows, 2026-12-11)

- `dotnet build mods/blasto/Blasto.slnx -c Release`: 0 warnings, 0 errors.
- `Blasto.Tests`: 33/33.
- `tools/inspect_host.cs` against the 6067 `KSA.dll`: all checks pass; against the 5949 `KSA.dll` it fails the
  new signature and the four shadow fields.
- Shader transforms exported with `--export-shaders` from the 6067 `Content/Core/Shaders`: every anchor applied.
  `tools/validate-shaders.sh` could not run (no glslc/spirv-val/glslangValidator on the machine), so the stock
  and transformed `Planet.vert`, `PlanetTessEvaluation.tese`, `Planet.frag` (and stock `PlanetTessControl.tesc`,
  `PlanetShadowPrePass.frag`, `PlanetDepth.frag`) were compiled with the game's own `Brutal.ShaderC` /
  `shaderc_shared.dll` using the runtime options (Vulkan 1.4, SPIR-V 1.6, stock path for includes), standard and
  `RAY_QUERIES_SUPPORTED`, and each binary passed `spvValidateBinary` from the game's `SPIRV-Tools-shared.dll`.
  The four-stage interface link was not run.
- `validate-stage.py` (`--mod-id Blasto`) and `check-release-archive.py`: pass; the ZIP holds only `Blasto.dll`,
  `Blasto.deps.json`, `mod.toml`, `LICENSE`.

## Needs in-game testing on 6067

1. Log shows `Terrain material renderer ready`; Diagnostics: `Pipelines=1`, `failures=0`, private binds equal to
   main-view render calls; no Vulkan validation errors, especially around the shadow pre-pass pipelines.
2. Graphics rebuild (shadow filter, tessellation, resolution) and clean exit: no destroyed-handle or leak
   validation errors (the shadow-pipeline restore path).
3. Terrain complete with tessellation on and off (depth-equal invariance of Blasto's recompiled stages) and
   native shadows coherent across marks at low sun.
4. Test mark on Luna, burns on Luna and Mars, dust on soil; save, reload and cross-system load restore marks.
5. Vessel cubemap reflections on: probe viewports (slots 8-13) render without errors.
