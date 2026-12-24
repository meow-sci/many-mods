---
type: Known Issues
title: Known issues
description: Faults and gaps left open, how to see each, what was tried and the next step.
tags: [known-issues, home2]
generated: { by: claude-code/opus-5.6, at: 2026-12-24T04:00:00Z }
status: stable
---

# A kitten steps aside after loading

* **See it**: `save-load`. A kitten parked on the floor is 13 cm from its place after saving and loading (2 cm was the aim; that step is
  optional). A probe core moved 1.8 cm.
* **Why**: it comes back leaning, up to 0.3 m/s against the floor, and takes a step to right itself.
* **Next**: save which bodies were parked, and park them at once after loading.

# A resting body creeps with parking off

* **See it**: `warp-matrix`, the log line "crept". Under the game's own physics a probe core crept 0.54 m along the floor in the course of
  the warp measurements.
* **Why**: not looked into. Parked bodies do not (below 0.01 mm), so it only shows with **Park things at rest** off.

# Rovers on the floor

Scout, Surveyor and Moon Buggy stand on their wheels, drive, turn, brake, park and land from a push (`rover-*` in
[game tests](game-tests.md)). It takes [ooo-rovers-core](../../ooo-rovers-core/docs/rovers/integration.md#floors-in-orbit) of
2026-12-24 or later; with an older one they lie on their bodies and do not drive.

* A Scout thrown up 3 m breaks when it lands, as it does from 3 m on Earth. From 1 m it stays whole.
* The game does not count a rover's wheels in its size. `wheelsBelow` in `assets/home2-spawn.json` is how far they hang down; a rover
  added to the list without it starts with its wheels in the floor and is thrown up.
* What else is open is [R24](../../ooo-rovers-core/docs/rovers/known-issues.md#r24-limits-of-driving-on-a-floor-in-orbit).

# Two drums close to each other

* The park state of a bubble has one drum. A second drum in the same bubble is an ordinary body to it. Not tested; launch the second
  one with some time in between, or higher.

# Not tested

* Other PCs and graphics settings: every number comes from one PC at the harness's `low` profile.
* A drum round a body other than the home body.
* A big craft landing on the floor under its own power.
