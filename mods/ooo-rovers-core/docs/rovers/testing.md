---
type: Guide
title: Testing the rovers
description: Headless checks, the rovers-lab tool for quick tuning with plots, benchmarks, and how the game scenarios are scripted.
tags: [rovers, testing, harness, benchmark]
generated: { by: claude-code, at: 2026-12-15T23:00:00Z }
status: stable
---

# Order

1. `dotnet run -c Release --project mods/ooo-rovers-core/tests/OutOfOptions.Rovers.Physics.Tests`. The contact sweep checks 200 rocks per wheel and all 601 positions per rock. The minimum separation depth changes by no more than hub travel, so the independent reference search is performed every 50 positions and whenever its conservative bounds cannot establish a pass. Every force discontinuity is still checked at its actual position. An exhaustive reference comparison on one rock per wheel verifies the bounds. The 19 December Ubuntu measurements were 706.8 s before and 12.8 s after for the sweep, and 772 s before and 88 s after for all 151 checks including build startup.
   Add a name to run only matching checks. Faults we know and have not fixed are listed in `KnownFaults` in
   its `Program.cs`: their checks keep their limits, run and report, and fail if the value gets worse or the fault is gone.
   The game-free parts of the adapter (height cache, nearest obstacles) have their own: `dotnet run -c Release --project mods/ooo-rovers-core/tests/OutOfOptions.Rovers.Game.Tests`.
2. `rovers-lab` for anything that needs looking at.
3. The game, scripted.

## Checking cornering

Run the `Speed_grip` checks to compare the Moon Buggy entering a two-second assisted turn at 10 m/s
on all three soils with the original 1× reference and the 5× default. The default must cut peak sideslip by
at least 25% while preserving forward speed and at least 95% of the change in course. The 12 m/s
`Driven_stupidly` check also exercises full steering with the aids enabled and disabled at 1×, 2.5×, 5× and 10×.
Measure signed changes in velocity direction each step because a three-second turn can pass 180° on Earth.

Release lab results for the Moon Buggy at 10 m/s on 2026-12-30, with steering assistance enabled:

| Soil | Peak sideslip, 1× → 5× | Course change, 1× → 5× |
|---|---:|---:|
| Luna | 2.01° → 1.05° | 3.0° → 8.2° |
| Mars | 3.71° → 1.47° | 18.5° → 30.9° |
| Earth | 2.87° → 1.69° | 70.9° → 80.9° |

Run the physics tests with the filters `Steering_limit` and `Soil_turns`. The first group checks that changing the
velocity direction at a fixed speed cannot open assisted steering, including in reverse. The second uses a 60 Hz
speed ramp and a quarter-second steering ramp, holds right for three seconds and releases. The lab reports the
change in the direction of world velocity and the angle between motion and the nose. Check both. A vehicle can yaw
while barely changing course, or show very little slip because it barely turned. For the 6 m/s Dune Runner on
Luna, allow a 21-second approach and six seconds for recovery. All other lab cases check recovery at three seconds.

With the 3x grip setting held constant, the revised aid increased the Moon Buggy's three-second course
change on Luna at 5 m/s from 24.0° to 36.6° and the Dune Runner's at 6 m/s from 15.9° to 22.2°.
In the six-second full-throttle test with the speed capped at 8 m/s, the Moon Buggy's mean turning
radius over the last three seconds fell from 100 m to 70 m.

Run `rover-soil-turns` in the standalone game. This uses direct drive commands, with no key ramp. Each trace holds
three points at the start, nine seconds (ten for the 6 m/s Moon run) and completion. Inspect the final northward offset, forward speed and
angular speed together. Unexpected stops with chassis contacts are a reason to check the route for boulders.
`slipMax` in the native trace reports longitudinal wheel slip. Use the tuning window for the live sideslip angle.

### Cornering measurements on KSA 2026.12.7.6067

A separate instrumented replay used the same Release physics DLL, one kitten, 60% power, all aids and the normal
drive-key ramp. Ground clutter collisions were off for repeatable flat runs. The table compares the original
steering and soil values with the [revised profiles](physics.md#cornering-on-soil). Peak sideslip is the absolute
angle between the nose and velocity above 0.5 m/s, measured through the turn and recovery. It can exceed 90°
when the vehicle rotates backwards relative to its motion. Course change measures the direction of travel over the
three-second turn. The last column uses the revised profiles.

| Rover | Site | Entry m/s | Peak sideslip before → after | Course change |
|---|---|---:|---:|---:|
| Moon Buggy | Earth | 5.05 | 5.8° → 1.4° | 227.6° |
| Moon Buggy | Mars | 5.02 | 175.2° → 2.6° | 63.8° |
| Moon Buggy | Luna | 4.81 | 42.4° → 4.8° | 18.1° |
| Moon Buggy | Luna | 2.00 | 62.2° → 4.6° | 59.9° |
| Dune Runner | Earth | 6.00 | 85.8° → 7.5° | 159.3° |
| Dune Runner | Mars | 5.99 | 99.1° → 5.5° | 37.7° |
| Dune Runner | Luna | 1.98 | 39.1° → 10.8° | 46.1° |
| Dune Runner | Luna | 2.97 | 67.3° → 8.1° | 26.3° |
| Dune Runner | Luna | 5.93 | 20.4° → 5.4° | 6.8° |

On Luna the fast Dune Runner still needs a wide turn. Before tuning it changed course only 2.6° in three seconds.
The revised rover showed 0.9° sideslip three seconds after release. With a shorter approach it reached only
4.51 m/s of the 6 m/s target and was still accelerating. It changed course 4.1° and retained 2.5° of slip after
release. See [R20](known-issues.md#not-proven-yet) for the limits of level-ground comparisons.

# rovers-lab

`dotnet run -c Release --project mods/ooo-rovers-core/rovers/lab -- <command>`:

| Command | Gives |
|---|---|
| `wheel <wheel> <soil> [--load N] [--out dir]` | standing sinkage, towed resistance, then drawbar pull, torque, sinkage, contact length and mean pressure against slip from -30 % to 90 %, as CSV on the console and one SVG in `rovers-lab-out/` or `--out` |
| `drive <course or file or all> [--rover name] [--out dir]` | drives each ready-made rover (or one) over a course, writes a compact trace CSV and an SVG with a top and a side view per run, and prints a one-line verdict (`pass`, `stuck`, `rolled`, `failed`) with distance, time, entry and top speed, worst tilt and slip, time in the air, energy and solver time per step; exits 1 when a verdict differs from the course file's |
| `bench [--filter x]` | solver time per step for the ready-made rovers over `rocks-small`, best of three, and the bytes the solver allocates per step (0 as built) |
| `sweep <course> --param section.part.key=a..b:n [--rover name]` | one verdict line per value of one number in `rover-parts.json` (for example `motors.OutOfOptions_Rover_MotorS.stallTorque=6..12:4`), for tuning |
| `slip [--rover name] [--fast]` | per rover, soil and traction limit on or off: pulling away from rest with W's (or Shift+W's) ramp, seconds over 50 % slip and the speed after 8 s |

The lab reads `assets/Content/rover-parts.json`, which `tools/check-parts.py --write-json` writes from the part XML, so what is tuned is what ships; a tuned number goes back into the XML.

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

Own harness folder in this worktree, instance `ooo-rovers-core`. One launch, then whole scenarios:
`ksa-agent --mod ooo-rovers-core --instance ooo-rovers-core run <scenario>`; pictures only through `shots <list> --sheet`.
New parts or craft need a relaunch; code needs `stop`, then `launch --build` (without `--build` the test
game keeps the copy of the mod it has, and the run says nothing about the change). Commands and scenarios: [game tests](../game-tests.md).

`rover.course {"name": ...}` runs a whole drive inside the game (inputs by time or distance) and returns the trace as one result, so
a test costs one call. `rover.state` reports readiness, patches and faults.
