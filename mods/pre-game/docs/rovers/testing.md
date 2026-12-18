---
type: Guide
title: Testing the rovers
description: Headless checks, the rovers-lab tool for quick tuning with plots, benchmarks, and how the game scenarios are scripted.
tags: [rovers, testing, harness, benchmark]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

# Order

1. `dotnet run -c Release --project mods/pre-game/tests/PreGame.Rovers.Physics.Tests`. The 200-rock reference
   sweep alone took 12 to 14 minutes in recent runs. It reports only after all five wheel types have finished.
   Add a name to run only matching checks. Faults we know and have not fixed are listed in `KnownFaults` in
   its `Program.cs`: their checks keep their limits, run and report, and fail if the value gets worse or the fault is gone.
   The game-free parts of the adapter (height cache, nearest obstacles) have their own: `dotnet run -c Release --project mods/pre-game/tests/PreGame.Rovers.Game.Tests`.
2. `rovers-lab` for anything that needs looking at.
3. The game, scripted.

# rovers-lab

`dotnet run -c Release --project mods/pre-game/rovers/lab -- <command>`:

| Command | Gives |
|---|---|
| `wheel <wheel> <soil> [--load N] [--out dir]` | standing sinkage, towed resistance, then drawbar pull, torque, sinkage, contact length and mean pressure against slip from -30 % to 90 %, as CSV on the console and one SVG in `rovers-lab-out/` or `--out` |
| `drive <course or file or all> [--rover name] [--out dir]` | drives each ready-made rover (or one) over a course, writes a compact trace CSV and an SVG with a top and a side view per run, and prints a one-line verdict (`pass`, `stuck`, `rolled`, `failed`) with distance, time, entry and top speed, worst tilt and slip, time in the air, energy and solver time per step; exits 1 when a verdict differs from the course file's |
| `bench [--filter x]` | solver time per step for the ready-made rovers over `rocks-small`, best of three, and the bytes the solver allocates per step (0 as built) |
| `sweep <course> --param section.part.key=a..b:n [--rover name]` | one verdict line per value of one number in `rover-parts.json` (for example `motors.PreGame_Rover_MotorS.stallTorque=6..12:4`), for tuning |
| `slip [--rover name] [--fast]` | per rover, soil and traction limit on or off: pulling away from rest with W's (or Shift+W's) ramp, seconds over 50 % slip and the speed after 8 s |

The lab reads `rovers/game/Content/rover-parts.json`, which `tools/check-parts.py --write-json` writes from the part XML, so what is tuned is what ships; a tuned number goes back into the XML.

Courses are short JSON files in `rovers/lab/Courses` (terrain `flat`, `slope`, `ridge`, `bumps` or `crater`, seeded
rocks, entry speed, run-up and finish distances, inputs by distance, `expect`: the verdict for each ready-made rover, and
`why`: the physical reason for each verdict other than `pass`, with the numbers, which the checks require; `holdLine`:
false to drive without the driver's steering; `setSpeed`: true to drive at a set speed, the course speed, instead of by
throttle).
`level`, `slope15`, `slope25`, `slope45` (past what any soil holds: every rover stuck), `rocks-small`, `rocks-big`,
`ridge-jump`, `bumps-fast`, `crater-rim` and `ridge-sharp` (driven stupidly) are the suite. The rover enters at the course speed, capped at 0.9 of its top speed, with every aid on.
The driver holds the course line (north 0, heading east) as a person would: it steers toward a point 3 m down the line,
full steer for 20 degrees off, on top of any steer the inputs set (not while spinning on the spot). Stuck means under
0.25 m forward in 5 s, or the finish not reached in four times the time the course takes at its pace; off course means
more than 3 m from the line or heading more than 60 degrees off it; rolled means tilted past 75 degrees. All of it runs headless in a few seconds (`CourseTests`).

# In the game

Own harness folder in this worktree, instance `pre-game`. One launch, then whole scenarios:
`ksa-agent --mod pre-game --instance pre-game run <scenario>`; pictures only through `shots <list> --sheet`.
New parts or craft need a relaunch; code needs `stop`, then `launch --build` (without `--build` the test
game keeps the copy of the mod it has, and the run says nothing about the change). Commands and scenarios: [game tests](../game-tests.md).

`rover.course {"name": ...}` runs a whole drive inside the game (inputs by time or distance) and returns the trace as one result, so
a test costs one call. `rover.state` reports readiness, patches and faults.
