---
type: Compatibility Review
title: "KSA 6067 upgrade — impact, remediation and acceptance"
description: "Upgraded the suite from 2026.11.25.5949 to 2026.12.7.6067: one compile break and ten silent render, reflection and gameplay breaks fixed (statically verified), live risks listed."
tags: [unscience, ksa-upgrade, ksa, upgrade, compatibility]
---

# KSA 6067 upgrade — impact, remediation and acceptance

## Verdict and inputs

Upgraded the suite to **2026.12.7.6067**. One compile break (Pebbles) and ten silent breaks are fixed.
Most of the silent ones come from three 6067 render changes:
- **Deferred shading (6041/6042).** Main-view part and kitten colour now comes from g-buffer pre-pass shaders, so
  shader edits that target the forward shaders no longer reach the screen.
- **Vessel reflection probes (6016).** These added a parameter to `PartTreeRenderData.Compose*` (the shared
  render filter stopped installing) and took state bit 13 (Vehicle Paint's lowest bit).
- **A GaugeCanvas refactor.** Iron Man's flight-computer transpiler found no anchors.

The remaining fixes follow the clutter shader cache, camera-window clamp, meal packing and comms authority changes.

Verification is **static and managed**. The game was not launched; the in-game plan is at the end.
The game-touchpoint map for this mod is now [`docs/upgrade-ksa/mods/unscience.md`](../../../docs/upgrade-ksa/mods/unscience.md)
(it replaces the old repository's `upgrade-ksa` skill).

| Input | Value |
|---|---|
| CURRENT / NEW | `../ksa-game-assemblies/current`, build **2026.12.7.6067**, `fromRevision=5949`, `toRevision=6067` |
| PREVIOUS / OLD | `../ksa-game-assemblies_prev/current`, build **2026.11.25.5949**, which is the prior recorded scope baseline (a single hop) |
| Changelog | 111 entries, revisions **5950–6060**; **6061–6067 are unlogged** |
| Source delta | 214 decomp files modified (209 under `KSA*`). Changed DLLs: KSA, Planet.Core, Planet.Render.Core. Brutal.ImGui is unchanged |
| Build DLLs | Pinned snapshot `../ksa-game-assemblies/current/dll` (`build/ksa-game-assemblies.env`); no game install |
| Dependencies | StarMap.API, Lib.Harmony and Tomlyn unchanged |

## Changelog priorities

| Revisions | Coupling reviewed |
|---|---|
| 6041, 6042, 6006, 6035 | **Deferred shading.** The main viewport draws parts through `MeshNormalIndirect.frag` (`PrePassIndirectFrag`) and kittens/parachutes through `ModelNormal.frag` into the g-buffer, then lights with `PbrMaterial.frag`. Forward `MeshIndirect.frag` / `ModelPbr.frag` remain for secondary viewports, portraits and probes. Main depth is D32 → **D32S8** (6035) |
| 6016 | **Vessel reflection probes.** `StateBit.RECEIVES_REFLECTION_PROBE = 8192`; `Compose*` gained `bool inReceivesReflectionProbe`; up to six `ViewportType.ReflectionProbe` viewports render from inside the followed vessel and exclude it; `MAX_VIEWPORTS` 14 |
| 5955 | Editor selection outlines: `SelectedInstances` lists on part viewport data, `MeshSelectedMask.frag`; the selection imageStore left `MeshIndirect.frag` |
| GaugeCanvas refactor | `IsContextVisible()` returns static `IsVisibleInAll(VisibleInContext)`, shared with `GaugeComponent` |
| 5973–5977, 6033 | Per-planet `ClutterSparseTextures`; ground-clutter shader module cache keyed by `ShaderKey` |
| 5999, 6000, 6036 | `CelestialTerrain` split, atmosphere on `Celestial`; `CopyOnWriteList` orbiting-children lists |
| 6021 | Camera windows are fitted inside the game window (`ViewportEx.FitWithin`, `GameViewport.FitToMain`) |
| 6022 | Resource groups split at decouplers (`ResourceGroupList`, `RepairCollapsedStages` on load) |
| 6054 | Comms control authority (`ControlAuthority`, `Vehicle.Authority`, `HoldWithoutSignal`, `GameRules.RequireSignal`) |
| 5991 | Meals pack 10x denser; new `HabitatTemplate.MaxMeals` |
| 6037 | `Program.SwapSystem` runs `StreamingUploader.CancelAndDrain` |
| 6005 | Aero voxeliser (reads `PartModelModule.Template.Internal`; shared IvaRendering, debug source only) |

## Confirmed findings and fixes

All findings are **new in NEW**, apart from the Thug Life MSAA guard, which is marked as pre-existing. Paths are relative to `mods/unscience/`.

| ID | Consumer / production code | Class and evidence (OLD → NEW) | Resolution |
|---|---|---|---|
| F1 | Pebbles `pebbles.lib/Runtime/ClutterResources.cs` | **Compile break (5973–5977).** The `ClutterEcotypePhysicalData` ctor gained a trailing `ClutterSparseTextures`. The renderer creates one per planet (`GroundClutterRenderer.PlanetSparseTextures`, filled in `PopulatePlanetData`) and owns its frames and disposal | Borrow `Owner.PlanetSparseTextures[body.Hash]`, the same as stock ecotypes; throw if it is missing. Retirement does not walk it |
| F7 | Pebbles `Runtime/ClutterHooks.cs` | **Render / semantic (6033).** Private `ClutterEcotypeRenderData.SetCachedShader` compiles only on a `ShaderKey` cache miss. Pebbles' `CompileColor` prefix was skipped when stock clutter compiled the same variant first, and its source-colour module could be handed to stock clutter | Transpiler `ShaderKeys` replaces the single `ShaderKey` ctor. Source-colour variants get the key id `Pebbles/SourceColor/ClutterSolidFrag`, compile through `CompileColor` on their own miss, and are freed by stock `ClearShaderCache`. Fails closed unless there is exactly one ctor site |
| F2 | ksa-abstractions `PartRenderFilter.cs` | **Reflection miss (6016).** The exact overload array missed the new `bool inReceivesReflectionProbe`, so the filter threw at install. Blinky, Its So Shiny and Kitchen Sink capsule glass did nothing; the standalone blinky/kitchen-sink hosts also skipped HotkeyGuard, G-load and IVA camera | 5-parameter array; `inViewport` is still bound by name |
| F2b | ksa-abstractions `PartRenderFilter.Batches.cs` | **Semantic (5955).** `SelectedInstances` indexes `InstanceList`, which the filter compacts. It is inert in the main view today (outlines use the pre-pass path), but secondary views desync | `RemapSelected` drops hidden slots and shifts the kept indexes after compaction |
| F3 | Humble Arteest `VehiclePaint.cs` | **Bit collision (6016).** Paint used bits 13..30; bit 13 is now `RECEIVES_REFLECTION_PROBE` (`GetSharedBitFlags`). With cubemap reflections on, unpainted parts decoded as near-black paint | `PaintBitShift = 14`; paint uses bits 14..31 and the game uses 0..13. `Ksa5801Checks` asserts every native bit stays below the shift |
| F4 | Humble Arteest `VehiclePaintShaders.cs` | **Shader (6041/6042).** The paint was injected only into forward `MeshIndirect.frag`, which no longer draws the main view | `MeshNormalIndirect.frag` (`PrePassIndirectFrag`) added as a required target (same `sampledColor` anchor; it writes `GBUFFER_ALBEDO_TARGET`); `MeshIndirect.frag` required, raytraced optional |
| F5 | Iron Man `IronManFlightComputerPatches.cs` | **Transpiler anchors moved.** `GaugeCanvas.IsContextVisible` kept its name, but its two `isinst KittenEva` checks moved into static `IsVisibleInAll`. The transpiler matched 0, and the whole Iron Man submod rolled back | Transpile `IsVisibleInAll` (still exactly two). It also governs `GaugeComponent` visibility, which uses the same per-context rule |
| F6 | Free Fallin `CanopyProjectionShaders.cs`, `CanopyShaderSource.cs` | **Shader (6042).** In the main view, kittens and the parachute draw through `ModelNormal.frag`; `ModelPbr.frag` is secondary-only, so Full Canopy projection was lost in the main view | Fourth required target `ModelNormal.frag` (`ModelNormalFrag`); same anchors; location 3 is free |
| F8 | Thug Life `ThugLifeQuadRenderer.cs` | **Probe (6016).** `RenderMainPass` also runs for the six probe faces of the followed vessel, which put its sunglasses into its own cubemap. **Pre-existing:** the pipeline bakes the sample count and depth format and was never rebuilt after an MSAA change | Skip when `Program.RenderedViewport` is a `ReflectionProbe` whose camera follows the entry's vehicle. Record `OffscreenTarget.Samples` / `DepthFormat` and stop drawing (one log line) on a mismatch. D32S8 itself is compatible through `SetupGraphicsPipeline` |
| F9 | Hot Pursuit `HotPursuitSubmod.cs`, `.Ui.cs` | **Semantic (6021).** Stock windows are now fitted inside the game window; Hot Pursuit's own `RequestResize` bypassed the fit | `FitToGame` = `ViewportEx.FitWithin(feed size, MainViewport.Size)`, which keeps aspect |
| F10 | Iron Man `IronManRenderPatches.cs` | **Probe (6016).** Early equipment submission drew a kitten's equipment into its own probe | Skip probe viewports that follow the kitten; covered by fixture checks |
| F11 | Beverage Cooler `beverage-cooler/BeverageCooler.xml` | **Content semantics (5991).** `Habitat.ComputeFullLoad` packs 10x more meals: 30 L would hold 128 | `MaxMeals="12"` (core pods use 18/9); the native test reads the decoded value |
| B | Blinky `BlinkyGridManager.cs` | **New gating (6054).** Without signal, `HoldWithoutSignal` posts `MainEngineShutdown` every update; Blinky re-ignited every pixel change, which would flicker | Do not re-ignite while `Authority` is `AttitudeOnly` / `UploadedBurnsOnly`; `None` (no control module) is unchanged |

## Live risks (not fixed; in-game check needed)

| ID | Risk | Evidence | Options |
|---|---|---|---|
| RISK-A | Blinky grids behind a decoupler may starve after a reload | 6022 splits resource groups at walled connector boundaries; `RepairCollapsedStages` (`ResourceGroupList.cs`) runs on load; `CalculateStages` is still eager, so `RepairFuelFeeds` should hold | If starved, prefer the anchor's stage for feeds |
| RISK-C | Scene saves on a star-system switch | The `SwapSystem` reset prefix now runs before `StreamingUploader.CancelAndDrain` (6037); review found no conflict | Live system-switch check |
| RISK-D | Old saves gain `GameRules.RequireSignal` (default true) | Uncrewed probes driven by mods (Blinky grids) go dark without signal | Accept (stock rule); mention in the release notes if confirmed |
| — | War Paint partial alpha | Deferred albedo writes alpha 1 | Informational |
| — | You Didn't See Anything | The new Mission Planner, Destinations and Comms windows are not gauges and are not hidden under F2; `ApplyTints` runs after the gate | Cosmetic; follow-up if reported |
| — | Graffiti hook vs shared pass | `GraffitiPatches` records after the final resolve with depth; the shared `DecalPassHook` documents the colour-only resolve | Shared lane to reconcile (see `docs/upgrade-ksa/mods/shared.md`) |

## Surfaces checked without another confirmed code break

- **Reflection and Harmony:** 530 production files and 670 identifier literals, none of them OLD-only. About 190 lookups, 1 miss (F2). About 85 Harmony targets diffed, about 30 changed bodies, all reviewed. 13 transpilers, 1 break (F5). 13 content ids present.
- **Rendering:**
  - `MaterialData` is unchanged (stride 80, albedo at 16).
  - Sphinx inherits the stock four-attachment static pre-pass. Final static colour is still forward `StaticObject.frag` (it runs after `PbrMaterialRenderer.Render`).
  - War Paint's visor transpiler still matches.
  - Thug Life's `RenderMainPass` seam is unchanged.
  - Rings' reflected fields and Pyro's structs are intact.
  - Graffiti's decal pass is fixed in `shared/ProjectedDecals` (g-buffer normals, D32S8 depth descriptor).
- **Celestials:**
  - `CelestialTerrain` / atmosphere moves and `CopyOnWriteList` children are fine: Kiwi's Marbles reparenting and DOH spawning write through its locked `Add`/`Remove`, and the other users only enumerate.
  - Godzilla, Sphinx, Dent Wizard, DOH placement, Graffiti's CPU march, the Iron Man teleport, the providers and the Pyro atmosphere are all fine.
- **Camera:** the camera controllers and Glass `_fovRadians` are intact. Hot Pursuit still leases four secondaries.
- **IVA:** `IvaForceRender` and `IvaCamera` are unchanged.
- **Other submods with no change needed:** Kitchen Sink G-load, Kitten Animations fields, Zippo, Dont Stifle Me (editor bodies untouched), Eternal Flame, Garry's Torch, The Tick, DOH, Save Yourself, Skittles, BYO Music, shell hooks, `NativeSaveHooks`.

## Save compatibility

Sidecar ids, versions and payloads are unchanged. Paint bits are render-only and are not saved. The cooler's
`MaxMeals` changes its full-load capacity only. RISK-C and RISK-D are listed above.

## Validation and native acceptance

| Check | Result |
|---|---|
| `dotnet build mods/unscience/Unscience.slnx -c Release` (first, before fixes) | 2 errors: Pebbles CS7036 (`sparseTextures`), and `shared/ProjectedDecals` CS1061 (fixed by the shared lane, f4d7bf8) |
| Same build after fixes | **PASS**, 0 warnings, 0 errors |
| `bash mods/unscience/tools/run-game-free-tests.sh` | **22/22 suites PASS**: world-saves, `Ksa6067Checks` (new), updated `Ksa5801Checks`, render-filter selection remap, capsule glass, free-fallin `ModelNormal.frag` live patch, Iron Man gauge transpiler and probe-skip fixture |
| Negative control `KSA_DLL_DIR=../ksa-game-assemblies_prev/current/dll` on `ksa-upgrade.tests` | **PASS**: every 5707–5949 check passes; `Ksa6067Checks` fails at its first check (`Compose` signature) |
| `beverage-cooler.native-tests` against the 6067 `KSA.dll` (third-party deps via `KSA_EXTRA_DLL_DIRS`) | **PASS**: native XML, 12 meals + 2 canisters with `MaxMeals`, render cache, save round trip |
| `validate-stage.py`, `tools/check-dist.py artifacts/stage/unscience`, `check_runtime_bootstrap.py` (19 cases), `check-cooler-assets.py` | **PASS** |
| Native game / editor / Vulkan | **NOT RUN** |

Native acceptance still required: see the in-game list in
[`docs/upgrade-ksa/mods/unscience.md`](../../../docs/upgrade-ksa/mods/unscience.md#in-game-acceptance), which
names the harness scenario ([game-tests](game-tests.md)) covering each scripted item. Every
item that was pending at 5949 and earlier is still open.
