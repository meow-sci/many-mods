---
type: Guide
title: Testing the rovers
description: Headless checks, the rovers-lab tool for quick tuning with plots, benchmarks, and how the game scenarios are scripted.
tags: [rovers, testing, harness, benchmark]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: draft
---

# Order

1. `dotnet run -c Release --project mods/pre-game/tests/PreGame.Rovers.Physics.Tests` (seconds). Add a name to run only matching checks.
   The game-free parts of the adapter (height cache, nearest obstacles) have their own: `dotnet run -c Release --project mods/pre-game/tests/PreGame.Rovers.Game.Tests`.
2. `rovers-lab` for anything that needs looking at.
3. The game, scripted.

# rovers-lab

`dotnet run -c Release --project mods/pre-game/rovers/lab -- <command>`:

| Command | Gives |
|---|---|
| `wheel <wheel> <soil> [--load N] [--out dir]` | standing sinkage, towed resistance, then drawbar pull, torque, sinkage, contact length and mean pressure against slip from -30 % to 90 %, as CSV on the console and one SVG in `rovers-lab-out/` or `--out` |
| `drive <scenario.json> [--out dir]` | runs a ready-made rover over a course (slope, steps, rocks, bumps, jump), writes a trace CSV, an SVG side view with the wheel paths and a one-line verdict |
| `bench [--filter x]` | time and allocation per step for the ready-made rovers |
| `sweep <scenario.json> --param path=a..b:n` | one verdict per value, for tuning |

The lab reads the shipped `rover-parts.json`, so what is tuned is what ships.

# In the game

Own harness folder in this worktree, instance `pre-game`. One launch, then whole scenarios:
`ksa-agent --mod pre-game --instance pre-game run <scenario>`; pictures only through `shots <list> --sheet`.
New parts or craft need a relaunch; code needs stop, deploy, launch. Commands and scenarios: [game tests](../game-tests.md).

`rover.course {"name": ...}` runs a whole drive inside the game (inputs by time or distance) and returns the trace as one result, so
a test costs one call. `rover.state` reports readiness, patches and faults.
