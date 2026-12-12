---
type: Mod Overview
title: The Dish overview
description: What the mod does, its source map, how it starts under StarMap, and how to build and check it.
tags: [overview, the-dish]
generated: { by: claude-code, at: 2026-12-11T23:00:00Z }
status: stable
---

# What it does

Two parts: the 64 m CSIRO Parkes telescope at true size, and the same one 2 m wide. The full-size one is
also a craft of its own, with a tank for a tower. The XML alone makes each a working antenna of KSA's comms system;
the code turns them toward their signal and adds a window. Player documentation: [../README.md](../README.md).

# Source map

| Path | What |
|---|---|
| `assets/TheDish.xml` | Both parts, their sub-parts, materials, hulls, tank, antenna, battery, control, lights ([the part](part.md)) |
| `assets/Meshes`, `assets/Textures` | Exported from `art/`; not edited by hand |
| `src/Core/DishPointing.cs` | Direction to azimuth and zenith angle and back, the 60 degree limit |
| `src/Core/DishDrive.cs` | The two motors: top speed, soft start and stop, any time step |
| `src/Core/FlightStow.cs` | When a dish parks itself in flight |
| `src/Core/DishSaveFile.cs` | `the-dish.json` in a game save |
| `src/Game/DishController.cs` | Once a frame: finds the dishes, picks targets, runs the motors; saves and loads |
| `src/Game/Dish.cs` | One dish: its choices, and posing its sub-parts, colliders and bounds |
| `src/Game/FrameHook.cs`, `SaveHooks.cs`, `BuoyancyHook.cs` | The Harmony patches, installed by `src/Patcher.cs` |
| `src/Game/OrbitalParkes.cs` | The flying Parkes (`Vehicles/OrbitalParkes.xml` in the payload, the test craft `parkes-flyer`) opened in the vehicle editor |
| `src/Game/LinkReadout.cs` | The comms numbers the window and the harness show |
| `src/Game/AgentCommands.cs` | The harness's `thedish.*` commands |
| `src/Ui/DishPartMenu.cs` | The controls on the part itself: two postfixes on the part's menu |
| `src/Ui/DishPartRows.cs` | One value column for every row of the dish's own window and menu; other parts keep the game's layout |
| `src/Ui/DishWindow.cs` | The console-style window (`MSC-DSH`, `shared/ConsoleUi`) |
| `src/Mod.cs` | StarMap entry point |
| `tests/TheDish.Tests` | Game-free checks of `src/Core` |
| `tests/game` | Test craft and scenarios ([game tests](game-tests.md)) |
| `tools/` | `check-stage.py` (payload and part), `mass-model.py` (centre of mass, inertia), `make-test-vehicles.py` (the test craft), `fly-to-orbit.py` (an ascent in the running game) |

# Startup

`[StarMapAllModsLoaded]` creates the controller, installs the patches and the window, and adds one entry, **The
Dish**, to StarMap's Mods menu. If a patch target is gone every patch is taken out again, the log says
`the-dish: initialization: ...`, and the part is left as a plain antenna pointing at the zenith (which then floats:
see [buoyancy](part.md#buoyancy)). The two menu
postfixes are optional: without them the Mods window still has the controls. If the frame update ever throws it logs once and stops; `thedish.state` reports it
as `frameError`.

# Build and check

From the repository root, the commands in [../AGENTS.md](../AGENTS.md#checks). The stage is
`artifacts/stage/the-dish/`: `mod.toml`, `LICENSE`, `MeowSci.TheDish.dll` with its `deps.json`, `TheDish.xml`,
`Meshes/` and `Textures/`.
