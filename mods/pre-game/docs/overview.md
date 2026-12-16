---
type: Mod Overview
title: pre-game overview
description: What the pre-game mod is for, its projects and their allowed references, its systems and how it starts.
tags: [overview, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

# What it is

pre-game will add missions, goals and unlocks to KSA. The game still lacks things those need, so the mod also supplies
them for as long as it must. Each is a **system** that can be taken out again (constitution in [AGENTS.md](../AGENTS.md)).

# Projects

| Project | Assembly | May reference |
|---|---|---|
| `PreGame.csproj` (`src/`) | `MeowSci.PreGame` | everything below; owns the payload, startup, the Mods menu entry |
| `contracts/PreGame.Contracts.csproj` | `MeowSci.PreGame.Contracts` | nothing of ours; no game types beyond a vehicle's id |
| `rovers/physics/PreGame.Rovers.Physics.csproj` | `MeowSci.PreGame.Rovers.Physics` | only the .NET base library |
| `rovers/game/PreGame.Rovers.csproj` | `MeowSci.PreGame.Rovers` | Contracts, Rovers.Physics, the game |
| `rovers/lab/RoversLab.csproj` | `rovers-lab` (not shipped) | Rovers.Physics |
| `complex/core/PreGame.Complex.Core.csproj` | `MeowSci.PreGame.Complex.Core` | only the .NET base library |
| `complex/game/PreGame.Complex.csproj` | `MeowSci.PreGame.Complex` | Contracts, Complex.Core, the game |
| `tests/PreGame.Complex.Core.Tests` | test program | Complex.Core |
| `tests/PreGame.Rovers.Physics.Tests` | test program | Rovers.Physics |
| `tests/PreGame.Rovers.Game.Tests` | test program | Rovers (HUD, window, settings, set speed, part loss; no running game) |
| `tests/PreGame.Architecture.Tests` | test program | reads project files and built assemblies |

# Systems

| System | State (2026-12-16) | Must do | Open | How to remove it |
|---|---|---|---|---|
| Rovers | first version works; dust, tracks and the final art pass are left | [features](features/rovers.md) | [known issues](rovers/known-issues.md) | [stopgap](systems/rovers.md) |
| Launch complex | first version works, art pass done once | [features](features/launch-complex.md) | [known issues](complex/known-issues.md) | [stopgap](systems/launch-complex.md) |

# Startup

`Mod` (StarMap entry) creates a `SystemHost`, registers each system and starts them one by one. A system that fails to
start is rolled back, logged and reported `Unavailable` with a one-line problem by the host (`StateOf`, `ProblemOf`),
whatever the system says itself; the others continue.

Before the systems it makes the `ContractRegistry` and the `ClockPace` (offered as `IClockPace`) and installs `ClockPacer`,
one postfix on `Universe.ApplyVehicleSolvers` that ends the next step early only while someone holds the clock
([integration](rovers/integration.md), "Parking and time compression"). If that patch fails the clock simply stays free.
Each system's own patches belong to the system. `pregame.state` reports all of it to the harness
([game tests](game-tests.md)).
