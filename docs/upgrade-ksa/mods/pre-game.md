---
type: Touchpoint Map
title: pre-game game touchpoints
description: pre-game holds the game's clock below the chosen time compression through one postfix on Universe.ApplyVehicleSolvers and Universe.LimitNextStep, and starts its systems from StarMap; the riskiest seam is the step limit, which fails silently if the game stops honouring it.
tags: [ksa, upgrade, pre-game, vehicles, physics, lifecycle]
resource: ../../../mods/pre-game/
verified_build: 2026.12.7.6067
verified_how: [compile, host-checks, in-game]
generated: { by: claude-code, at: 2026-12-15T23:45:00Z }
status: draft
---

# Summary

pre-game (`MeowSci.PreGame` and its system assemblies) starts its systems from StarMap and puts one limit into the game:
while a system holds the clock, the next simulation step ends no later than the real frame time times the held pace. The
player's chosen time compression is never set or refused. The rovers system does nothing in the game yet.

Failure modes: if `ApplyVehicleSolvers` is gone the pace patch is not installed, startup logs
`pre-game: clock pace not installed, the clock runs free: ...` and `pregame.state` shows `clock.pacer: false`; the
systems still start. Riskiest seam: `Universe.LimitNextStep`. If `GetJobSimStep` stops honouring `_stepLimitTime`, or
`ApplyVehicleSolvers` moves after `GetJobSimStep` in `Program.PrepareFrame`, nothing fails, but holds stop slowing the
clock (the smoke scenario's 5x hold then measures 100x).

# Fast path

```sh
# from the repository root
dotnet build mods/pre-game/PreGame.slnx -c Release
dotnet run -c Release --no-build --project mods/pre-game/tests/PreGame.Architecture.Tests
python3 mods/pre-game/tools/check-stage.py artifacts/stage/pre-game

P=../ksa-game-assemblies_prev/current/decomp/KSA; N=../ksa-game-assemblies/current/decomp/KSA
for f in Universe Program; do cmp -s $P/$f.cs $N/$f.cs || echo "changed $f"; done
rg -n -A6 'void LimitNextStep|SimStep GetJobSimStep' $N/Universe.cs   # the limit still ends the step
rg -n '_stepLimitTime = ' $N/Universe.cs                               # still cleared in ApplyVehicleSolvers only
rg -n 'ApplyVehicleSolvers\(\)|GetJobSimStep\(' $N/Program.cs          # apply still before the next step is chosen
# Signs that the game has its own rovers (docs/systems/rovers.md): any hit means read that page
rg -ln 'class (Wheel|Suspension|RoverController)' $N; rg -n '<Wheel' ../ksa-game-assemblies/current/Content/Core

dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game launch --build
dotnet harness/artifacts/bin/ksa-agent.dll --mod pre-game --instance pre-game run smoke
```

# Touchpoints

Paths in *Mod code* are relative to `mods/pre-game/`; *Look in* is under `ksa-game-assemblies/current/`.

## Vehicle solvers and workers

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/ClockPacer.cs` | `Universe.ApplyVehicleSolvers()` (clears `_stepLimitTime`; runs before `GetJobSimStep` in `Program.PrepareFrame`), postfix at `Priority.Last` so systems' own postfixes set their holds first | harmony-postfix | `decomp/KSA/Universe.cs`, `Program.cs` (`PrepareFrame`) | patch-install; silent-inert if the order in the frame moves | high |
| `src/ClockPacer.cs` | `Universe.LimitNextStep(UniverseTime)` with `GetElapsedTime() + seconds`; honoured by `GetJobSimStep` only when the limit lies after the last step's end | typed-call | `decomp/KSA/Universe.cs`, `UniverseTime.cs` | compile; silent-inert (holds no longer slow the clock) | high |
| `src/ClockPacer.cs` | `Universe.CurrentSystem` (no limit without one: only then is it cleared), `GetElapsedSeconds` | typed-call | `decomp/KSA/Universe.cs` | compile | low |
| `src/AgentCommands.cs` | `Universe.GetSimulationSpeed()` (the chosen speed, for the harness only) | typed-call | `decomp/KSA/Universe.cs` | compile | low |

## Game windows and menus, profiler, lifecycle

| Mod code | Game target | Kind | Look in (decomp / Content) | Breaks how | Risk |
|---|---|---|---|---|---|
| `src/Mod.cs` | StarMap `[StarMapMod]`, `[StarMapAllModsLoaded]`, `[StarMapUnload]` | lifecycle | StarMap.API | silent-inert (nothing starts) | low |

# Watch signals

Changelog words: time warp, simulation speed, step, sim step, solver, physics rate, frame pacing, on rails; and for the
rovers' exit: wheel, rover, suspension, ground vehicle, motor. Files: `Universe.cs`, `Program.cs`.

# In-game acceptance

* `smoke`: every system `Running`; the chosen 100x runs at about 100x with no hold, about 5x with a 5x hold while the
  chosen speed stays 100x, and back at about 100x after letting go.

# Upgrade history

* **2026.12.7.6067**: written for this build; `smoke` run in game.
