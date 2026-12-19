---
type: Mod Overview
title: Zoomies overview
description: Standalone rover capability and its public StarMap service.
tags: [overview, zoomies]
status: stable
---

# What it is

Zoomies adds buildable rovers, wheels, hub motors, suspension, native open seats, bodies and designs to the stock game.
The wheel, soil and drive simulation, driving controls, HUD, parking and time compression run on ordinary KSA worlds.
[Moar Lights](../../moar-lights/README.md) and [pre-game](../../pre-game/README.md) are optional companion mods.

# Projects

| Project | Assembly | May reference |
|---|---|---|
| `Zoomies.csproj` (`src/`) | `MeowSci.Zoomies` | Zoomies contracts and rover adapter; owns package and startup |
| `contracts/Zoomies.Contracts.csproj` | `MeowSci.Zoomies.Contracts` | .NET base types; exported by Zoomies for dependent mods |
| `rovers/physics/Zoomies.Rovers.Physics.csproj` | `MeowSci.Zoomies.Rovers.Physics` | .NET base library |
| `rovers/game/Zoomies.Rovers.csproj` | `MeowSci.Zoomies.Rovers` | Contracts, Rovers.Physics, KSA |
| `rovers/lab/RoversLab.csproj` | `rovers-lab` | Rovers.Physics; not shipped |
| `tests/Zoomies.Rovers.Physics.Tests`, `tests/Zoomies.Rovers.Game.Tests` | test programs | physics and adapter respectively |

# Startup

The Zoomies StarMap entry registers `IZoomiesService` before dependent mods initialize. Its public contract provides
rover state, design registration, clock pace and the shared camera layout. `RoverSystem` implements the service and owns
the wheel simulation hooks, driving, setup, content catalogue and saves. The entry installs one clock pacer after the
worker join. Its single Mods menu entry, **Zoomies: Rovers**, opens a seven-section console with driving controls, build guidance and design picker, motor settings, rover status, world settings, physics tuning and miscellaneous global actions. The section rail can be hidden, and the window defaults to Build or Drive for the current context.

The [feature set](features/rovers.md), [system exit](systems/rovers.md), [contracts](contracts.md) and
[known issues](known-issues.md) describe what remains open. `zoomies.state` exposes readiness and clock state in the harness.
