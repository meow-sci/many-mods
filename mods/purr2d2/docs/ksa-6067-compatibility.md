---
type: Compatibility Review
title: KSA 2026.12.7.6067 compatibility review
description: What KSA 5949 to 6067 changed for Purr2D2 (clutter sweep API, reflection-probe state bit, deferred g-buffer pre-pass, mesh colliders in the shared mesh buffers, storage usage on those buffers), how each was fixed, what was verified offline and what still needs a game session.
tags: [purr2d2, ksa-upgrade, compatibility, 6067]
generated: { by: claude-code/opus-5.5, at: 2026-12-11T18:00:00Z }
status: stable
---

# KSA 2026.12.7.6067 compatibility review

- Previous validated build: **KSA 2026.11.25.5949** (managed/host only, [acceptance record](ACCEPTANCE.md#ksa-202611255949-upgrade-2026-11-25)).
  The OLD tree (`ksa-game-assemblies_prev`) is 5949 and `version.json` covers revisions 5950-6067, so there is no gap.
- Target: **KSA 2026.12.7.6067**. `KSA.dll`, `Planet.Core.dll` and `Planet.Render.Core.dll` changed;
  `Brutal.Vulkan` and `Brutal.Vulkan.Abstractions` are unchanged (same MVIDs).
- Every game touchpoint, with where to look next time, is in the repository's touchpoint map
  [`docs/upgrade-ksa/mods/purr2d2.md`](../../../docs/upgrade-ksa/mods/purr2d2.md), which replaces the old
  `upgrade-ksa` skill and its integration audit.

## Findings

Finding 1 is history: the coverage hooks were removed on 2026-12-12.

| # | Touchpoint | Game change (rev) | Class | Severity | Fix |
|---|---|---|---|---|---|
| 1 | Sliced ground clutter coverage: `SliceClutterCoverageHooks`, `SaberRuntime.ClutterCoverage` | `MultiCubeCellGrid.InstanceReach` → `InstanceBounds`, `GetOverlappingCellsLoaded` → `GetSweptCellsLoaded(start, end, bound)`, `BubbleClutterStatics.Update(…, double stepSeconds)` and `Universe.SyncGroundClutter(double)` for collider lookahead (6012) | compile | high (build) | Targets the swept-cell query; the coverage filter mirrors the native `GatherKernel` point-sweep test so sliced clutter stays removed from every cell the game sweeps. |
| 2 | Clutter tint marker in PartModel state flags | Bit 13 became `RECEIVES_REFLECTION_PROBE` (6016), read by `MeshIndirect.frag` and the glass shaders | shader / struct-layout | high | Fail-closed check refused the tint: sliced rocks and trees drew untinted and foliage cards lost their material. Marker moved to bit 14, luminosity float bits 14-30 ride flag bits 15-31 (sign always clear), bits 12/13 the RGB10 alpha. Lossless; saved `_ct` mesh ids unchanged. |
| 3 | Clutter tint and foliage in the main view | Deferred shading: g-buffer pre-pass `MeshNormalIndirect.frag` writes albedo (6006), `PbrMaterialRenderer` resolves (6041); `MeshIndirect.frag` only lights secondary views and probes | render / shader | high | Without a fix the main view would show sliced clutter in the untinted atlas color. The tint now also rewrites the pre-pass (after its `sampledColor` declaration, before frost/wetness and the albedo write); foliage pre-pass anchors moved to `SpecularAaRoughness` and thin-film is kept off foliage there. Remaining difference: the pre-pass has no shadow/lighting sets, so generated leaves in the main view are lit by native PBR without the back-light term (secondary views keep it). |
| 4 | Runtime fragment colliders | `ColliderModule.Template.OnDataLoad` calls `MeshReference.AddToInterleavedBuffers` for mesh colliders so `AeroVoxelizer` can read them (6005) | GPU memory / lifecycle | high | After startup the native call would advance the fixed shared-buffer counters (making mesh growth refuse) and leave a device mesh that is never uploaded, which the voxelizer then reads every frame. Fragments now interleave their `_collision` hull on the worker, upload it into the slice arena with the render surfaces and bind it before registration, so the native call is a no-op. |
| 5 | Runtime mesh growth usage check | Shared buffers always carry `StorageBufferBit` (6005; voxelizer binds them whole) | semantic | high | `ValidateBuffer` treated storage usage as ray-tracing only and would refuse growth whenever RT was off. RT-only usage is now device address and AS input; the storage-range device limit applies whenever storage usage is present. |
| 6 | Growth MVID gate | New KSA, Planet.Render.Core, Planet.Core modules | contract | high (fail-closed) | Re-audited: buffer creation/rebuild, queue and RT descriptor publication, thumbnails, BLAS, and the new voxelizer reader (detects replaced handles in `PrepareBuffers` and rebuilds its descriptor set). Pinned both shipped 6067 `KSA.dll` builds (snapshot `c193c044…`, installed `48996a0c…`; their method IL is identical, only compiler-generated names differ), `Planet.Render.Core` `3dea412c…`, `Planet.Core` `c837be24…`. 5949 and older identities reject. |
| 7 | Water glow shader | `Global.glsl` camera UBO gained `inverseViewProjection` (6056) | shader-include | none | Mod reads members by name through the native include; compiles. Host check offsets updated. |
| 8 | Blade and water passes | Main depth D32S8 (6035); deferred passes; 14 viewports with `ReflectionProbe` (6016) | render | none | Stencil already attached from the live target; translucency postfix order unchanged; only Main/Secondary views draw. |
| 9 | Input | `Program.OnKey` reads `ConsoleWindow.IsOpen`/`KfsTextBoxWidget.IsTyping` first (5972) | semantic | low | Mod prefixes still run first; host check order relaxed. |
| 10 | MSAA resolve contract | Resolve mode moved from `TargetImage` construction to `AsColorAttachment`/`AsDepthAttachment` (average/max unchanged) | host-check | none | Host check reads the attachment calls. |

Pre-existing tool drift fixed on the way (not caused by 6067): `check_clutter_slices.py` read the pre-5801
GroundClutter LOD schema and missed the `Slicing/Planes` sources. Not fixed: `check_stock_slices.py`'s legacy
service-module ids (`CoreServiceModuleA_Prefab_SetAHeight*`) no longer exist (now `SetA1SingleA`…`SetA4QuadA`,
already in 5949); its `--structural` mode works.

## Verification

Run on Windows against the 6067 snapshot (`KSA_DLL_DIR`), with the installed 6067 game for GLBs and the
missing `Microsoft.Extensions.Logging.Abstractions` (`KSA_DEPENDENCY_DIR`):

- `dotnet build mods/purr2d2/Purr2D2.slnx -c Release`: 0 warnings, 0 errors.
- All managed checks in `validate.py --run-tests` pass; it still reports failure only because glslangValidator is
  not installed.
- Host checks pass: fragment templates (frame/input/save hooks, water ABI, environment lights), force host,
  mesh growth (planning and real-host IL), clutter coverage, clutter runtime, manual contact, inspect host, cached
  ribbon, slice detection, vessel intents, replay capture, slice replay, bootstrap, cape assets (source and stage),
  wood cut, cape cloth, slice JIT warm-up.
- `check_clutter_tint.py`: managed and evaluated albedo checks pass for `MeshIndirect.frag`,
  `MeshIndirectRaytraced.frag` and `MeshNormalIndirect.frag`; its glslang step did not run. Instead every
  rewritten variant (forward, opaque, frost, dynamic, ray-traced, ray-query, the deferred pre-pass static,
  wet/frost, dynamic and translucent variants, both shadow shaders) and the saber/water shaders were compiled
  with the game's own `shaderc_shared.dll` against the 6067 includes. Not checked: linking and push-constant
  reflection.
- Real 6067 meshes: `check_clutter_slices.py` (rocks and nine tree types, 23 PASS) and
  `check_stock_slices.py --structural` (19 PASS).
- `tools/release/validate-stage.py` on the staged mod passes.
- No offline check covers the collider upload path (finding 4). The in-game `slice-part` scenario covers it (see below).

### In-game run (2026-12-11, harness)

Two sessions of 6067 through `harness/ksa-agent --mod purr2d2` (StarMap 0.5.4, 1920x1080), driven only by
bridge commands and `reflect.*`; no human mouse.

- Run 1, profile `low` (RT off, vessel reflections off): `launch --build` ready in 24 s; `run smoke` 12 passed,
  0 failed.
- Run 2, profile `high-rt` (RT on) with `vesselCubemapReflections = true`: ready in 26 s. The setting was put
  back to `false` (and `IVARayTracing` to `false`) after the run.
- Logs, both runs: no `[purr2d2] ... unavailable` line, no `requires the audited KSA` line, no Vulkan or
  validation line, no purr2d2 exception. The game log has no errors and ground clutter builds. The only
  purr2d2 warning is the networking report (`Runtime networking: INCOMPATIBLE`: `System.Net.Sockets` is loaded
  both in an unnamed load context and in Default under the StarMap harness host). It is not related to 6067 and
  the mod continues to `Ready`.
- Readiness read with `reflect.get`, both runs: clutter tint shader ready (not failed); foliage pre-pass,
  color, CSM and point-shadow variants ready; foliage material compatible for main and ray-traced pipelines;
  mesh growth `Ready`, enabled, not unsafe; environment-light patch compatible. Run 2 confirms all of these
  with RT and vessel cubemap reflections on. Clutter coverage hooks are lazy and stay uninstalled until the
  reach-extension setting is used by a kitten owner, as designed.
- Landed the default Rocket, sent a kitten on EVA (`EVADoor.PerformEvaForSeat`), enabled the mod and equipped
  the saber: the overlay (BFL9K window, Furce and Swing circles, slice buttons) draws. The ignited blade renders
  and lights the ground in the main view on the pad concrete, on grass beside trees and next to the rocket, in
  both RT off and RT on runs (with reflections on in run 2).
- Not driven: an actual slice. Assisted selection starts (`Queue(SelectSlice)`, then a scripted
  `Cursor.SetDesktopPosition` plus a bridge ImGui click) and the CPU ray search runs to completion, but it
  found no target on the Rocket's engines or capsule, or on nearby rocks. Trees stayed beyond reach. The
  game's own `PartPicker` also reported no Rocket part under the same scripted cursor. It hit only the
  kitten's backpack, so the scripted cursor does not reproduce a real hover on that vessel. Whether a real
  mouse slices on 6067 is still open. A hand-driven overlay swing did not reach a part either.
  `BeginAssistedSlice` cannot be called directly because the bridge cannot pass a `Ray` value.
- Not checked: fragment colliders in the aero-effects overlay, forced arena growth (no fragments were made),
  sliced clutter tint and foliage in any view, secondary or camera-window views, Furce lift/throw, water, save,
  reload and system switch.

### Harness scenarios (2026-12-11, later)

Purr2D2's scripted scenarios ([Testing Purr2D2 in the game](game-tests.md)) drive slices through the mod's own
code paths with `purr2d2.*` bridge commands, so the "Not driven" items above are now covered.

Fresh launches with profiles `low` and `purr2d2-rt` (RT and vessel reflections on):

- `smoke`, `slice-part`, `slice-clutter`, `growth` and `saves` all pass.
- A stock tank is cut into fragments with colliders. The aero voxelizer runs over them every frame without error.
- A tree is cut. Its pieces keep the tint and foliage meshes, drawn in the main view and in a secondary game view.
- The arena grows from 128 to 256 MiB of vertices.
- Fragments come back after a save and a load.
- The logs have no Vulkan, validation or exception lines.

They found one mod fault, now fixed: the clutter check at the end of a multi-frame part search used a stale
absolute ray and refused part clicks as "Terrain cannot be captured". Details are in `ACCEPTANCE.md`.

## In-game test plan

Items 1 to 4 and the save/reload half of item 5 pass in the harness (the scenarios above, RT off and on). Still
needed:

- a Vulkan validation-layer run;
- editor thumbnails after growth;
- water and D32S8 blade targets;
- system switch.
Run `harness/ksa-agent --mod purr2d2 launch --build` and `run smoke`, then by hand (with Vulkan validation when
possible), following the touchpoint map's in-game acceptance list. The checks most at risk from this upgrade:

1. Log: no `[purr2d2] Native clutter tint …unavailable`, `Native foliage … unavailable`, or
   `Native mesh growth requires the audited KSA …` lines.
2. Slice stock parts and fly the fragments with the aero-effects overlay on: no garbage voxels, no device loss.
3. Force several growths with RT off and on: growth succeeds, editor thumbnails and secondary views still draw.
4. Cut rocks and trees: pieces keep the ground color in the main (deferred) view and a secondary view; leaves
   clip and are double-sided; enable the experimental vessel reflections and check tint is unchanged.
5. Save, reload and switch system: fragments, hilts and kitten choices come back.
