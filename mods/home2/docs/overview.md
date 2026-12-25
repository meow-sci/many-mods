---
type: Mod Overview
title: HOME2 overview
description: What the mod does, its source map, how it starts under StarMap, and how to build and check it.
tags: [overview, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

# What it does

One part, a drum with a floor radius of 224 m, that turns at 2 rpm in orbit. The XML alone gives a drum that spins and carries
what touches it, in the game's own physics. The code adds what the game lacks for it: things at rest in the drum stay
at rest under time warp ([physics](physics.md)), counterweights keep it balanced, kittens can walk on its floor, a window puts the drum into orbit and things into
the drum ([window](window.md)), balls and a pop-up show the physics, [sleds and elevators](docking-end.md) serve both ends, a light bar gives the drum [a day of its own](lights.md), and
[searchlights](searchlights.md) light what is picked. Player documentation: [../README.md](../README.md).

# Source map

| Path | What |
|---|---|
| `assets/home2-dims.json` | The dimensions, mass and inertia: read by the code and by every tool |
| `assets/home2-spawn.json` | What can be put into the drum, and where |
| `assets/Home2.xml` | The drum part: colliders, mass, lights, connectors, partly generated ([art](art.md)) |
| `assets/Home2Balls.xml` | The eight balls |
| `assets/Home2Shaders.xml`, `assets/Shaders/` | The shaders of the [searchlights'](searchlights.md#the-beam) beams |
| `src/Mod.cs` | StarMap entry point |
| `src/Math/` | Game-free: dimensions, drum frame, rest test, wall distance, the camera's ground, safe heights, turning a heavy body, counterweights, spin plan, pop-up flight, what a landing breaks, rolling, spawn list, who gets which searchlight, the sleds' ways, day and night |
| `src/Game/ParkPatches.cs`, `ParkRegistry.cs`, `AnalyticWrite.cs` | Parking and the true wall distance, on the solver's thread |
| `src/Game/HeavyInertia.cs` | The inverse inertia the game loses for a body this heavy |
| `src/Game/WakePatch.cs` | Lets a parked body go when a mod takes it off rails |
| `src/Game/KittenPatches.cs`, `CameraPatch.cs` | Walking on the floor, and a camera whose up is the drum's and that stays on the floor |
| `src/Game/DrumIndex.cs` | Which vehicles hold a drum, and where in them it sits |
| `src/Game/SimPoint.cs` | The queue for everything that creates or changes a vehicle |
| `src/Game/DrumSpawner.cs`, `InsideSpawner.cs`, `Designs.cs` | The drum into orbit without the editor; kittens and craft into the drum |
| `src/Game/BalanceControl.cs` | Slides the [counterweights](physics.md#counterweights) and writes the drum's mass |
| `src/Game/SpinControl.cs`, `Docking.cs` | Changing the spin; what happens at the ports |
| `src/Game/AttitudeControl.cs`, `src/Math/AxisSteer.cs` | [Pointing the axis](physics.md#pointing-the-axis) by the drum's flight computer |
| `src/Math/WobbleDamper.cs`, `src/Game/SwayMeter.cs` | Taking a [wobble](physics.md#wobble) out with the weights, and measuring one |
| `src/Game/SledControl.cs`, `ElevatorControl.cs`, `CabinBodies.cs` | The [docking ends](docking-end.md): sleds and turntable, cabins and where they go, their bodies in the contact solver |
| `src/Math/Disco.cs`, `src/Game/DiscoShow.cs` | The searchlights' [disco](searchlights.md#disco) |
| `src/Game/Daylight.cs`, `Fittings.cs` | The [light bar's light](lights.md), and everything on the drum that is moved for the eye: turntable, cabins, lamp heads, road lights, red lamps |
| `src/Game/PopUps.cs`, `PathLines.cs`, `BallRolling.cs`, `BallStrength.cs` | Throwing things off the floor, their drawn paths, and what makes the balls roll out and survive |
| `src/Game/Spotlights.cs`, `SpotlightBeams.cs` | The [searchlights](searchlights.md): their light, and the beam drawn in the dust |
| `src/Math/EditorSpace.cs`, `src/Game/EditorRoom.cs` | The [vehicle editor's room](editor.md), large enough for the drum |
| `src/Game/Readout.cs`, `WarpMeter.cs`, `Hits.cs` | Measuring: a body in the drum's frame, the time warp reached, how often each patch ran |
| `src/Ui/` | The window, its status snapshot, its actions and its test command |
| `src/AgentCommands*.cs` | The harness's `home2.*` commands |
| `tests/Home2.Math.Tests` | Game-free checks of `src/Math` |
| `tests/game` | Craft, scenarios and `run-all.py`, which runs them all ([game tests](game-tests.md)); the drum's design file is also the one the mod ships |
| `tools/`, `art/` | Generators for the part, the model and the textures |

# Startup

`[StarMapAllModsLoaded]` reads the two JSON files, installs every Harmony patch and adds one entry, **HOME2**, to StarMap's Mods
menu. If a file is wrong or a patch target is gone, all patches are taken out again, the log says `home2: initialization: ...`
and `home2.state` has it as `startupError`. The drum is then a spinning drum under the game's own physics.

# Build and check

From the repository root, the commands in [../AGENTS.md](../AGENTS.md#checks). The stage is `artifacts/stage/home2/`: `mod.toml`,
`LICENSE`, `MeowSci.Home2.dll` with its `deps.json`, the three asset XML files, the two JSON files, `Meshes/`, `Shaders/`, `Textures/` and
`Vehicles/` with the drum and the visiting ship.
