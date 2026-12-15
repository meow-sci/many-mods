---
type: Test Guide
title: Testing pre-game in the game
description: The harness layer, the pregame.* bridge commands and what each scenario proves.
tags: [testing, harness, pre-game]
generated: { by: claude-code, at: 2026-12-15T23:45:00Z }
status: draft
---

How the harness works: [docs/test-harness.md](../../../docs/test-harness.md). This mod's layer is
[../ksa-agent.json](../ksa-agent.json). Give pre-game its own instance so it does not unload another mod's game.

```sh
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game launch --build
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run smoke
```

# Bridge commands

| Command | What it does |
|---|---|
| `pregame.state` | Startup, each system's state and problem (`systems.<id>`, `problems.<id>`), whether `IClockPace` is offered, and the clock: the pace patch, the pace held and why, the last step limit, the chosen speed and the measured pace (game seconds per real second over the last half second; measured only once a `pregame.*` command has been called, so null in the first reply) |
| `pregame.clock` | Holds the clock at `pace` as a system would; without `pace` lets it go |

# Scenarios

| Scenario | Proves |
|---|---|
| `smoke` | The mod loads, every system runs (`rovers: Running`), the pace patch is in and time compression is free: with no hold the clock runs at the chosen 100x; held at 5x only the pace drops (measured 5x, chosen still 100x); let go, it returns to 100x by itself |
