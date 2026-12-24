---
okf_version: "0.2"
---

# unscience

unscience is one KSA mod bundling a suite of submods (adapter, library and tests per submod); repository-wide knowledge (build layer, releases, commits, harness) is in [../../../docs/index.md](../../../docs/index.md).

## Orientation

* [unscience overview](overview.md) - What unscience is, its project map (entry, submod adapters, libraries, tests, tools), payload, and how to build and check it from the repository root.
* [unscience maintenance rules](maintenance-rules.md) - The full unscience engineering rules: discovery docs, game integration scope, scene-save obligations, HotkeyGuard and code conventions.
* [unscience repository index](REPOSITORY_INDEX.md) - Discovery guide to every unscience submod, library and test project: what each does, its saves and KSA compatibility notes.

## Testing in the game

* [Testing unscience in the game](game-tests.md) - The harness layer, the unscience.* bridge commands and what the smoke, menu, panels, dropdowns, toolbox-list, pages, paint, render-filter, blinky-signal, free-fallin, thug-life, hot-pursuit and pebbles scenarios check, with the 6067 acceptance item each covers, the results of the latest live run on KSA 2026.12.16.6121 and what is still not scriptable.

## Known issues and backlog

* [unscience known issues](ISSUES.md) - Known gaps, regressions and pending in-game acceptance for unscience, newest KSA review first.
* [work items to do](TODOs.md) - Loose backlog of unscience follow-ups.
* [flexo robotics — ABANDONED (mod removed 2026-08-23; not to be reattempted this way)](plans/MOD_IDEAS.md) - spawn lots of kitten evas ..
* [TODOs](plans/TODOs.md) - Backlog notes: TODOs.

## Game integration scope

* [00 — Unscience supermod shell + `ksa-abstractions.lib` game-integration scope](scope/00-architecture-and-abstractions.md) - Shell entry points (`Program.OnDrawUiFrame`/`OnFrame`/`OnDrawUiConsole`/`Dispose`, `DrawProgramMenusHook`), `GameSettings.OnKeyAll` (still first in `Program.OnKey`) and the `PrepareFrame` handoff order are unchanged;...
* [Unscience — Full Game-Integration Scope](scope/FULL_SCOPE.md) - Entry point to the game integration scope: table of contents and status of every area, and the KSA update workflow.
* [Audio — BYO Music integration](scope/audio.md) - No 5949 audio change: `GameAudio`, `SpatialAudio`, `ChannelGroupReference`, `ChannelWrapper`, `AudioBindings` and `Content/Core/Sounds.xml` are identical; `ModLibrary`/`Vehicle` changed only outside the members BYO...
* [Camera / View Mods — Game Integration Scope](scope/camera.md) - KSA 6067: Hot Pursuit fits its feed size inside the main viewport (`ViewportEx.FitWithin`, rev 6021); `ViewportRegistry.MAX_VIEWPORTS` is 14 (6 reflection-probe viewports, rev 6016) with still four secondaries; glass,...
* [Scope: Celestial Welding & Lights (kiwis-marbles, zippo)](scope/celestial-and-lights.md) - KSA 6067: no code change. Kiwi's Marbles weld seams hold across the 5999/6000 `CelestialTerrain`/atmosphere moves; `IParentBody.Children` is a `CopyOnWriteList` (6036) whose `Remove`/`Contains`/`Add` the re-parent use...
* [Character / Material / GPU-Customization Mods — Game Integration Scope](scope/character-and-materials.md) - Vehicle Paint, Kitten Color, Engine Emissive, DOH and Kitten Animations game seams; at KSA 6067 paint moved to StateBitFlag bits 14..31 and also patches the deferred pre-pass MeshNormalIndirect.frag.
* [Decals (graffiti) — Game Integration Scope](scope/decals.md) - Graffiti's game touchpoints: the ResolveAttachments postfix, picking and anchors; the shared ProjectedDecals renderer seams are mapped in docs/upgrade-ksa/mods/shared.md.
* [DOH click-to-spawn — KSA 5801 integration](scope/doh-placement.md) - Spawn at... sits immediately right of Spawn Kitten(s); refresh moves below.
* [Exhaust Plumes (pyro) — Game Integration Scope](scope/exhaust-plumes.md) - No code change: every typed, struct, Harmony, reflection and GLSL touchpoint pyro uses is byte-identical or moved only by line number.
* [Game Integration Surface — master index (unscience KSA mod suite)](scope/game-integration-surface.md) - Master index of every unscience game integration point (Harmony patches, reflection, game types, shaders, assets).
* [Ground clutter: imported GLB materials](scope/ground-clutter-glb-materials.md) - The GLB conversion is unchanged through KSA 6067; opacity, diffuse and bindless conventions hold, and imported materials share the 6033 clutter shader cache like stock ones.
* [Ground clutter: Pebbles](scope/ground-clutter.md) - At KSA 6121 Pebbles keeps the stock `Impostor` of far trees and takes 1-8 LODs; since 6067 Pebbles borrows the renderer-owned per-planet `ClutterSparseTextures` (5973-5977) and keys its source-colour shader variant apart in the 6033 clutter shader cache.
* [Parachutes (free-fallin) — Game Integration Scope](scope/parachutes.md) - Permanent reference for detecting when KSA game updates break free-fallin, the global parachute texture/tint/PBR customizer.
* [Part Editor & Robotics — Game Integration Scope](scope/part-editor-and-robotics.md) - Editor/robotics game seams (Don't Stifle Me, Godzilla, PartCloner): unchanged at KSA 6067; the Iron Man editor seams moved to Spacecat Spiff.
* [Pixel-Grid & Custom-Render Mods — Game Integration Scope](scope/pixel-grids-and-render.md) - Blinky, Its So Shiny and Thug Life game seams and the shared PartRenderFilter; KSA 6067 fixed the five-parameter Compose* overloads, selection-outline remap, probe skips and the Blinky comms guard.
* [Planetary rings — rocky-mcrock-face](scope/rings.md) - Rocky McRock Face and Bloomin Onion ring seams; every reflected member and struct is present and unchanged at KSA 6067, and the risks remain 5916 runtime system switching.
* [Save/load lifecycle integration](scope/saves.md) - The asset-only part creates no sidecar or save participant.
* [Legacy standalone references](scope/standalone-mods.md) - Only Unscience is distributed.
* [Sphinx — body-fixed imported GLB statics](scope/statics.md) - Sphinx body-fixed GLB statics: StaticObjectRenderer hooks and physics seams; at KSA 6067 the pre-pass writes the full g-buffer but static colour still comes from forward StaticObject.frag.
* [UI / Customization Mods — Game Integration Scope](scope/ui-customization.md) - You Didn't See Anything, skittles and Kitchen Sink UI/capsule-glass seams; KSA 6067 restored the capsule-glass filter (Compose* signature) and noted the GaugeCanvas.IsVisibleInAll refactor.
* [Vehicle Manipulation / Physics Mods — Game Integration Scope](scope/vehicle-physics.md) - KSA 6067: no Harmony anchor or reflected member in this area broke; 6054 replaced `Vehicle.IsControllable` with comms control authority (`Vehicle.Authority`, `IsControllable => Authority == Full`).

## Saves design and validation

* [Unscience save/load implementation plan](plans/SAVES.md) - Ordinary KSA saves should remember Unscience scene setups and restore them when loaded, without a second save browser or the abandoned UX redesign.
* [Scene save implementation coverage and native acceptance](plans/saves-acceptance.md) - All durable state is native: selected part variant/placement, Habitat meals/canisters and fractional consumption, and KeyframeAnimation current/target times.
* [KSA save lifecycle assessment (5402)](plans/saves-game-lifecycle.md) - Research source: `../ksa-game-assemblies/current/decomp/KSA/` on 2026-09-12.
* [Save persistence: assessment of the abandoned UX branch](plans/saves-runtime-models.md) - Research baseline: main `72add8e`, `feature/new-ux` `5d485cd`, common ancestor `e148a60`.
* [Unscience save coverage inventory](plans/saves-state-inventory.md) - Research baseline: KSA 5402, main's 28 shipped submods, September 2026.

## Compatibility (current)

* [KSA 6121 upgrade: impact, fixes and acceptance](ksa-6121-compatibility.md) - Upgraded the suite from 2026.12.7.6067 to 2026.12.16.6121: Blinky's comms guard follows the new NoSignal authority, Pebbles keeps the impostor data of Earth's far trees and the game's new clutter limits, graffiti takes the new screen space shadows; all thirteen harness scenarios pass, and an Earth forest and graffiti were checked by hand in the game.
* [KSA 6067 upgrade — impact, remediation and acceptance](ksa-6067-compatibility.md) - Upgraded the suite from 2026.11.25.5949 to 2026.12.7.6067: one compile break and ten silent render, reflection and gameplay breaks fixed (two were Iron Man's, since moved to Spacecat Spiff); the 2026-12-11 live run passed all eleven harness scenarios and fixed Hot Pursuit window sizing, Pebbles never applying and a spurious War Paint startup error; live risks listed.
* [unscience game touchpoints (repository root)](../../../docs/upgrade-ksa/mods/unscience.md) - Condensed per-submod index of every game touchpoint, the full string-reflection watchlist, render/shader couplings and in-game acceptance; follow it on a KSA upgrade.

## Research

* [NavBall — Decompiled Code Analysis](NAVBALL_INFO.md) - Research notes on how the KSA navball is drawn and driven.
* [PIXEL PART DEBUG](notes/PIXEL_PART_DEBUG.md) - Research Notes notes: PIXEL PART DEBUG.
* [problem](plans/ADDITIONAL_VIEWPORTS_ANALYSIS.md) - i want to have additional viewports render video inside imgui windows OR on quads or something like that.
* [problem](plans/ANIMATION_SYSTEM_ANALYSIS.md) - the game now has a built-in animation system for parts
* [Axle escape from collider bearings](plans/AXLE_COLLIDER_ESCAPE_INVESTIGATION.md) - Investigated 2026-09-13 using the local KSA 2026.9.7.5402 decompilation and its bundled BepuPhysics/BepuUtilities assemblies.
* [DOH: click-to-spawn research](plans/DOH_CLICK_TO_SPAWN_RESEARCH.md) - Research notes: DOH: click-to-spawn research.
* [Humble Arteest immediate white vessels (5801)](plans/HUMBLE_ARTEEST_5801_PAINT_INVESTIGATION.md) - The player reports that whole vessels glow bright white immediately on Enable, before applying a color.
* [Primitive subtraction and hollow colliders in KSA](plans/KSA_COLLIDER_SUBTRACTION_RESEARCH.md) - KSA can represent collision geometry with holes, but the inspected build does not expose primitive subtraction, and its bundled Bepu implementation has no built-in subtractive shape.
* [Pebbles: ground-clutter source map](plans/PEBBLES_SOURCE_MAP.md) - Historical source investigation, 2026-09-05; KSA 2026.9.7.5402.
* [Why high CrashTolerance does not make a multi-vehicle machine indestructible](plans/VEHICLE_DESTRUCTION_INVESTIGATION.md) - Investigated 2026-09-13 against KSA 2026.9.7.5402, using `../../ksa-game-assemblies_prev/current/decomp/KSA/`.

## Plans and feature notes

* [Blinky Engine Ignition Regression Research](plans/BLINKY_FIX.md) - Plan notes: Blinky Engine Ignition Regression Research.
* [Dent Wizard and upstream Kitchen Sink integration](plans/DENT_WIZARD_UPSTREAM_INTEGRATION.md) - Merged upstream `9fcd42d` (`feat(kitchen-sink): add scene-saved G-load protection for KSA 5438`) into local `main` containing `3778fb7` (`feat(dent-wizard): add target-relative vessel launcher`).
* [DOH despawn / late shutdown follow-up (5801)](plans/DOH_DESPAWN_5801_FOLLOWUP.md) - The DOH removal implementation below is superseded by the native kill-action follow-up.
* [DOH native kill action (5801)](plans/DOH_NATIVE_KILL_5801.md) - The complete two-kitten Windows session reports an `IndexOutOfRangeException` in `SkeletalAnimClip.Sample → BoneAnimRuntime.Update → KittenEva.UpdateRenderData` after one DOH despawn.
* [DOH native kitten roster integration](plans/DOH_ROSTER_INTEGRATION.md) - DOH previously constructed KittenEva vehicles without adding KittenRosterEntryData.
* [EVA System Reference — KittenEva On-Demand Vehicle Instantiation & IVA Door Ingress/Egress](plans/EVA.md) - KSA treats EVA kittens as full `Vehicle` entities.
* [Fix Plan — Current Gaps vs KSA `2026.6.9.4750](plans/FIX_CURRENT_GAPS_PLAN.md) - Remediation plan for breakage found by auditing the unscience suite against the current KSA build `2026.6.9.4750` (previous: `2026.6.8.4680`).
* [IVA visibility follows explicit Kitchen Sink switches](plans/IVA_VISIBILITY_SWITCHES.md) - Plan notes: IVA visibility follows explicit Kitchen Sink switches.
* [KSA Keyframe Animation System — Research & Implementation Guide](plans/KEYFRAME_ANIMATIONS.md) - Covers: how `KeyframeAnimationModule` works end-to-end, how `CoreElectricalAPrefabSolarPanelB` is the first example, and how to author custom parts with animated rotor/hinge subparts.
* [Dynamic Per-Instance Mesh Deformation Plan](plans/MESH_DEFORMS.md) - Dynamic mesh deformation is practically achievable for KSA mods, but only via GPU vertex-shader deformation driven by per-instance data injected at `PartModel.AddInstance`.
* [NITE LITES — Seeing Vessel Lights From Orbital Heights](plans/NITE_LITES.md) - Plan notes: NITE LITES — Seeing Vessel Lights From Orbital Heights.
* [ONE POINT OH FEATURE GAP](plans/ONE_POINT_OH_FEATURE_GAP.md) - -✅ fix load subparts visual issues with the log messages etc
* [overview](plans/THUG_LIFE_MEME_MOD.md) - i added a thug-life and thug-life.lib pair of csproj's to the project already for a thug-life mod
* [War Paint kitten coloring consolidation](plans/WAR_PAINT_CONSOLIDATION.md) - Plan notes: War Paint kitten coloring consolidation.
* [War Paint preset editor refactor](plans/WAR_PAINT_PRESET_EDITOR.md) - The War Paint panel now edits named presets, with a full-width filterable combo and Apply to Kittens / Save Changes / New Preset / Delete actions.
* [You Didn't See Anything](plans/YOU_DIDNT_SEE_ANYTHING.md) - Plan notes: You Didn't See Anything.

## Sub-folders

* [Iron Man plans](plans/iron-man/index.md) - Historical: flight computer, flight modes, orientation, surface teleport and research for Iron Man, which has since moved to the Spacecat Spiff mod (`mods/spacecat-spiff`).
* [Pending ideas](plans/pending/index.md) - Unstarted plans and ideas (draft).
* [Harmony reference](harmony/index.md) - Local copy of the Harmony documentation used while writing patches.

## Historical

* [Completed plans](plans/done/index.md) - Implemented or abandoned plans kept for context (deprecated).
* [KSA Upgrade — `2026.6.9.4750` → `2026.7.9.5018](plans/KSA_5018_UPGRADE.md) - Impact review + remediation record for the game update landed on 2026-07-25.
* [KSA Upgrade — `2026.7.9.5018` → `2026.8.3.5117](plans/KSA_5117_UPGRADE.md) - Impact review + remediation record for the game update landed on 2026-08-01.
* [KSA `2026.8.19.5261` upgrade — impact review & remediation record](plans/KSA_5261_UPGRADE.md) - Reviewed: 2026-08-11 · Span: `2026.8.3.5117` (recorded baseline) → `2026.8.19.5261` (~140 revs) Trees: NEW `ksa-game-assemblies` @ `2026.8.19.5261`; OLD `ksa-game-assembliesprev` @ `2026.8.5.5168` Install:...
* [KSA `2026.8.22.5348` upgrade — impact review & remediation record](plans/KSA_5348_UPGRADE.md) - Reviewed: 2026-08-23 · Span: `2026.8.19.5261` (recorded baseline) → `2026.8.22.5348` (87 revs) Trees: NEW `ksa-game-assemblies` @ `2026.8.22.5348`; OLD `ksa-game-assembliesprev` @ `2026.8.19.5261` Host: macOS.
* [KSA `2026.9.7.5402` upgrade — impact review & remediation record](plans/KSA_5402_UPGRADE.md) - Reviewed: 2026-09-02 · Span: `2026.8.22.5348` (recorded baseline) → `2026.9.7.5402` Trees: NEW `ksa-game-assemblies` @ `2026.9.7.5402`; OLD `ksa-game-assembliesprev` @ `2026.8.22.5348` Host: macOS.
* [KSA 5438 — reconcile local Kitchen Sink work with upstream](plans/KSA_5438_RECONCILIATION.md) - Local `main` was fast-forwarded from `d251bd8` to upstream `4685c7f` after fetching origin.
* [KSA 5438 upgrade — impact, remediation and acceptance](plans/KSA_5438_UPGRADE.md) - Local follow-up: KSA5438RECONCILIATION integrates the concurrent Kitchen Sink G-load/save work and Flexo removal.
* [KSA 5482 upgrade — impact, remediation and acceptance](plans/KSA_5482_UPGRADE.md) - The update breaks compilation (one renamed scheduler masking 16 errors in 8 projects) and silently disables several features that still compile.
* [KSA 5638 upgrade — impact, remediation and acceptance](plans/KSA_5638_UPGRADE.md) - The update breaks compilation in two places and silently disables or corrupts several features that still compile.
* [KSA 5707 upgrade — impact, remediation and acceptance](plans/KSA_5707_UPGRADE.md) - KSA 5707 breaks compilation in two places and silently breaks four features that still compile (Iron Man save load and copies, Sphinx on low-end GPUs, Pebbles' new pre-pass) plus one DOH naming edge case and one...
* [KSA 5801 upgrade — impact, remediation and acceptance](plans/KSA_5801_UPGRADE.md) - Upgraded the suite to the supplied 2026.11.10.5801 build.
* [KSA 5901 upgrade — impact, remediation and acceptance](plans/KSA_5901_UPGRADE.md) - Upgraded the suite to the supplied 2026.11.16.5901 build.
* [KSA 5949 upgrade — impact, remediation and acceptance](plans/KSA_5949_UPGRADE.md) - Upgraded the suite to the supplied 2026.11.25.5949 build.
* [Primitive subtraction and hollow colliders in KSA](plans/KSA_COLLIDER_SUBTRACTION_RESEARCH.md) - KSA can represent collision geometry with holes, but the inspected build does not expose primitive subtraction, and its bundled Bepu implementation has no built-in subtractive shape.
