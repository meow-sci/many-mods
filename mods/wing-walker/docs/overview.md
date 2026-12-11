---
type: Mod Overview
title: Wing Walker overview
description: What Wing Walker does, its project map, payload, how it starts up under StarMap, and how to build and check it from the repository root.
tags: [overview, wing-walker]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What it does

Adds two native surface-mounted crew parts, **External Seat** (a weathered rainbow beach chair) and **Standing
Mount** (leather boot straps). Kittens are assigned with KSA's own crew controls or board in flight; KSA saves
everything (part, seat, crew, life support). Player documentation: [../README.md](../README.md); patch details:
[../lib/README.md](../lib/README.md).

Until the move into many-mods it was a submod of unscience. It is now a standalone mod (mod id `wing-walker`,
release major `1`); the part IDs keep their historical `Unscience_WingWalker_*` names so existing craft load.

# Projects

| Project | Role |
|---|---|
| `WingWalker.csproj` | Entry assembly `MeowSci.WingWalker` (`src/Mod.cs`, `src/Patcher.cs`, `src/Ui/InfoWindow.cs`, and `src/Game/AgentCommands.cs`: the `wingwalker.*` harness commands, compiled in through `harness/sdk/AgentHooks.props`); owns the payload (`IsKsaMod`) |
| `lib/WingWalker.Lib.csproj` | `MeowSci.WingWalkerLib.dll`: the Harmony patches (`WingWalkerPatches*.cs`), `ExternalCrewParts`, the info window's content and footer (`WingWalkerSubmod`, drawn with the game's `ConsoleStyle`/`ConsoleWidgets`), the counters the harness reads (`WingWalkerStats`); also compiles `ISubmod` and `HotkeyGuard` from the repository's `shared/KsaAbstractions/` |
| `tests/WingWalker.Tests` | Game-free Harmony fixture against KSA stubs (links the lib sources); runs in CI |
| `tests/WingWalker.NativeTests` | Loads the real `KSA.dll` and checks `WingWalker.xml` with the native content pipeline; local only (needs game-shipped dependencies, see its README) |
| `assets/` | `WingWalker.xml`, `Meshes/`, `Textures/` (shipped) and `Art/` (Blender sources and scripts, not shipped) |
| `tools/` | `check-stage.py` (payload inventory), `check-chair-assets.py` + `glb_helpers.py` (art budgets) |

# Startup (StarMap 0.5+)

`Mod` is constructed by StarMap with `IModMenuService` injected. `[StarMapAllModsLoaded]` initializes the panel,
applies `HotkeyGuard` and `WingWalkerPatches` under the Harmony id `MeowSci.WingWalker` (a failure rolls back and
is logged) and adds the **Mods > Wing Walker: Info** item. `[StarMapBeforeGui]` ticks the submod,
`[StarMapAfterGui]` draws the info window when open, `[StarMapUnload]` removes the menu item and every patch.
This replaces unscience's registration (toolbox section on F11, patch group "wing-walker").

# Payload

`artifacts/stage/wing-walker/`: `mod.toml` (`assets = [ "WingWalker.xml" ]`), `LICENSE`, `MeowSci.WingWalker.dll`
and `.deps.json`, `MeowSci.WingWalkerLib.dll`, `WingWalker.xml`, `Meshes/WingWalker_{BeachChair,StandingMount}.glb`,
six `Textures/WingWalker_*.png`.

# Build and check

From the repository root:

```sh
dotnet build mods/wing-walker/WingWalker.slnx -c Release
dotnet run -c Release --no-build --project mods/wing-walker/tests/WingWalker.Tests/WingWalker.Tests.csproj
python3 mods/wing-walker/tools/check-stage.py artifacts/stage/wing-walker
```

CI runs the same (`.github/workflows/wing-walker.yml`). In-game acceptance uses the repository's harness
([../../../docs/test-harness.md](../../../docs/test-harness.md)) with `mods/wing-walker/ksa-agent.json`: the
scenarios, test designs and `wingwalker.*` commands are in [game-tests.md](game-tests.md).
