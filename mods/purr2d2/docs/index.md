---
okf_version: "0.2"
---

# Purr2D2

Purr2D2 is a Star Wars themed KSA mod (energy blades, the Furce, slicing, somersaults, capes); repository-wide
docs (build, releases, CI, commits) are in [../../../docs/](../../../docs/index.md).

## Orientation

* [Purr2D2 overview](overview.md) - Entry point for Purr2D2: what the mod does, its projects and source map, its payload, and where its checks and harness hooks live.
* [Implementation map](IMPLEMENTATION_PLAN.md) - Which source folders own which part of Purr2D2 and how one slice transaction flows from selection to native replacement.

## Design

* [Saber overlay and multiple EVA kittens](research-saber-overlay.md) - How the Purr2D2 menu, enable toggle, overlay controls and per-kitten rows behave.
* [Settings windows](settings-window.md) - The console-style settings and kitten saber windows: sections, layout and spacing rules, what text they may carry, and their harness coverage.
* [HUD layout controls](hud-layout.md) - How players arrange, detach, reattach and reset the Saber, Furce and kitten HUD panels.
* [Cutting architecture](research-cutting.md) - How Swing and Select part to slice divide responsibilities between animation, background preparation and the native commit.
* [Furce expansion breakup](force-breakup.md) - How outward Shift+scroll tension in Move Furce prepares and commits a multi-chunk breakup of captured vessels.
* [Grounded somersault controls](somersault.md) - Current behavior of the somersault buttons, jump combo window and their input and physics hooks.
* [Per-kitten save and restore](persistence.md) - How per-kitten saber, cape and equipment choices are stored in purr2d2.json beside native saves and restored.
* [Sliced pieces and save games](saved-pieces.md) - Where the meshes of sliced pieces live: in memory only by default, beside each save when the player asks for it; the one version of the mod's save data and how saves of other versions are ignored; how a save loads pieces or goes on without them, and how all of them are deleted.

## Compatibility

* [Compatibility and integration map](COMPATIBILITY.md) - Every KSA, StarMap and Harmony seam Purr2D2 depends on, audited against the pinned KSA 2026.12.16.6121 snapshot.
* [KSA 6067 compatibility review](ksa-6067-compatibility.md) - What KSA 2026.11.25.5949 → 2026.12.7.6067 changed for Purr2D2 (deferred g-buffer, reflection-probe state bit, collider meshes in the shared buffers, clutter sweeps), the fixes, and what was verified offline.

## Validation

* [Purr2D2 checks and release specifics](releases.md) - Which checks gate a Purr2D2 release, how to run them from the repository root, and what is specific to Purr2D2's releases and updates.
* [Host metadata and frame-loop inspection](host-validation.md) - How tools/inspect_host.cs checks hook signatures, private members and render order against the real KSA DLL without loading it.
* [Testing Purr2D2 in the game](game-tests.md) - The harness layer, test vessel and purr2d2.* bridge commands, and what the smoke, slice-part, slice-swing, swing-contact, slice-clutter, growth, saves, saves-restored, saves-cleaned, saves-outdated, windows and game-profiler scenarios check, with their results on 6121 and 6067.
* [Acceptance record](ACCEPTANCE.md) - Dated record of each feature and compatibility revision with its managed, host and native acceptance evidence.
* [Slice performance measurements and preparation](slice-performance.md) - Where a slice and the physics of its pieces spend their time, how to measure it (profiler rows, purr2d2.perf, purr2d2.frames), what the 2026-12-12 work saved, and the JIT warmup and export changes.

## Research

* [BFL9K rendering and art contract](research-rendering.md) - How the hilt, HDR blade, lights and generated fragments are rendered through KSA's native pipeline.
* [Hilt asset pipeline](research-assets.md) - How the original procedural hilt model and textures are generated and what the shipped asset contract is.
* [Saber audio implementation and research](research-audio.md) - Saber audio assets, their provenance and how spatial FMOD playback is implemented in KSA.
* [EVA holding pose and emitter frame](research-pose.md) - Verified KSA seams and the implemented arm pose overlay that holds the saber and derives the blade emitter frame.
* [Arbitrary slicing](research-slicing.md) - How a part is cut along the blade's plane: the plane, the geometry that accepts any mesh, fragment export and the native replacement transaction, and what is tested.
* [Arbitrary slice physics and persistence](research-slicing-physics.md) - Mass, inertia, momentum and save behavior of sliced fragments, including the stock strut and panel mass investigation.
* [Native geometry feasibility and practice targets](research-native-assets.md) - What native vessel geometry is available for cutting and how the generated practice targets were built.
* [Optional kitten capes](research-capes.md) - Feasibility research and implementation contract for capes built on KSA's native parachute cloth solver.
* [Per-kitten customization with native game saves](research-persistence.md) - Source investigation and design alternatives that led to the implemented per-kitten persistence.
* [Grounded jumping somersaults research](research-somersault.md) - Research and recommended plan behind the somersault feature, with an addendum on the implemented boosts.

## Historical

* [Quiet breakup, repeat slicing, reach settings and manual contact plan](slicing-improvements-plan.md) - Implemented 2026-10-23 plan for quiet breakup, re-sliceable debris, slice grace and manual-swing contact cutting.
* [Saber clashes, capture radius and per-kitten controls plan](interaction-features-plan.md) - Implemented 2026-10-26 plan for saber clashes, Furce capture radius, per-kitten length and deployment, automatic swing and related UI.
* [Runtime selectable slice detection and plane strategies](slice-strategies-refactor-plan.md) - Implemented 2026-11-02 specification for selectable slice detectors, plane strategies and queued vessel and clutter processing; superseded on 2026-12-12 by one way of working without choices.
