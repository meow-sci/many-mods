---
type: Mod Overview
title: Pre Game overview
description: Launch complex projects, startup and dependency on Zoomies.
tags: [overview, pre-game]
status: stable
---

# What it is

Pre Game supplies a launch complex on Earth, a foundation for future missions, goals and unlocks. The PSSPS site has a
VAB, pad, rollout platform, buildings, walkable routes, dish, Jazzy proving grounds, carts, map HUD and secondary cameras.
It also provides [Quick Vessel Switch](quick-vessel-switch.md). The [native feature exit](systems/launch-complex.md) describes
how to hand over when the game catches up.

Its display name is **Pre Game** in the Borea listing, release title and `mod.toml`. The installed package id is
`pre-game`. KSA and StarMap use that folder/manifest id for loading, and KSA's native mod settings and confirmation popup
also show the id. The Launch Complex and Quick Vessel Switch actions retain their familiar names.

# Projects

| Project | Assembly | May reference |
|---|---|---|
| `PreGame.csproj` (`src/`) | `MeowSci.PreGame` | pre-game contracts and complex; imports the Zoomies provider contract |
| `contracts/PreGame.Contracts.csproj` | `MeowSci.PreGame.Contracts` | .NET base types |
| `complex/core/PreGame.Complex.Core.csproj` | `MeowSci.PreGame.Complex.Core` | .NET base library |
| `complex/game/PreGame.Complex.csproj` | `MeowSci.PreGame.Complex` | local contract, core, KSA and imported Zoomies contract |
| `tests/PreGame.Complex.Core.Tests` | test program | Complex.Core |
| `tests/PreGame.Architecture.Tests` | test program | reads project files and built assemblies |

# Startup and interoperability

Install and enable Zoomies with StarMap as a required dependency. pre-game resolves the exported `IZoomiesService`, registers
its own Vehicles folder with the provider's design catalogue and starts the complex against its rover, design, clock and camera
contracts. The provider owns rover physics, pause holds, camera placement, ready-made rover designs and rover saves. The complex
owns the launch site, carts and their designs, site menus, lighting and its own save section. The hard dependency is declared in
`mod.toml`; the StarMap contract assembly is shipped only by Zoomies.

`pregame.state` reports complex readiness, problems and the provider connection. The [contracts](contracts.md),
[test guide](game-tests.md), [feature set](features/launch-complex.md) and [known issues](known-issues.md) describe how the systems
meet and how to verify the integrated installation.
