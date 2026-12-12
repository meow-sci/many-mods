---
type: Mod Overview
title: "Purr2D2 overview"
description: "Entry point for Purr2D2: what the mod does, its projects and source map, its payload, and where its checks and harness hooks live."
tags: [overview, orientation, purr2d2]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
---

# What it does

Purr2D2 is a Star Wars themed KSA mod. EVA kittens carry a BFL9K energy blade (Light or Dark style, per-kitten
colour, length and deployment) with spatial audio and world lighting. They can swing it to slice vessels,
trees and rocks into real native fragments, use "the Furce" to grab, throw and break up vessels, do
somersaults and wear optional cloth capes. Per-kitten choices save alongside native saves. The mod starts
disabled each session and is enabled from **Mods > purr2d2** in the game's menu bar (StarMap's Mods menu). Player-facing summary:
[README](../README.md).

# Projects

| Project | Role |
|---|---|
| `Purr2D2.csproj` | Entry mod (`IsKsaMod`, ModId `purr2d2`, assembly `Purr2D2`). Compiles `src/**` plus `shared/RuntimeBootstrap` |
| `tests/cached-ribbon`, `tests/slice-diagnostics`, `tests/slice-replay-capture`, `tests/vessel-intents` | Small game-free check executables, built by `Purr2D2.slnx` |
| `tools/SliceReplay` | Replays copied slice-detection meshes offline |
| (generated) `artifacts/checks/*` | Throwaway check harnesses written by `tools/*.py`; not in any solution |

No owned library DLLs: the payload has exactly one assembly.

# Source map

| Folder | Owns |
|---|---|
| `src/Mod.cs` | StarMap entry: content hook in BeforeMain, runtime start in AllModsLoaded |
| `src/Runtime/` | `SaberRuntime` partials: lifecycle, settled-update seam, overlay UI, input routing |
| `src/Core/` | Game-free state machines, settings, limits, drag gestures and layout math |
| `src/Pose/` | Arm pose overlay, emitter frame, kitten visual scale |
| `src/Rendering/` | Hilt, HDR blade, lights, sparks, water, fragment GLB export, clutter tint |
| `src/Audio/` | Saber, breakup and tree-fire audio |
| `src/Cutting/`, `src/Slicing/` | Target selection, plane clipping, native replacement transaction, detectors and queues |
| `src/Force/` | Furce capture, follow, throw and breakup |
| `src/Capes/` | Cape cloth controllers and scheduling |
| `src/Persistence/` | `purr2d2.json` save sidecar and restore |

The [implementation map](IMPLEMENTATION_PLAN.md) describes the slice transaction step by step.

# Payload

`Purr2D2.dll`, `Purr2D2.deps.json`, `mod.toml`, `LICENSE` and `Assets/` (`purr2d2.xml`, `Sounds.xml`,
`PracticeTargets.xml`, `Capes.xml`, `Models/`, `Textures/`, `Audio/`, `Shaders/`). At runtime the mod writes
`settings.json` and `Generated/` inside its installed folder and `purr2d2.json` beside each native save.
Asset sources and generators: `art/`, `tools/create_*.py`, `tools/generate_*.py` (run by hand, not part of
the build).

# Checks

All checks run from the repository root; see [Purr2D2 checks and release specifics](releases.md). The
main entry is `python3 mods/purr2d2/tools/validate.py --run-tests --stage artifacts/stage/purr2d2` after a
Release build of `mods/purr2d2/Purr2D2.slnx`. Test sources are in `tests/`; the Python tools link them with
the production files they exercise.

# In-game harness

`ksa-agent.json` in the mod folder registers Purr2D2 with the shared harness
(`ksa-agent --mod purr2d2 launch --build`, then `ksa-agent --mod purr2d2 run smoke`). Its scenarios in
`tests/game/scenarios/` cover the following:
- readiness;
- a stock-part slice with the aero voxelizer;
- a swung cut from a blade contact;
- a tree slice in the main and a secondary view;
- arena growth;
- save and reload;
- the settings windows;
- the rows in the game's profiler, around a cut.

They use the `purr2d2.*` bridge commands in `src/Runtime/AgentCommands.cs` and `SaberRuntime.Agent.cs`, which are
compiled in from `harness/sdk/AgentHooks.props` and ship no harness assembly. See
[Testing Purr2D2 in the game](game-tests.md). Other native acceptance is still manual, recorded in
[Acceptance record](ACCEPTANCE.md).
