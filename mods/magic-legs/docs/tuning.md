---
type: Design Note
title: Choosing the leg strength
description: The drop tests behind the 65 MPa value, how breakage depends on speed and craft mass, and how to measure again.
tags: [tuning, magic-legs, crash-tolerance, physics, testing]
resource: ../assets/MagicLegs.xml
generated: { by: claude-code/opus-5.5, at: 2026-12-12T04:20:00Z }
status: stable
---

# Historical rigid-leg tests

These measurements predate suspension. They justify the default XML value only. For the new load model see [Suspension](suspension.md).

# Goal

The owner asked for legs that survive a proper, relatively soft touchdown and can still break on a bad one, not for
indestructible legs. The target was: hold at 3 m/s, break somewhere above 5 to 6 m/s.

# Measurements

KSA 2026.12.7.6067 on Luna, the `leg-lander` test design (four legs, 31 parts) coming straight down upright from 0.8 m
above standing height at eight random sites (six for 5.2 t). "Kept" counts drops with breakage on that lost no part.

| Mass | Legs | 2 m/s | 3 | 4 | 5 | 6 | 7 | 8 | 10 | 12 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 15.7 t (full) | 65 MPa | 8/8 | 8/8 and 8/8 | 8/8 | 8/8, then 7/8 | 2/8 | 2/8 | 1/8 | 1/8 | |
| 31.4 t | 65 MPa | 3/8 | 6/8 | 2/8 | | | | | | |
| 5.2 t | 65 MPa | | | | 6/6 | | | 6/6 | | 5/6 |

Stock strength (13.65 MPa), 15.7 t: a leg or more lost in all 7 landings of the `soft-landing` scenario (2 m/s, 3 m/s and braked).
150 MPa, 15.7 t: nothing lost from 2 to 15 m/s, which is too strong.

The highest load on any leg in each drop, with breakage off (MPa, eight sites):

| Speed | Lowest | Middle two | Highest |
| --- | --- | --- | --- |
| 2 m/s | 15.5 | 19.5, 23.6 | 32.3 |
| 3 m/s | 18.0 | 25.6, 26.0 | 63.7 |
| 4 m/s | 20.0 | 45.5, 48.0 | 58.0 |
| 5 m/s | 33.5 | 43.4, 45.4 | 54.0 |
| 6 m/s | 24.1 | 77.9, 82.9 | 102.2 |
| 8 m/s | 28.4 | 72.9, 73.5 | 118.0 |

65 MPa sits just above the worst 3 m/s drop and below the middle of the 6 m/s ones.

# What to know before changing it

* **Mass counts like speed.** One tolerance cannot suit every craft: at 65 MPa a 5 t lander is hard to break and a 31 t one
  still needs a very gentle landing. A higher value helps heavy craft and makes light ones close to unbreakable.
* **The spread is wide.** The same speed gives loads three to five times apart, depending on which foot
  touches first. Judge a value by several drops, never by one.
* **Load does not rise steadily with speed.** At about 21 m/s only 3 of 9 drops broke a leg, against 26 of 27 at 10 to 16 m/s.
  The measured touching area was larger in those drops, which lowers the pressure. At 25 m/s the peaks reached 319 to 381 MPa.

# Measuring again

* Count parts with breakage on: `vehicle.protect enabled=false`, `vehicle.spawn`, `vehicle.place`, `time.advance`,
  `vehicle.info` (the `soft-landing` scenario is the pattern).
* Read loads with breakage off: set `KSA.PartContactLoadDebug.ShowDebugWindow` to true and read `_published` with
  `reflect.get`.
* **Never have that debug window on while wreckage exists.** It is not thread-safe: with craft at two places at once it corrupts
  its own collections, the physics update then throws every frame ("Update task failed" in the game log), and craft
  freeze in place with all parts on, which looks like a perfect landing. Only a restart clears it. Check the log for that line after
  a measuring run.
* To try a value without a restart: `reflect.set KSA.Program.ControlledVehicle.Parts._parts[22].Template.CrashTolerance`
  with `leg-lander` controlled (0 gives the stock strength).
