---
okf_version: "0.2"
---

# sky-fawkes

sky-fawkes draws volumetric atmospheric-entry plasma (shock glow, trail, streamers, sparks and a hot hull) on KSA vessels;
repository-wide docs (build, distribution, CI, releases, commits) are in [../../../docs/](../../../docs/index.md).

## Orientation

* [sky-fawkes overview](overview.md) - What sky-fawkes does, its projects and assemblies, what it ships, where its checks live and how to run them from the repository root, and its in-game test hooks.

## Design

* [Sky Fawkes design](DESIGN.md) - The specification the code follows - what is drawn, frame flow, the entry model, the gas solver and its boxes, runtime, renderer, source map, verification without the game, and what has and has not been run in the game.

## Validation

* [KSA 2026.12.7.6067 compatibility review](ksa-6067-compatibility.md) - What changed in KSA from 5949 to 6067 that touches sky-fawkes (atmosphere moved to Celestial, D32S8 main depth, deferred shading, reflection-probe viewports, the game's new aero voxelizer), how it was fixed, and what was verified offline and in game.
* [Testing sky-fawkes in the game](game-tests.md) - How sky-fawkes is tested in the running game through the repository harness - the working loop, the rules for waiting, timing and measuring, its test vehicles, its bridge commands and its twenty-seven scenarios.
* [Re-entry footage: what the real thing looks like](reference/reentry-footage.md) - Measurements and stills from two recordings of real atmospheric entries - glow timing, debris streaks, colours - that the effect's motion and look are judged against.

## Research

* [GPU-only volumetric re-entry plasma](experiments/gpu-volumetric.md) - The spike that the renderer grew out of - what it proved, what it cost, how it compared with the mesh renderer it replaced, and the pictures of the rewrite's progress.
* [Entry plasma physics: a real-time model](research/entry-physics.md) - When entry plasma appears, how bright it is, its shape and colour for any atmosphere, computed cheaply from gas composition and state.
* [Atmosphere and flight-state data](research/atmosphere-data.md) - Atmosphere and mixture data, per-vehicle flight state and equilibrium gas tables available in KSA for the entry model.
* [KSA aero mesh deep dive](research/aero-mesh.md) - The game's aero mesh from the decompiled source - data, access, threading and frames - as the mesh renderer, since replaced, read it.
* [Rendering research: custom-shader meshes in KSA](research/rendering.md) - KSA render passes, injecting draws, shaders, pipelines, mesh upload and lights, as needed to draw custom-shader meshes in the 3D scene.
* [sky-fawkes mod structure research](research/mod-structure.md) - How purr2d2 is put together, checked against StarMap and the KSA 2026.11.25.5949 snapshot, as the basis for the sky-fawkes scaffold, loader contract, hooks, settings, UI and check tooling.
