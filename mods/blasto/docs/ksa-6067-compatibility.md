---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What changed in KSA from 5949 to 6067 that affects Blasto (terrain shadow pre-pass pipelines, moved terrain sampling, 14 viewports), how it was fixed, what was verified offline and in game, and what is still untested.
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

## Verified in game (harness, Windows, 2026-12-11)

`harness/ksa-agent --mod blasto launch --build`, `low` profile, 1920x1080; vehicle stood on Luna at 5 N 100 E
with `vehicle.land` (sun 50 degrees up); window driven with `ui.pointer` and checked with screenshots.

- Log: `Terrain hooks installed: private set2 binding13, six sets, 128-byte push constants, six forward
  pipelines.`, `Initialized for KSA 2026.12.7.6067.` and `Terrain material renderer ready (...)`; no error,
  exception, `failed` or validation line in stdout across two sessions, both of which quit cleanly (exit code 0,
  pipeline cache saved). The harness does not enable Vulkan validation layers, so a layer-level message would not
  have been produced.
- `run smoke`: 12/12.
- Diagnostics: `Pipelines=1; builds=1; failures=0`, `render calls` equal to `private binds` and rising; GPU limits
  read correctly (32 sets, 256-byte push constants).
- "Place test mark below vehicle": `radius 20.0 m, exposure 3.00, strength 95; ground 7.80 m below vehicle`; the
  magenta highlight covered the terrain under the vehicle, and with the highlight off a dark streaked mark sat on
  the ground. It held its place through camera orbits, after the vehicle was moved about 76 m away and two
  minutes passed. Two pictures three frames apart were identical (no flicker); no terrain holes; the vessel's
  shadow was drawn on terrain through the private pipelines (the 6067 shadow pre-pass texture is read).
- Renderer rebuild: `reflect.set KSA.Program.RendererRebuildNeeded = true` (the flag
  `Program.ScheduleRendererRebuild` sets when a graphics setting changes) twice: two more `Terrain material
  renderer ready` lines, diagnostics `builds=3; failures=0`, mark unchanged, no errors.
- Save and load: `game.save` wrote `blasto.json` beside `universe.xml` with `GameBuild` 2026.12.7.6067 and the
  mark; `game.load` reported `Restored 1 blast marks` and the mark rendered in the same place.
- `vesselCubemapReflections = true` (relaunch): terrain, mark and vessel shadow render; diagnostics list views 8,
  9, 10, 11, 12 and 13 (the reflection-probe faces), each `Private terrain bound with marks` with renders equal
  to binds. Before the fix these slots were outside the eight-entry array. One more rebuild with the probes on,
  then a clean quit. The setting was set back to false afterwards.

## Harness scenarios (Windows, 2026-12-11)

The eight scenarios of [game-tests.md](game-tests.md) then ran in game, all passing. On the `low` profile: smoke
27/27, test-mark 74/74, exhaust 58/58, rebuild 86/86, tuning 70 checks (plus its deliberately refused call),
saves 65/65 and window 108/108. On `blasto-reflections`: reflections 51/51 and smoke 27/27. Both stdout logs had
the three `[Blasto]` init lines and no error lines; both sessions quit cleanly. This adds to the hand-run above:

- A 5 s burn at 25 % throttle, held 40 m above Luna, captured 2198 nozzle samples, all terrain hits and all
  applied, built 14 persistent sites, and started dust bursts (24 emitted, none failed). The mark kept its id and
  exposure after shutdown and landing.
- Terrain tessellation off and on (`GameSettings.Current.Graphics.TerrainTessellation`) and the wireframe view
  (`PlanetRenderer.Wireframe`) kept every swapped render on the patched bind (`unboundSwaps` 0).
- Live tuning: size 1 and 3, visibility 0, effects off and on, invalid input refused, reset.
- Two saves (`blasto-test-marked`, `blasto-test-bare`) and their reloads: "Saved 1 blast marks.", "Saved 0 blast
  marks.", "Restored 1 blast marks." with the same mark and settings, "Restored 0 blast marks." with defaults.
- The window driven through the pointer, opened and closed with Mods > Blasto.

The menu moved the same day: Blasto no longer patches `Program.DrawProgramMenusHook()` to draw its own top-level
"Blasto" menu. It registers one entry, `Blasto`, in StarMap's Mods menu with `IModMenuService.AddModMenuItem`,
and a click shows or hides the window. The `window` scenario checks it.

## Not yet tested in game on 6067

1. Marks built by engine exhaust on Mars and Earth soil, and none on water (Luna is covered by `exhaust`).
2. A graphics change made through the settings window rather than `Program.ScheduleRendererRebuild` (tessellation
   and wireframe are covered by `rebuild`).
3. Native shadows across marks at low sun.
4. Loading a save from another star system (`SwapSystem`).
5. A run with Vulkan validation layers enabled.
