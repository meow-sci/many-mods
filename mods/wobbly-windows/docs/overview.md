---
type: Mod Overview
title: Wobbly Windows overview
description: What Wobbly Windows does, its project map, payload and how to build and check it from the repository root.
tags: [overview, wobbly-windows]
generated: { by: claude-code/opus-5.5, at: 2026-12-06T04:30:00Z }
status: stable
---

# What it does

Floating KSA windows wobble like jelly while dragged and settle on release: a CPU spring simulation deforms
the live ImGui draw geometry before the game's own renderer draws it. Native mouse hitboxes are unchanged.
Design and trade-offs: [Implementation research](implementation-research.md).

# Projects

| Project | Role |
|---|---|
| `WobblyWindows.csproj` | Entry assembly `WobblyWindows`, mod id `wobbly-windows`; sources in `src/` (Core, Rendering, Runtime) |
| `tests/WobblyWindows.Checks.csproj` | Game-free checks: compiles `src/` plus `tests/Checks.cs` into one executable with host DLLs copied |

# Payload

`WobblyWindows.dll`, `WobblyWindows.deps.json`, `mod.toml`, `LICENSE`, `README.md`. Player settings are
written to `settings.json` in the mod folder at runtime.

# Build and check

```sh
dotnet build mods/wobbly-windows/WobblyWindows.slnx -c Release
dotnet run -c Release --no-build --project mods/wobbly-windows/tests/WobblyWindows.Checks.csproj
```

The checks do not launch KSA; in-game acceptance uses the repository's game test harness
([../../../docs/test-harness.md](../../../docs/test-harness.md)) with `mods/wobbly-windows/ksa-agent.json`, the
`wobble.*` bridge commands and the scenarios in `tests/game/scenarios/` ([game-tests.md](game-tests.md)).
