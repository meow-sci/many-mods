---
type: Validation Guide
title: Validation
description: Automated results per KSA build and the in-game acceptance checklist.
tags: [blasto, testing]
status: stable
---

# Validation

## Automated results

### KSA 2026.12.16.6121 (monorepo, Windows)

- SurfaceMarks (2026-12-30). Release, 36 portable checks, host, stage, ZIP and both shaderc/SPIR-V variants passed. On low, standalone smoke, saves, exhaust and test-mark passed, including exact seed recovery on reload. Smoke and exhaust also passed with Magic Legs, One Small Step and Rovers Core enabled. All four reported private load contexts with distinct SurfaceMarks paths.
- Release build, `Blasto.Tests`, `tools/inspect_host.cs` against the 6121 `KSA.dll` and stage validation pass.
- The exported shader transforms (every anchor applied to the 6121 sources) compile with the game's shaderc and pass SPIR-V validation, standard and `RAY_QUERIES_SUPPORTED`. `tools/validate-shaders.sh` (with its four-stage link check) needs glslc and glslang and was not run here; CI runs it.
- Overhead visibility (2026-12-30). The Release build, 34 portable checks, host and stage checks, shaderc and SPIR-V validation passed with both shader variants. All nine scenarios passed. On high, the expanded relief comparison passed 114 steps at each pair of locations, and exhaust passed 74 with 14 retained sites. The tuning scenario deliberately rejected the negative size. Reflections and window ran on blasto-reflections. Neither the standalone shader linker nor Vulkan validation layers ran locally.
- For the 500 m comparison, use the 1280×720 high-profile screenshots from `relief` at default settings. Measure mean display luma (0.2126 R + 0.7152 G + 0.0722 B on the encoded pixels) in a ring from 20 to under 41 pixels around (640, 360). Compare each image to its own bare frame. On Luna at 100° E the change went from +0.2% in 0301eb49 to +5.5%. On Mars at 77° E it went from −2.1% to −12.0%. These are screenshot comparisons, not calibrated albedo measurements. At 1.25 km the sunlit patches are still discernible. Shadows and rocky terrain can obscure them.
- Soil relief (2026-12-29). Release built with zero warnings. All 34 portable checks, the host check and both package checks passed. The game's shaderc compiled the exported stages with and without ray queries. SPIR-V validation passed. This run did not use the standalone stage linker or Vulkan validation layers.
- All nine scenarios passed using the local harness with VSync off. On high at 1280×720, smoke 27, test-mark 74, relief 70, exhaust 71, tuning 70 plus the deliberately refused invalid size, rebuild 86 and saves 65. On blasto-reflections, reflections 51 and window 115. The same relief scenario passed at the second pair of longitudes, plus a dry Earth diagnostic at 24 S 69 W (Soil). See [game tests](game-tests.md) for locations.
- Compared the original shader with the new material from matching viewpoints. The lighting-only captures on both bodies show surface detail with Darkness at zero. The final engine close-up combined 14 sites. Low-sun Martian captures showed why the gradient must be analytic and multi-nozzle captures motivated overlap attenuation. Individual rocks remain unchanged. The two light angles on each body used different terrain.
- Frame times on this Windows host, high profile at 1280×720 with VSync off. Pause in each scour view before measuring. Alternate Blasto disabled, enabled, disabled, enabled, disabled. Wait 25 frames after each setting change and sample 350 uncapped frames with `bridge.frameTimes`. The mean across runs for the single Luna mark was 2.346 ms off and 2.431 ms on. The 14-site burn averaged 2.351 ms off and 3.025 ms on. These compare the whole mod against stock in each view. They do not measure a 64-site worst case or isolate the cost relative to the previous shader.
- In game (2026-12-24): every scenario on Windows, 8 of 8: on `low` smoke 27 steps, test-mark 74, exhaust 58, rebuild 86, tuning 70, saves 65, window 115; on `blasto-reflections` smoke 27 and reflections 51. The log has no shader, hook or renderer error, and the pictures of marks, exhaust, rebuild and reflections were looked at. By hand, marks on Luna under a low sun (4 and 12 degrees) darken with the ground and leave no holes.

### KSA 2026.12.7.6067 (monorepo, Windows)

- Release build of `mods/blasto/Blasto.slnx` against the pinned 6067 references: zero warnings, zero errors; `validate-stage.py` (`--mod-id blasto`) and `check-release-archive.py` pass.
- `Blasto.Tests`: 33/33 checks.
- `tools/inspect_host.cs` against the 6067 `KSA.dll`: all host-contract checks pass, including the new shadow pre-pass fields and the `CreateRenderPipelines` stored-field check (against the 5949 `KSA.dll` it fails the 4-parameter signature and the four shadow fields).
- `tools/validate-shaders.sh` was not run: glslc, spirv-val and glslangValidator are not installed on this machine. Instead the exported transforms (`--export-shaders` against the 6067 shaders, every anchor applied) and the stock stages were compiled with the game's own `Brutal.ShaderC`/shaderc at its runtime options (Vulkan 1.4, SPIR-V 1.6), standard and `RAY_QUERIES_SUPPORTED`, and each binary passed SPIR-V validation through the game's `SPIRV-Tools-shared.dll` (recipe in the touchpoint map). The four-stage link check was not run.
- In game through the harness (2026-12-11, Luna): init log lines, `run smoke` 12/12, `Pipelines=1; failures=0` with render calls equal to private binds, the test mark (highlight and mark, stable under camera moves, a vehicle move and two renderer rebuilds), save and reload of the mark, and reflection-probe views 8-13 binding private terrain with `vesselCubemapReflections` on; clean quits, no error lines (Vulkan validation layers were not enabled). Then every harness scenario passed (2026-12-11): smoke 27/27, test-mark 74/74, exhaust 58/58 (Luna burn: marks and dust), rebuild 86/86 (two rebuilds, tessellation and wireframe), tuning 70 checks plus its deliberately refused call, saves 65/65, window 108/108 (opened through Mods > Blasto) on the `low` profile; reflections 51/51 and smoke 27/27 on `blasto-reflections`. Mars and water exhaust, low sun, cross-system loads and Vulkan validation layers were not run; details in [ksa-6067-compatibility.md](ksa-6067-compatibility.md) and [game-tests.md](game-tests.md).

### KSA 2026.11.25.5949 (monorepo)

- Release build of `mods/blasto/Blasto.slnx` against the pinned 5949 references: zero warnings, zero errors; `validate-stage.py` and `check-release-archive.py` pass.
- `Blasto.Tests`: 33/33 checks.
- `tools/inspect_host.cs` against the 5949 `KSA.dll`: all host-contract checks pass (against the 5901 `KSA.dll` it correctly fails the four new 5949 seams).
- `tools/validate-shaders.sh` against the 5949 shaders: six compilations/SPIR-V validations and both four-stage links pass (the known stock `planetNormalTexture` sampler mismatch is unchanged).
- No in-game run on 5949 yet; see [ksa-5949-compatibility.md](ksa-5949-compatibility.md) for what needs testing.

### KSA 2026.10.10.5554 (standalone repository)

Validated locally against the supplied KSA `2026.10.10.5554` references and Linux shader assets:

- Release solution build for 0.1.3: **zero warnings and zero errors**.
- Managed console harness: **33/33 checks**, including legacy settings defaults, beyond-drag-range settings round trips, live visual gain without stored-mark mutation, buildup/threshold behavior, the 48-byte GPU header and unsigned GPU limit decoding (all five high-bit fields and the `0xffffffff` buffer range), supported/insufficient limit boundaries, terrain intersections, long grazing rays, non-finite terrain samples, strong diagnostic placement, stable pole frames, timestep-independent exposure, invalid input, compatible merging, saved-site capacity, body isolation, atomic state replacement, save integrity/version handling and diagnostic shader routing. It runs independently of the game runtime.
- Exact production transforms for vertex, tessellation evaluation and fragment shaders: **six successful compilations and SPIR-V validations**, covering standard and `RAY_QUERIES_SUPPORTED` configurations.
- Four-stage interface linking for both variants: passes after normalizing one unused sampler declaration **only in temporary validation copies**. Stock vertex/tessellation sources declare `planetNormalTexture` as different sampler types. The script first proves that exact stock baseline failure and refuses unrelated failures; shipped shaders are not normalized.
- Actual game DLL metadata audit: `PlanetRenderer.Render` contains the single six-parameter descriptor-bind call required by the transpiler, and the assembly version matches the guard.
- Package inspection: only the mod assembly, dependency manifest and StarMap manifest are shipped; no KSA, Brutal, Planet, Harmony or StarMap assemblies are bundled.

These checks do not execute Harmony in the game or create a live Vulkan pipeline. The ARM macOS host cannot run the supplied x64 Linux KSA distribution. User diagnostics from **0.1.2** confirm one working private pipeline, zero build failures, matching render/bind counts, 173 saved Lunar sites, 64 selected marks and successful engine sampling. The screenshot confirms visible but overly faint marks. The earlier unsigned-limit correction is therefore verified on that device.

Version **0.1.3** changes appearance and tuning. The defaults now use 3× displayed radius, 8× visibility gain, 3× optical darkness and 2× streak strength. Exact production shader transforms pass both compiler variants. In-game appearance, native drag/manual-entry behavior, particle tuning and performance still require visual confirmation; no live 0.1.3 result is claimed.

## In-game acceptance

Scripted first: the harness scenarios in [game-tests.md](game-tests.md) cover the Luna test mark, Luna and Mars relief, exhaust marks and
dust, pipeline rebuilds with tessellation and wireframe, live tuning, save/load, reflection probes and the window;
that page also lists which rows below are still by eye or not scripted. Use the pinned build (`build/ksa-game-assemblies.env`), a known working StarMap installation and a test save. Record screenshots and frame-time comparisons before calling this release visually validated.

| Check | Expected result |
| --- | --- |
| Luna test mark, tessellation on/off | Feathered radial marks sit on terrain without floating, swimming or changing native lighting. |
| Launch, hover, land, depart and return | Every active ground-facing nozzle adds pressure/time exposure regardless of vertical velocity; marks remain after departure. |
| Old save and live appearance controls | Existing sites visibly resize and darken immediately without new burns; stored geometry/exposure stays unchanged. |
| Drag and double-click/Ctrl-click tuning | Drag uses suggested bounds; typed values beyond them apply and survive save/load. Invalid input shows a warning in the window's footer without closing the window. |
| Buildup, threshold and dust controls | Buildup affects future marks independently of dust; zero buildup preserves existing sites. Lower threshold admits weaker burns; particle size/speed affect new dust. |
| Pause, resume, throttle cutoff, multi-engine vehicle | Pause adds no exposure; burns follow actual output; engines contribute independently. |
| Tilted engine and sloping terrain | Footprints follow the surface and extend with oblique incidence; no mark on a vessel or rock mesh. |
| Mars and Earth dry soil, shoreline and water | Mars uses its own tint/dust; atmospheric soil responds conservatively; ocean surfaces receive no mark. |
| Low sun/night and close/far camera | Native shadows remain coherent; dust is not emissive; streaks avoid edge sparkle. |
| Multiple viewports, camera switching and ray queries | No cross-view mark movement, binding validation errors or missing terrain. |
| Save/load, vanilla load, new system and repeated reload | Sites/settings restore exactly; stale scene marks and dust never leak into a new scene. |
| Malformed sidecar and unknown schema | Native load survives, UI reports the issue and bounded source data is retained for recovery. |
| Disable/re-enable, clear while burning, hidden UI | Controls work; disabled history stays saved; clear cannot replay old queued exposure. |
| Graphics/pipeline rebuild and clean game exit | Stock fallback works if private shaders fail; resources are released before device destruction. |
| 1, 16 and 64 nearby sites with dust on/off | Measure CPU/GPU frame time and particle cost; check visible selection changes at the budget boundary. |

Known fidelity limits are documented in README: no terrain excavation, rock sheltering, weathering, water effects or sparse texture-tile accumulation. CPU radial terrain sampling can differ from shader microdisplacement and needs visual checking on steep/detail-heavy surfaces.
