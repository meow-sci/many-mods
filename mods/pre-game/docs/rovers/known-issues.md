---
type: Known Issues
title: Rover known issues
description: Open faults, unproven behaviour and postponed work of the rovers, each with how to see it, what is known and tried, the files and the next step.
tags: [rovers, issues, pre-game]
generated: { by: claude-code, at: 2026-12-16T18:30:00Z }
status: stable
---

# How to use this page

State of 2026-12-16. Take one, fix it, prove it, then delete its entry here and set its row in the [feature set](../features/rovers.md)
in the same commit. Numbers are not reused. The launch complex has [its own list](../complex/known-issues.md); limits of the game
itself are in the [overview](../known-issues.md).

* **Never raise a limit to make a check pass.** A red check stays red until it is fixed or the owner rules on it in writing.
* Headless first: `dotnet run -c Release --project mods/pre-game/tests/PreGame.Rovers.Physics.Tests [-- name]` (7 to 10 minutes for all;
  123 of 125 pass, the other two are R2). Then the game ([testing](testing.md)), always after `launch --build`: without `--build` the
  test game keeps the copy of the mod it already has.

# Faults

## R1. Parked wheels sink too deep, most on slopes

* **See**: a braked Surveyor on `luna` ends 16 to 23 mm deep on the flat (soil theory: 14 to 16), 21 to 31 mm after sliding, 31 to 42 mm
  on a 4.3 degree slope (13 to 16). The Hauler is nearly right (10.4 to 11.8 mm against 10.1 to 10.7). Rovers drive all the same. No
  check in the suite holds it yet.
* **Not the cause**: the drawn ground differing from the solid ground (G1 in the [overview](../known-issues.md)). This one shows headless.
* **Cause**: `ShearState.UnloadBehind` and `UnloadAhead` grow with every movement of the hub, ten times faster than they fall. The jitter
  of a parked rover drives both to 1 within two minutes; then both sides of the tread unload from the present deepest point and only the
  lowest bit carries, so the wheel sinks further at the same load.
* **Tried**:
  1. Each tread element unloads from the depth it was itself pressed to. Sinkage right within 0.1 mm everywhere, but
     `Energy_never_rises` fails (0.6 to 1.9 J after a slow stop, up to 7 J when bouncing; limits 0.5 to 1 J). Reverted, not kept.
  2. The old shares, allowed to rise only as far as the soil was really pressed. This is `rovers/lab/soil-unload.patch`; it still applied
     on 2026-12-16 and brings the check `Parked_wheels_sink_as_Bekker_says`. Sinkage within 17 % everywhere and steady for 10 minutes.
     Three checks turn red: `Energy_never_rises` (0.25 J, limit 0.1, for a wheel dropped while sliding; 0.98 J, limit 0.5, on `mars`),
     `Absurd_mass_and_long_steps_stay_sane` (20.8 m/s, limit 20) and `Pulling_away_with_W_does_not_spin_the_wheels` (the Surveyor on
     `earth` slips for 0.6 s, as the share starts from 0 and chatters with the traction limit).
* **Next**: start from the patch. First let the share at rest start from the pressed stretch instead of 0, or damp its rise at very low
  speed (the chatter). Then the energy of the bouncing wheel: look whether the shares should survive a short hop (`PressedBehind` and
  `PressedAhead` are cleared without contact). Switching the press gate off was tried and is not it.
* **Files**: `rovers/physics/Wheel/ShearState.cs`, `TreadContact.cs`, `RutField.cs`; equations in [physics](physics.md).

## R2. Two contact checks miss their limits deep inside a rock

* **See**: the suite reports two known faults. `Rock_contacts_do_not_jump_near_core_touch`: rock 198 of 200 pushes `WheelFineTread` out
  1.43 mm deeper than the shortest way (limit 1). `Warm_start_changes_only_the_time`: the contact's place differs by up to 1.53 mm with
  and without the last step's memory for boxes, hulls, triangles and cylinders (limit 0.1); the depth agrees within 0.011 mm.
* **How much it matters**: both need a wheel pressed past its rigid core into a rock. That happened in none of about 290,000 contacts of
  the courses.
* **Known**: the truth is a brute-force search, `LeastWayOut` in the tests. The larger depth errors (up to 46 mm) were fixed in 78c8c08
  and b7e53b7; the cause of the rest is open after two attempts. `KnownFaults` in the tests' `Program.cs` lets CI pass while neither
  gets worse.
* **Next**: print the candidates of rock 198 around the step that fails and compare them with `LeastWayOut`'s; then make the place, not
  only the depth, independent of the starting direction. Remove the line in `KnownFaults` when a check passes.
* **Files**: `WheelContact.cs`, `WheelContactMemory.cs`, `Epa.cs` and `Gjk.cs` in `rovers/physics/Obstacles/`; [physics](physics.md).

## R3. A fast wheel can forget which side of a thin plate it came from

* **See**: not seen in a drive. A wheel that crosses the middle of a thin plate by more than 1 cm in one substep (over about 7 m/s) may
  be pushed out on the far side. A trade-off of the fix in b7e53b7.
* **Next**: a headless check first: wheels meeting a plate of 1 to 4 cm at 5 to 30 m/s. If it fails, take the side from the sweep instead
  of from the memory alone.
* **Files**: as R2.

## R4. The parked Moon Buggy shifts 5.0 to 6.3 cm when a kitten climbs out

* **See**: scenario `crew`, `evaDist.distance` and `boardDist.distance`, limit 0.05 m. Everything else in it passes. It rocks up to 12 cm
  three seconds after the kitten pushes off and stands still after about 7 s.
* **Known**: red since the buggy carries our own seats and weighs 269 kg instead of 279 (it was 4.4 to 4.8 cm, measured while still
  rocking). The low seats changed nothing (6.2 cm). The kitten leaves by the game's own door code and pushes on the deck.
  On main `eb5940a`, the first required failure was `boardDist.distance` at 5.37 cm.
* **Not known**: whether the brakes slip, the soil shears or the springs settle at another height, and how much of it is only the mass
  centre moving as 50 kg leave, which is no movement of the wheels at all.
* **Next**: `rover.trace` from before `rover.seatEva` to 10 s after, and compare the places of the wheels, not of the craft. If the wheels
  hold, measure those instead.
* **Files**: `tests/game/make-batch-c.py` (writes `crew.json`), `rovers/game/AgentCommands.Seats.cs`,
  `rovers/physics/Solve/RoverSolver.cs`.

## R5. The Surveyor stopped at rocks on Mars

* **See**: scenario `surveyor-mars`, the 50 m drive from latitude 4, longitude -12: 19 m cleanly, then wheels on rock with slip over 1,
  26.9 m in 90 s. Another run from latitude -5, longitude 137 hung after 10.9 m on two wheels.
* **Known**: seen **before** 4d18905, which made the game's wheel hub colliders follow the wheels. The same hang on the Moon was those
  colliders ([integration](integration.md), "Looks"). `planets` drives 50 m on Mars elsewhere.
* **Next**: run `surveyor-mars` again. If it still stops, look whether the rock is simply higher than a 0.25 m wheel can climb
  (`rover.trace`, debug views).

## R6. The ridge jump sometimes takes off below 20 m/s

* **See**: scenario `ridge` wants 20 m/s or more at the crest. Four of the first six runs passed, with speeds from 18.8 to 22.2 m/s.
  Flight and landing worked in all six runs.
  The run on main `eb5940a` passed at 22.53 m/s and spent 6.084 s airborne.
* **Known**: the rover coasts up the run-up without power, so each bump on the way changes its speed. Whether the place it is set down
  differs was not checked.
* **Next**: log the starting place and speed of several runs. If they are equal, drive the run-up at a set speed instead of coasting.
* **Files**: `tests/game/scenarios/ridge.json`, `rover.findRidge` in `rovers/game/`.

## R13. The Scout stopped at a rock in the Moon distance check

* **See** in `moon7` on main `eb5940a` with solid boulders. The Scout starts at Luna latitude 0, longitude 26.15,
  heading 90 degrees. The 50 m check stopped at 36.192 m after 153 s, before the other six rovers ran.
* **Trace** shows the Scout at 1.358 m/s after 23.6 m. At 36 m it had one wheel on a rock, near-zero speed and
  slip above 1, and stayed there to the end of the drive. All six wheels were driven with zero faults or fallbacks.
* **Next** is to repeat that lane with the collision debug views and compare the rock height and hub clearance.
  The earlier successful run still stands. If the rock is beyond what the Scout can climb, use a surveyed clear
  lane for the distance check and leave rock climbing to the obstacle scenarios.

# Not proven yet

| No. | What | Next |
|---|---|---|
| R7 | Frame cost: five driving rovers cost 0.53 ms in the last `perf` run, 0.41 to 0.44 before; the run without rovers was slower too | run `perf` three times with `--profile perf` on a quiet PC; compare before and after 4d18905, which makes the game rebuild the rover's collision shape while wheels move |
| R8 | A piece broken off with its core and wheels driving on by itself (P8, P9): the one in `collide` moved 0.03 m | a set-up that cuts a rover in two on purpose, then keys to the piece with the core |
| R9 | No contact missed at every speed (P3): proven to 7.3 m/s over Moon boulders and 19 m/s on Earth | `boulderfield` at 10, 15 and 20 m/s |
| R10 | Shift with full power in the game (D10), only headless so far | a step in `pullaway` |
| R11 | Pre-game's parts in a game without pre-game's code: read from the game's sources (unknown elements are skipped), never run | a test game with the XML and meshes only |
| R12 | The fallback to the game's own physics after ten failed solver steps: unit logic only | a harness command that makes the solver fail |

# Postponed work

* **Dust and wheel tracks.** Nothing of it is built. Specified in [integration](integration.md) "Looks" and the
  [plan](../plans/rovers.md), Task 12: dust through the game's particle emitters, at most 8 puffs; tracks from `RutField` through
  `shared/ProjectedDecals`; both can be switched off, under 0.3 ms together. Blasto's surface dust is the example to follow.
* **The final art pass** over all rover parts ([plan](../plans/rovers.md) Task 25, [art](art.md)), on hold at the owner's wish until
  the functions were done. Open in it: judge the wear in the game, which must stay light (B7); the Rover Bucket Seat has no reference
  photograph, which the [constitution](../../AGENTS.md) (article 9) asks for.
* **Pictures for the listing**: `mod-listings/` has no rover pictures yet. Shot lists `rovers`, `seats` and `soft-wheels` are a start.
* **Coil springs and tie rods** are aimed but do not stretch (D6): a part's matrix cannot stretch along a tilted axis. It would need
  coils made of several sub-parts.

# Looks like a fault, is none

* A Surveyor climbing a rock taller than itself rolls over at 58 to 60 degrees, its own tipping angle. Judged right physics; why and
  where is in [game tests](../game-tests.md), `moon7`.
* A rover without a crew takes no keys out of comms range: the game's rule (D13).
* Soft wheels flatten a little at the hub at Earth weight: accepted by the owner (D8).
* Wheels that look buried or floating on slopes: G1 in the [overview](../known-issues.md).
