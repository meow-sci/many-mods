---
type: Mod Overview
title: One Way Works Spaceport overview
description: Launch complex projects, startup and dependency on OutOfOptions.
tags: [overview, ooo-launch-complex]
status: stable
---

# What it is

One Way Works Spaceport (OWW) provides a launch complex on Earth, a foundation for future missions, goals and unlocks. The site has a
VAB, pad, rollout platform, buildings, walkable routes, dish, Jazzy proving grounds, carts, map HUD and secondary cameras.
It also provides [Quick Vessel Switch](quick-vessel-switch.md). The [native feature exit](systems/launch-complex.md) describes
how to hand over when the game catches up.

Its official display name is **One Way Works Spaceport** in the Borea listing, release title and `mod.toml`. The installed package id is
`ooo-launch-complex`. KSA and StarMap use that folder/manifest id for loading, and KSA's native mod settings and confirmation popup
also show the id. The Mods menu contains the One Way Works Spaceport action, which opens or closes the HUD. Quick Vessel Switch is integrated into that HUD. The site UI uses OWW and displays the platform pad as OWW LC-1. The game’s native landmark keys remain unchanged. The [facility signs](complex/design.md#facility-signs) describe the approved spaceport artwork and the current render approval status.

# Projects

| Project | Assembly | May reference |
|---|---|---|
| `OutOfOptions.LaunchComplex.csproj` (`src/`) | `MeowSci.OutOfOptions.LaunchComplex` | ooo-launch-complex contracts and complex; imports the OutOfOptions provider contract |
| `contracts/OutOfOptions.LaunchComplex.Contracts.csproj` | `MeowSci.OutOfOptions.LaunchComplex.Contracts` | .NET base types |
| `complex/core/OutOfOptions.LaunchComplex.Complex.Core.csproj` | `MeowSci.OutOfOptions.LaunchComplex.Complex.Core` | .NET base library |
| `complex/game/OutOfOptions.LaunchComplex.Complex.csproj` | `MeowSci.OutOfOptions.LaunchComplex.Complex` | local contract, core, KSA and imported OutOfOptions contract |
| `tests/OutOfOptions.LaunchComplex.Complex.Core.Tests` | test program | Complex.Core |
| `tests/OutOfOptions.LaunchComplex.Architecture.Tests` | test program | reads project files and built assemblies |

# Startup and interoperability

Install and enable `ooo-rovers-core`, `ooo-rovers` and StarMap. The launch complex resolves the core's exported `IOutOfOptionsService` and starts against its rover, design, clock and camera contracts. Its three cart designs are declared through the native `OutOfOptionsPrebuilt` asset XML; the official rover asset pack provides the shared cart running gear and displayed rover models. The provider owns rover physics, pause holds, camera placement, ready-made rover designs and rover saves. The complex
owns the launch site, carts and their designs, site menus, lighting and its own save section. The StarMap core dependency is declared in `mod.toml`; the core is the sole owner of its contract assembly. Startup also requires the enabled official asset pack.

`ooo-launch-complex.state` reports complex readiness, problems and the provider connection. The [contracts](contracts.md),
[test guide](game-tests.md), [feature set](features/launch-complex.md) and [known issues](known-issues.md) describe how the systems
meet and how to verify the integrated installation.
