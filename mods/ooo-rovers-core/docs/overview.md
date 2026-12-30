---
type: Mod Overview
title: Out of Options Rovers (Core) overview
description: Standalone rover capability and its public StarMap service.
tags: [overview, ooo-rovers-core]
status: stable
---

# What it is

The core adds the runtime capability for ground vehicles to the stock game. Install the separate [Out of Alignment Rovers](../../ooo-rovers/README.md) asset pack for the official wheels, motors, suspension, seats, bodies, cart gear and ready-made craft. Other asset-only packs can independently supply any compatible parts and ready-made craft.
The wheel, soil and drive simulation, driving controls, HUD, parking and time compression run on ordinary KSA worlds.
[Out of Power Systems](../../ooo-electrics/README.md) and [ooo-launch-complex](../../ooo-launch-complex/README.md) are optional companion mods.

# Projects

| Project | Assembly | May reference |
|---|---|---|
| `OutOfOptions.csproj` (`src/`) | `MeowSci.OutOfOptions` | OutOfOptions contracts and rover adapter; owns package and startup |
| `contracts/OutOfOptions.Contracts.csproj` | `MeowSci.OutOfOptions.Contracts` | .NET base types; exported by OutOfOptions for dependent mods |
| `rovers/physics/OutOfOptions.Rovers.Physics.csproj` | `MeowSci.OutOfOptions.Rovers.Physics` | .NET base library |
| `rovers/game/OutOfOptions.Rovers.csproj` | `MeowSci.OutOfOptions.Rovers` | Contracts, Rovers.Physics, KSA |
| `rovers/lab/RoversLab.csproj` | `rovers-lab` | Rovers.Physics; not shipped |
| `tests/OutOfOptions.Rovers.Physics.Tests`, `tests/OutOfOptions.Rovers.Game.Tests` | test programs | physics and adapter respectively |

# Startup

The OutOfOptions StarMap entry registers `IOutOfOptionsService` before dependent mods initialize. Its public contract provides
rover state, native design catalogue, optional programmatic design registration, clock pace and the shared camera layout. `RoverSystem` implements the service and owns
the wheel simulation hooks, driving, setup, content catalogue and saves. The entry installs one clock pacer after the
worker join. Its single Mods menu entry, **Out of Alignment Rovers**, opens a nine-section console with driving controls, build guidance and assembly checks, motor settings, rover status, world settings, physics tuning, visual effects, sound and miscellaneous global actions. The core registers [compatible templates](contracts.md#asset-only-prebuilt-rovers) for **File > Launch Existing Vehicle** before KSA scans the instance. The section rail can be hidden, and the window defaults to Build or Drive for the current context.

The [feature set](features/rovers.md), [system exit](systems/rovers.md), [contracts](contracts.md) and
[known issues](known-issues.md) describe what remains open. `ooo-rovers-core.state` exposes readiness and clock state in the harness.

## Track ownership

Rovers Core uses the [private SurfaceMarks project](../../../libs/SurfaceMarks/README.md) for contact ownership and deterministic variation. A vessel with any OutOfOptionsWheel component belongs to the wheel system, including when inverted. Wheel slip, tread rendering and track persistence stay here. No other terrain mod is required.
