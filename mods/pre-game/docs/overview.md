---
type: Mod Overview
title: pre-game overview
description: What the pre-game mod is for, its projects and their allowed references, its systems and how it starts.
tags: [overview, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: draft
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
| `tests/PreGame.Rovers.Physics.Tests` | test program | Rovers.Physics |
| `tests/PreGame.Architecture.Tests` | test program | reads project files and built assemblies |

# Systems

| System | State | Page |
|---|---|---|
| Rovers | first version in development | [systems/rovers.md](systems/rovers.md) |

# Startup

`Mod` (StarMap entry) creates a `SystemHost`, registers each system and starts them one by one. A system that fails to
start is rolled back, logged and left `Unavailable`; the others continue.
